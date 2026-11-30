# Logs e monitoramento da API

Como a API registra o que acontece, onde ver e como achar um erro. O código fica em
`src/CumbucaSaas.API/Observabilidade/` e em `Behaviors/LogBehavior.cs`.

## Onde ver

| Onde | Formato | Como abrir |
|---|---|---|
| Visual Studio (Development) | uma linha legível por evento, hora local | janela **Saída** → "Mostrar saída de: ASP.NET Core Web Server" (ou o console do perfil `https`) |
| Lambda (AWS) | **um JSON por linha**, hora em UTC, com o escopo (campos abaixo) | CloudWatch → Log groups → `/aws/lambda/<nome da função>` → **Logs Insights** |

Cada inicialização (no Lambda, cada *cold start*) escreve `API iniciada: ambiente ..., WebSocket
ligado/desligado, origens do CORS ...` e um aviso para cada configuração que falta
(connection string, CORS, WebSocket, bucket e tabela do perfil).

## Id de correlação

Toda resposta traz o cabeçalho **`X-Correlation-Id`**. É o mesmo valor do campo `CorrelationId`
em todos os logs daquela requisição: o log da requisição, o do command, os da AWS e o erro.

- Se o front mandar `X-Correlation-Id`, a API usa o dele. Senão, usa o id do API Gateway ou cria
  um.
- No erro 500, o corpo (`application/problem+json`) traz `correlationId` e a mensagem pede para o
  usuário informar o código. Com ele, a consulta "Tudo de uma requisição" (abaixo) mostra o que
  aconteceu.

## Campos (no JSON da Lambda)

| Campo | De onde vem |
|---|---|
| `Timestamp`, `LogLevel`, `Category`, `EventId`, `Message` | todo log |
| `Exception` | erros, com a pilha |
| `Scopes[].CorrelationId`, `Metodo`, `Caminho` | toda requisição |
| `Scopes[].UsuarioId`, `Perfil`, `TenantId` | requisição autenticada (depois do login) |
| `Scopes[].Comando` | dentro de um command do MediatR |
| `State.*` | os valores da mensagem: `Status`, `DuracaoMs`, `Rota`, `TipoErro`, `Motivos`... |

**O que nunca vai para o log**: corpo da requisição, query string, cabeçalhos (o token),
e-mail, nome, senha, comentário de feedback. Do e-mail, só o domínio quando o login é recusado.
Usuários aparecem pelo `UsuarioId`.

## Níveis

| Nível | Quando |
|---|---|
| **Error** | exceção não tratada (500), falha no Cognito, S3 ou DynamoDB, conta órfã no Cognito, perfil inválido no DynamoDB |
| **Warning** | 4xx (menos 401 e 404), command recusado (validação, conflito, não encontrado), requisição lenta (> 3 s), command lento (> 2 s), token inválido, 403, login sem perfil, regra de domínio violada (400), WebSocket fora, configuração faltando, rota de saúde com banco fora |
| **Information** | uma linha por requisição, command concluído, primeiro acesso, estudante ligado ou cadastrado, funcionário cadastrado, cardápio num período, foto enviada, token vencido |
| **Debug** | registro de acesso (roda em toda requisição), notificação do WebSocket enviada, Swagger e preflight do CORS |

Os níveis por categoria ficam no `appsettings.json` (produção: `CumbucaSaas` em Information e o
resto em Warning) e no `appsettings.Development.json` (`CumbucaSaas` em Debug e o SQL do EF).
Para mudar na Lambda sem deploy, use uma variável de ambiente, ex.:
`Logging__LogLevel__CumbucaSaas` = `Debug`.

## Eventos (EventId)

Definidos em `Observabilidade/EventosLog.cs`.

