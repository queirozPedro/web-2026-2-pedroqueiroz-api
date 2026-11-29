/*
 * Lambda da WebSocket API do Cumbuca (Node.js, editável direto no console).
 * Rotas: $connect, $disconnect, $default, broadcast e chat, todas apontando para esta função.
 * Variáveis de ambiente:
 *   TABELA_CONEXOES: tabela do DynamoDB com partition key "connectionId" (String).
 *   API_URL: endereço da HTTP API da CumbucaApi, sem barra no fim
 *            (ex.: https://o9mf2thgih.execute-api.us-east-1.amazonaws.com). Usado pela rota chat.
 * Tempo limite da função: 60 s (a rota chat espera o assistente responder).
 *
 * broadcast: quem envia {"action":"broadcast","mensagem":{...}} faz a "mensagem" chegar em
 *   todas as conexões abertas. A CumbucaApi usa isso para avisar o front.
 *
 * chat: o front do funcionário envia {"action":"chat","id":"...","pergunta":"...","token":"<ID token>"}.
 *   A função responde só para essa conexão:
 *     {"tipo":"chat-digitando","id"}                 na hora;
 *     {"tipo":"chat-resposta","id",resposta,consultas,criadaEm,guardada}  quando o assistente responde;
 *     {"tipo":"chat-erro","id",status,detalhe,correlationId}              se algo falhar.
 *   Quem responde é a CumbucaApi (POST /api/chat com o token do funcionário): ela confere o
 *   perfil, consulta os dados, chama o Gemini e guarda a conversa. O token e a pergunta nunca
 *   vão para o log.
 */
import { DynamoDBClient, PutItemCommand, DeleteItemCommand, ScanCommand } from "@aws-sdk/client-dynamodb";
import {
  ApiGatewayManagementApiClient,
  PostToConnectionCommand,
  GoneException
} from "@aws-sdk/client-apigatewaymanagementapi";

const TABELA = process.env.TABELA_CONEXOES;
const API_URL = (process.env.API_URL ?? "").replace(/\/+$/, "");
/** A HTTP API corta em 30 s; desiste um pouco antes para avisar o front. */
const TEMPO_LIMITE_CHAT_MS = 28_000;
const db = new DynamoDBClient({});

const salvar = (id) =>
  db.send(new PutItemCommand({ TableName: TABELA, Item: { connectionId: { S: id } } }));

const remover = (id) =>
  db.send(new DeleteItemCommand({ TableName: TABELA, Key: { connectionId: { S: id } } }));

const gerenciador = (domainName, stage) =>
  new ApiGatewayManagementApiClient({ endpoint: `https://${domainName}/${stage}` });

/** Envia para uma conexão; se ela já caiu, tira da tabela e segue. */
const enviarPara = async (api, id, mensagem) => {
  try {
    await api.send(new PostToConnectionCommand({ ConnectionId: id, Data: JSON.stringify(mensagem) }));
  } catch (erro) {
    if (erro instanceof GoneException) await remover(id);
    else throw erro;
  }
};

const lerCorpo = (event) => {
  try {
    return JSON.parse(event.body ?? "{}");
  } catch {
    return {};
  }
};

/** Pergunta do funcionário: repassa à CumbucaApi e devolve a resposta só para quem perguntou. */
const responderChat = async (event) => {
  const { connectionId, domainName, stage, requestId } = event.requestContext;
  const api = gerenciador(domainName, stage);
  const { id = null, pergunta, token } = lerCorpo(event);
  const enviar = (mensagem) => enviarPara(api, connectionId, { id, ...mensagem });

  if (!API_URL) {
    console.error("chat: variável API_URL não configurada nesta Lambda");
    await enviar({ tipo: "chat-erro", status: 503, detalhe: "O chat pelo WebSocket não está configurado." });
    return;
  }

  if (typeof pergunta !== "string" || !pergunta.trim() || typeof token !== "string" || !token) {
    await enviar({ tipo: "chat-erro", status: 400, detalhe: "Envie a pergunta e o token." });
    return;
  }

  await enviar({ tipo: "chat-digitando" });

  // O mesmo id de correlação aparece nos logs da CumbucaApi (X-Correlation-Id).
  const correlacao = `ws-${requestId}`;
  const inicio = Date.now();
  try {
    const resposta = await fetch(`${API_URL}/api/chat`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        Authorization: `Bearer ${token}`,
        "X-Correlation-Id": correlacao
      },
      body: JSON.stringify({ pergunta }),
      signal: AbortSignal.timeout(TEMPO_LIMITE_CHAT_MS)
    });
    const dados = await resposta.json().catch(() => ({}));
    console.log("chat", correlacao, resposta.status, `${Date.now() - inicio} ms`);

    if (resposta.ok) {
      await enviar({ tipo: "chat-resposta", ...dados });
    } else {
      await enviar({
        tipo: "chat-erro",
        status: resposta.status,
        detalhe:
          dados.detail ??
          (resposta.status === 401 || resposta.status === 403
            ? "Sua sessão expirou ou você não tem acesso ao assistente. Entre de novo."
            : "O assistente não conseguiu responder."),
        correlationId: dados.correlationId ?? correlacao
      });
    }
  } catch (erro) {
    // Tempo esgotado ou a HTTP API fora do ar.
    console.error("chat", correlacao, erro.name, erro.message, `${Date.now() - inicio} ms`);
    await enviar({
      tipo: "chat-erro",
      status: 504,
      detalhe: "O assistente demorou demais. Tente uma pergunta mais específica.",
      correlationId: correlacao
    });
  }
};

export const handler = async (event) => {
  const { routeKey, connectionId, domainName, stage } = event.requestContext;
  console.log(routeKey, connectionId);

  switch (routeKey) {
    case "$connect":
      await salvar(connectionId);
      return { statusCode: 200 };

    case "$disconnect":
      await remover(connectionId);
      return { statusCode: 200 };

    case "broadcast": {
      const { mensagem } = lerCorpo(event);
      const api = gerenciador(domainName, stage);
      const { Items = [] } = await db.send(new ScanCommand({ TableName: TABELA }));

      // Conexão que caiu sem passar pelo $disconnect sai da tabela no enviarPara.
      await Promise.all(Items.map((item) => enviarPara(api, item.connectionId.S, mensagem)));
      return { statusCode: 200 };
    }

    case "chat":
      await responderChat(event);
      return { statusCode: 200 };

    default:
      return { statusCode: 200 };
  }
};
