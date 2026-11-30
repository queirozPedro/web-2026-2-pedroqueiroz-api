"""Conversa com o agente no terminal, sem AWS (para testar a atividade).

Mostra os dois requisitos: o agente lembra das mensagens anteriores (a conversa fica na
memória deste processo, no lugar do DynamoDB) e responde a hora certa pelo NTP.br.
As ferramentas de dados do restaurante ficam de fora (precisam da API e de um token).

Num venv (nada é instalado fora dele), na pasta aws\\agente:

    python -m venv .venv
    .venv\\Scripts\\python -m pip install -r requirements.txt
    $env:GEMINI_API_KEY = "sua chave"       # só nesta janela do PowerShell
    .venv\\Scripts\\python teste_local.py

Experimente: "Meu nome é Ana" -> "Que horas são?" -> "Qual é o meu nome?". "sair" encerra.
"""

from agente import GEMINI_MODELO, consultas_usadas, criar_agente
from ferramentas import hora_certa_brasil


def main() -> None:
    historico: list[dict] = []
    print(f"Agente do Cumbuca (Strands + {GEMINI_MODELO}). Digite 'sair' para encerrar.\n")
    while True:
        pergunta = input("Você: ").strip()
        if pergunta.lower() in {"sair", "exit", "quit"}:
            break
        if not pergunta:
            continue
        # Um agente novo a cada pergunta, como na Lambda: a memória é o histórico que entra.
        agente = criar_agente(historico, [hora_certa_brasil])
        resultado = agente(pergunta)
        resposta = str(resultado).strip()
        consultas = consultas_usadas(resultado)
        print(f"Agente: {resposta}" + (f"\n        (consultou: {', '.join(consultas)})" if consultas else "") + "\n")
        historico += [
            {"role": "user", "content": [{"text": pergunta}]},
            {"role": "assistant", "content": [{"text": resposta}]},
        ]


if __name__ == "__main__":
    main()