| Id | Evento | Nível |
|---|---|---|
| 1000 | RequisicaoConcluida | Information |
| 1001 | RequisicaoComErroDoCliente (4xx) | Warning |
| 1002 | RequisicaoLenta | Warning |
| 1003 | ErroNaoTratado (500) | Error |
| 1004 | RegraDeDominioViolada (400) | Warning |
| 1005 | RequisicaoCancelada (o cliente fechou) | Information |
| 2000 | ComandoConcluido | Information / Debug |
| 2001 | ComandoRecusado (tipo e motivos) | Warning |
| 2002 | ComandoLento | Warning |
| 3000 | TokenRecusado | Warning |
| 3001 | TokenExpirado | Information |
| 3002 | AcessoNegado (403) | Warning |
| 3003 | PrimeiroAcesso | Information |
| 3004 | LoginSemPerfil (domínio não permitido, e-mail em uso) | Warning |
| 3005 | EstudanteVinculado | Information |
| 3006 | FalhaAoRegistrarAcesso | Warning |
| 3007 | PerfilEscolhido (Google: estudante ou visitante federado, no primeiro acesso) | Information |
| 4000 / 4001 / 4002 | Cognito: conta criada / falha / conta órfã | Information / Error / Error |
| 4010 / 4011 / 4012 | S3: foto enviada / falha / foto antiga não apagada | Information / Error / Warning |
| 4020 / 4021 | DynamoDB: falha / perfil inválido | Error / Error ou Warning |
| 4030 / 4031 / 4032 | WebSocket: enviado / falha / desligado | Debug / Warning / Debug |
| 5000 / 5001 | Estudante cadastrado / atualizado pelo perfil | Information |
| 5010 | Cardápio atribuído num período (contagens) | Information |
| 5020 | Funcionário cadastrado | Information |
| 6000 | AssistenteResposta (duração, consultas, tokens) | Information |
| 6001 | AssistenteConsulta (cada ferramenta usada) | Information |
| 6002 | GeminiFalha (HTTP, status do Google e dica) | Error |
| 6003 | GeminiChamada (cada ida ao Gemini) | Debug |
| 6004 | AssistenteNaoConfigurado (sem `Gemini:ApiKey`) | Warning |
| 6005 | AssistenteTempoEsgotado (> 25 s) | Warning |
| 6006 | AssistenteLimiteRodadas | Warning |
| 6007 | AssistenteSemResposta (bloqueio ou resposta vazia) | Warning |
| 6010 | HistoricoChatFalha (DynamoDB do chat: ler, gravar, apagar; com a dica) | Error |
| 6011 | HistoricoChatLimpo (funcionário apagou a conversa) | Information |
| 9000 / 9001 | API iniciada / configuração incompleta | Information / Warning |
| 9010 | Rota de saúde com problema | Warning |

## Rota de saúde

`GET /api/saude`, sem login, responde `Healthy` (200) ou `Unhealthy` (503) conforme o PostgreSQL
responde a um `SELECT 1` em até 5 s. Serve para testar um deploy, ou para um alarme (Route 53
health check ou um canary).

## Consultas prontas (CloudWatch Logs Insights)

Erros das últimas horas, do mais novo para o mais velho:

```
fields @timestamp, EventId.Name, Message, Exception
| filter LogLevel = "Error"
| sort @timestamp desc
| limit 50
```

Tudo de uma requisição (troque o código):

```
fields @timestamp, LogLevel, Category, Message
| filter @message like "COLE-O-CORRELATION-ID"
| sort @timestamp asc
```

Rotas mais lentas e mais chamadas:

```
filter EventId.Id in [1000, 1001, 1002]
| stats count(*) as chamadas, avg(State.DuracaoMs) as mediaMs, max(State.DuracaoMs) as maxMs by State.Metodo, State.Rota
| sort mediaMs desc
```

Respostas por status (taxa de erro):

```
filter EventId.Id in [1000, 1001, 1002, 1003]
| stats count(*) by State.Status
```

Commands recusados, com o motivo (o que os usuários estão errando):

```
fields @timestamp, State.Comando, State.TipoErro, State.Motivos
| filter EventId.Id = 2001
| sort @timestamp desc
```

Commands por quantidade e tempo:

```
filter EventId.Id in [2000, 2002]
| stats count(*) as vezes, avg(State.DuracaoMs) as mediaMs by State.Comando
| sort vezes desc
```

Problemas de login e permissão:

```
fields @timestamp, EventId.Name, Message
| filter EventId.Id in [3000, 3002, 3004, 3006]
| sort @timestamp desc
```

Integrações com a AWS falhando:

```
fields @timestamp, EventId.Name, State.CodigoErro, Message
| filter EventId.Id in [4001, 4002, 4011, 4020, 4021, 4031]
| sort @timestamp desc
```

Uso do assistente (perguntas, tempo e tokens por dia):

```
filter EventId.Id = 6000
| stats count(*) as perguntas, avg(State.DuracaoMs) as mediaMs, sum(State.Tokens) as tokens by bin(1d)
```

Falhas do assistente:

```
fields @timestamp, EventId.Name, Message
| filter EventId.Id in [6002, 6004, 6005, 6006, 6007, 6010]
| sort @timestamp desc
```

Cold starts e configuração:

```
fields @timestamp, Message
| filter EventId.Id in [9000, 9001]
| sort @timestamp desc
```

## Ao escrever código novo

- Use `ILogger<T>` com um `EventosLog` (crie o próximo número da faixa e acrescente na tabela
  acima). A mensagem diz **o que aconteceu e o que fazer**, com os valores em `{Placeholders}`
  (nunca interpolação `$"..."`, que impede filtrar pelo campo).
- Commands já são registrados pelo `LogBehavior` (sucesso, recusa, lentidão): não repita "comando
  concluído" no handler. Registre só o que o resultado não conta (contagens, o que foi desfeito).
- Exceções não precisam de log no handler: o `RegistroRequisicoesMiddleware` registra uma vez,
  com a pilha, o command e o `CorrelationId`. Registre no local só quando engolir a exceção (ex.:
  WebSocket, foto antiga no S3) ou quando houver contexto que se perderia (bucket, tabela,
  código de erro da AWS).
- Nada de dado pessoal: use Ids.
