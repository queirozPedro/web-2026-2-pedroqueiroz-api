"""Memória do agente: a conversa de cada funcionário no DynamoDB.

É a mesma tabela que a CumbucaApi lê para mostrar o histórico no chat (GET /api/chat) e
apagar (DELETE /api/chat), com o mesmo formato de item:

    usuario (partição, String) = sub do Cognito do funcionário
    sk      (classificação)    = data e hora UTC em ISO + "#" + id curto (ordena a conversa)
    tenantId, papel ("usuario"/"assistente"), texto, consultas (lista), criadaEm,
    expiraEm (epoch em segundos; com o TTL da tabela, o DynamoDB apaga depois de 30 dias)

A cada pergunta o agente recebe as últimas mensagens (é assim que ele lembra da conversa)
e, ao responder, grava a pergunta e a resposta.
"""

from __future__ import annotations

import os
import uuid
from datetime import datetime, timedelta, timezone
from typing import Any

TABELA = os.environ.get("TABELA_CHAT", "pedroqueiroz-cumbuca-chat")
DIAS_RETENCAO = int(os.environ.get("DIAS_RETENCAO", "30"))

_cliente = None


def _dynamo():
    # Criado só na primeira consulta (o teste local não precisa da AWS).
    global _cliente
    if _cliente is None:
        import boto3

        _cliente = boto3.client("dynamodb")
    return _cliente


def listar(usuario: str, tenant_id: int, limite: int) -> list[dict[str, Any]]:
    """As `limite` mensagens mais recentes ainda válidas, da mais antiga para a mais nova."""
    agora = int(datetime.now(timezone.utc).timestamp())
    mensagens: list[dict[str, Any]] = []
    inicio = None
    while True:
        argumentos: dict[str, Any] = {
            "TableName": TABELA,
            "KeyConditionExpression": "#u = :u",
            "FilterExpression": "#e > :agora AND #t = :t",
            "ExpressionAttributeNames": {"#u": "usuario", "#e": "expiraEm", "#t": "tenantId"},
            "ExpressionAttributeValues": {
                ":u": {"S": usuario},
                ":agora": {"N": str(agora)},
                ":t": {"N": str(tenant_id)},
            },
            "ScanIndexForward": False,
            "Limit": limite,
        }
        if inicio:
            argumentos["ExclusiveStartKey"] = inicio
        resposta = _dynamo().query(**argumentos)
        mensagens.extend(
            {"papel": item.get("papel", {}).get("S", "assistente"), "texto": item.get("texto", {}).get("S", "")}
            for item in resposta.get("Items", [])
        )
        inicio = resposta.get("LastEvaluatedKey")
        if not inicio or len(mensagens) >= limite:
            break
    return list(reversed(mensagens[:limite]))


def salvar(usuario: str, tenant_id: int, mensagens: list[dict[str, Any]]) -> None:
    """Grava as mensagens (cada uma com papel, texto, consultas e criadaEm em UTC)."""
    pendentes: dict[str, Any] = {TABELA: [{"PutRequest": {"Item": _item(usuario, tenant_id, m)}} for m in mensagens]}
    for _ in range(4):
        resposta = _dynamo().batch_write_item(RequestItems=pendentes)
        pendentes = resposta.get("UnprocessedItems") or {}
        if not pendentes:
            return
    raise RuntimeError("Mensagens do chat não gravadas depois de 4 tentativas (limite de vazão).")


def _item(usuario: str, tenant_id: int, m: dict[str, Any]) -> dict[str, Any]:
    criada: datetime = m["criadaEm"]
    expira = int((criada + timedelta(days=DIAS_RETENCAO)).timestamp())
    # 7 casas na fração, como a CumbucaApi (.NET) grava: mantém a ordem do sk entre as duas.
    marca = criada.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.%f") + "0Z"
    return {
        "usuario": {"S": usuario},
        "sk": {"S": f"{marca}#{uuid.uuid4().hex[:8]}"},
        "tenantId": {"N": str(tenant_id)},
        "papel": {"S": m["papel"]},
        "texto": {"S": m["texto"]},
        "consultas": {"L": [{"S": c} for c in m.get("consultas", [])]},
        "criadaEm": {"S": marca},
        "expiraEm": {"N": str(expira)},
    }


def para_strands(mensagens: list[dict[str, Any]]) -> list[dict[str, Any]]:
    """Converte o histórico para o formato de mensagens do Strands (user/assistant).

    O modelo espera começar pelo usuário e alternar os papéis: mensagens seguidas do mesmo
    papel são juntadas, e uma pergunta sem resposta no fim sai (a pergunta nova vem depois).
    """
    convertidas: list[dict[str, Any]] = []
    for m in mensagens:
        papel = "user" if m["papel"] == "usuario" else "assistant"
        if not convertidas and papel != "user":
            continue
        if convertidas and convertidas[-1]["role"] == papel:
            convertidas[-1]["content"][0]["text"] += "\n" + m["texto"]
        else:
            convertidas.append({"role": papel, "content": [{"text": m["texto"]}]})
    if convertidas and convertidas[-1]["role"] == "user":
        convertidas.pop()
    return convertidas
