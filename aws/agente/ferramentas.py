"""Ferramentas (tools do Strands) do agente do Cumbuca.

- hora_certa_brasil: a hora certa do Brasil lida do NTP.br (requisito da atividade).
- ferramentas_da_api(token): consultas aos dados do restaurante pela CumbucaApi, com o token
  do funcionário (a API confere o perfil e filtra pelo restaurante dele). Todas só leem.

Cada ferramenta devolve um texto JSON: é o que o modelo lê para responder.
"""

from __future__ import annotations

import json
import os
import time
import urllib.error
import urllib.parse
import urllib.request
from datetime import date, datetime, timedelta, timezone
from email.utils import parsedate_to_datetime
from typing import Any, Callable

from strands import tool

# Página de referência da atividade. Ela é um widget em HTML (a hora é preenchida por script
# no navegador), então a hora vem do cabeçalho HTTP "Date" da resposta: é o relógio do
# servidor do NTP.br, sincronizado com a Hora Legal Brasileira.
URL_NTP = "https://relogio.ntp.br/horacerta/glight.php"

# O Brasil não tem horário de verão desde 2019: os fusos são fixos.
BRASILIA = timezone(timedelta(hours=-3), "BRT")
OUTROS_FUSOS = {
    "Fernando de Noronha (UTC-2)": timezone(timedelta(hours=-2)),
    "Amazonas, Rondônia, Roraima, MT e MS (UTC-4)": timezone(timedelta(hours=-4)),
    "Acre e oeste do Amazonas (UTC-5)": timezone(timedelta(hours=-5)),
}
DIAS_DA_SEMANA = ["segunda-feira", "terça-feira", "quarta-feira", "quinta-feira", "sexta-feira", "sábado", "domingo"]

TEMPO_LIMITE_API_S = 10


def _json(valor: Any) -> str:
    return json.dumps(valor, ensure_ascii=False, default=str)


def dia_da_semana(data: date) -> str:
    return DIAS_DA_SEMANA[data.weekday()]


def hora_ntp_br() -> dict[str, Any]:
    """Consulta o NTP.br e devolve a hora certa em UTC (usada pela ferramenta)."""
    requisicao = urllib.request.Request(
        URL_NTP,
        method="GET",
        headers={"User-Agent": "Cumbuca-Agente/1.0", "Cache-Control": "no-cache"},
    )
    inicio = time.monotonic()
    with urllib.request.urlopen(requisicao, timeout=5) as resposta:
        cabecalho = resposta.headers.get("Date")
    latencia = time.monotonic() - inicio
    if not cabecalho:
        raise ValueError("o NTP.br não devolveu o cabeçalho Date")

    # O Date tem precisão de 1 segundo e foi gerado no meio da ida e volta: soma metade dela.
    utc = parsedate_to_datetime(cabecalho).astimezone(timezone.utc) + timedelta(seconds=latencia / 2)
    return {"utc": utc, "latencia_ms": round(latencia * 1000)}


@tool
def hora_certa_brasil() -> str:
    """Informa a hora certa atual no Brasil (horário de Brasília), lida do servidor do NTP.br.

    Use sempre que perguntarem que horas são, a data ou o dia da semana de hoje, ou quanto
    falta para algum horário (por exemplo, a abertura do almoço). Nunca responda a hora sem
    chamar esta ferramenta.
    """
    try:
        leitura = hora_ntp_br()
        agora_utc = leitura["utc"]
        fonte = f"NTP.br ({URL_NTP}, cabeçalho Date)"
    except (urllib.error.URLError, TimeoutError, ValueError) as erro:
        # Sem o NTP.br, usa o relógio do servidor (também sincronizado), avisando a fonte.
        agora_utc = datetime.now(timezone.utc)
        fonte = f"relógio do servidor (NTP.br indisponível: {erro})"
        leitura = {"latencia_ms": None}

    brasilia = agora_utc.astimezone(BRASILIA)
    return _json(
        {
            "hora": brasilia.strftime("%H:%M:%S"),
            "data": brasilia.strftime("%d/%m/%Y"),
            "diaDaSemana": dia_da_semana(brasilia.date()),
            "fuso": "Horário de Brasília (UTC-3), oficial do país",
            "outrosFusosDoBrasil": {nome: agora_utc.astimezone(fuso).strftime("%H:%M") for nome, fuso in OUTROS_FUSOS.items()},
            "utc": agora_utc.strftime("%Y-%m-%dT%H:%M:%SZ"),
            "fonte": fonte,
            "latenciaMs": leitura["latencia_ms"],
        }
    )


def ferramentas_da_api(api_url: str, token: str) -> list[Callable[..., Any]]:
    """Ferramentas de dados do restaurante, presas ao token do funcionário desta pergunta."""

    def get(caminho: str, **parametros: str) -> Any:
        filtros = {k: v for k, v in parametros.items() if v}
        url = f"{api_url}{caminho}" + (f"?{urllib.parse.urlencode(filtros)}" if filtros else "")
        requisicao = urllib.request.Request(url, headers={"Authorization": f"Bearer {token}", "Accept": "application/json"})
        try:
            with urllib.request.urlopen(requisicao, timeout=TEMPO_LIMITE_API_S) as resposta:
                return json.loads(resposta.read().decode("utf-8") or "null")
        except urllib.error.HTTPError as erro:
            return {"erro": f"A API respondeu HTTP {erro.code} em {caminho}."}
        except (urllib.error.URLError, TimeoutError) as erro:
            return {"erro": f"Não foi possível consultar a API ({erro})."}

    def periodo(inicio: str, fim: str, dias_maximo: int) -> tuple[str, str] | str:
        try:
            a, b = date.fromisoformat(inicio), date.fromisoformat(fim or inicio)
        except ValueError:
            return "Use datas no formato AAAA-MM-DD."
        if b < a:
            a, b = b, a
        if (b - a).days >= dias_maximo:
            return f"Período grande demais: use no máximo {dias_maximo} dias por consulta."
        return a.isoformat(), b.isoformat()

    @tool
    def consultar_calendario(inicio: str, fim: str) -> str:
        """Refeições do calendário num período: para cada dia e turno (almoço/janta), o cardápio servido ou previsto com os pratos e alergênicos, horário, reservas de estudantes, quantidade produzida e caixa. Use para perguntas como "qual foi o cardápio de ontem".

        Args:
            inicio: Data inicial (AAAA-MM-DD). Período de no máximo 62 dias.
            fim: Data final (AAAA-MM-DD), inclusive. Igual ao início para um dia só.
        """
        datas = periodo(inicio, fim, 62)
        if isinstance(datas, str):
            return _json({"erro": datas})
        refeicoes = get("/api/calendario", inicio=datas[0], fim=datas[1])
        if isinstance(refeicoes, dict):
            return _json(refeicoes)
        return _json(
            {
                "periodo": {"inicio": datas[0], "fim": datas[1]},
                "refeicoes": [
                    {
                        "data": r["data"],
                        "diaDaSemana": dia_da_semana(date.fromisoformat(r["data"])),
                        "turno": r["turno"],
                        "horario": f"{r['abertura'][:5]} às {r['fechamento'][:5]}",
                        "cardapio": None
                        if not r.get("cardapio")
                        else {
                            "nome": r["cardapio"]["nome"],
                            "categoriaNutricional": r["cardapio"].get("categoriaNutricional"),
                            "pratos": [
                                {"nome": p["nome"], "tipo": p["tipo"], "alergenos": p.get("alergenos", [])}
                                for p in r["cardapio"].get("pratos", [])
                            ],
                        },
                        "reservas": r.get("reservas"),
                        "produzido": (r.get("producao") or {}).get("quantidadeProduzida"),
                        "caixaTotal": (r.get("fechamentoCaixa") or {}).get("valorTotal"),
                        "observacoes": r.get("observacoes"),
                    }
                    for r in refeicoes
                ],
                "observacao": None if refeicoes else "Nenhuma refeição no calendário nesse período.",
            }
        )

    @tool
    def consultar_indicadores(inicio: str, fim: str) -> str:
        """Números da operação por dia e turno num período, com totais: refeições produzidas, servidas, excedente (desperdício), estudantes x externos (visitantes) e arrecadação real (caixa) e estimada.

        Args:
            inicio: Data inicial (AAAA-MM-DD). Período de no máximo 186 dias.
            fim: Data final (AAAA-MM-DD), inclusive.
        """
        datas = periodo(inicio, fim, 186)
        if isinstance(datas, str):
            return _json({"erro": datas})
        dados = get("/api/dashboard", inicio=datas[0], fim=datas[1])
        if "erro" in dados:
            return _json(dados)
        registros = dados.get("registros", [])

        def soma(campo: str) -> float:
            return round(sum(r.get(campo) or 0 for r in registros), 2)

        campos = ("data", "turno", "produzido", "servido", "excedente", "estudantes", "externos", "real", "estimado")
        return _json(
            {
                "periodo": {"inicio": datas[0], "fim": datas[1]},
                "totais": {
                    "turnos": len(registros),
                    "produzido": soma("produzido"),
                    "servido": soma("servido"),
                    "excedente": soma("excedente"),
                    "estudantes": soma("estudantes"),
                    "externos": soma("externos"),
                    "arrecadadoReal": soma("real"),
                    "arrecadadoEstimado": soma("estimado"),
                },
                "porTurno": [{k: r.get(k) for k in campos} for r in registros],
                "observacao": None if registros else "Sem produção nem consumo registrados nesse período.",
            }
        )

    @tool
    def consultar_feedbacks(inicio: str = "", fim: str = "", status: str = "") -> str:
        """Feedbacks dos estudantes (sem identificar quem enviou): resumo por status e assunto, média das notas (1 a 5) e os 40 mais recentes. Feedback sem refeição é geral sobre o RU.

        Args:
            inicio: Data inicial (AAAA-MM-DD), opcional.
            fim: Data final (AAAA-MM-DD), opcional.
            status: "novo", "em_analise" ou "resolvido", opcional.
        """
        lista = get("/api/feedbacks", inicio=inicio, fim=fim, status=status)
        if isinstance(lista, dict):
            return _json(lista)
        notas: dict[str, list[int]] = {}
        for f in lista:
            for categoria, nota in (f.get("notas") or {}).items():
                notas.setdefault(categoria, []).append(nota)

        def contar(campo: str) -> dict[str, int]:
            contagem: dict[str, int] = {}
            for f in lista:
                contagem[f.get(campo)] = contagem.get(f.get(campo), 0) + 1
            return contagem

        recentes = sorted(lista, key=lambda f: (f["data"], f["id"]), reverse=True)[:40]
        return _json(
            {
                "total": len(lista),
                "porStatus": contar("status"),
                "porAssunto": contar("categoria"),
                "gerais": sum(1 for f in lista if not f.get("refeicao")),
                "mediaDasNotas": {c: round(sum(v) / len(v), 2) for c, v in notas.items()} or None,
                "maisRecentes": [
                    {
                        "data": f["data"],
                        "status": f["status"],
                        "assunto": f["categoria"],
                        "comentario": f["comentario"],
                        "notas": f.get("notas"),
                        "refeicao": "geral (sem refeição)"
                        if not f.get("refeicao")
                        else f"{f['refeicao']['turno']} de {f['refeicao']['data']} ({f['refeicao'].get('cardapio')})",
                        "respondido": bool(f.get("respostas")),
                    }
                    for f in recentes
                ],
            }
        )

    @tool
    def listar_cardapios(turno: str = "") -> str:
        """Cardápios cadastrados (modelos reutilizáveis) com os pratos e em quantos dias cada um está no calendário.

        Args:
            turno: "almoco" ou "janta", opcional.
        """
        return _json(get("/api/cardapios", turno=turno))

    @tool
    def listar_pratos() -> str:
        """Pratos cadastrados com tipo (proteína, proteína vegetariana, guarnição, salada, sobremesa, bebida, outros), descrição e alergênicos."""
        pratos = get("/api/pratos")
        if isinstance(pratos, dict):
            return _json(pratos)
        return _json(
            [
                {
                    "nome": p["nome"],
                    "tipo": p["tipo"],
                    "descricao": p.get("descricao"),
                    "alergenos": [a["nome"] for a in p.get("alergenos", [])],
                }
                for p in pratos
            ]
        )

    @tool
    def consultar_dias_sem_funcionamento(inicio: str, fim: str) -> str:
        """Dias (ou turnos) em que o restaurante fechou ou vai fechar, com o motivo (feriado, recesso...).

        Args:
            inicio: Data inicial (AAAA-MM-DD).
            fim: Data final (AAAA-MM-DD), inclusive.
        """
        datas = periodo(inicio, fim, 400)
        if isinstance(datas, str):
            return _json({"erro": datas})
        return _json(get("/api/dias-sem-funcionamento", inicio=datas[0], fim=datas[1]))

    @tool
    def listar_avisos() -> str:
        """Avisos publicados para os estudantes (título, mensagem, até quando aparecem e se ainda estão valendo)."""
        avisos = get("/api/avisos/todos")
        if isinstance(avisos, dict):
            return _json(avisos)
        campos = ("titulo", "mensagem", "publicadoEm", "expiraEm", "vigente")
        return _json([{k: a.get(k) for k in campos} for a in avisos])

    @tool
    def dados_do_restaurante() -> str:
        """Nome, cidade, responsável, horário de abertura e fechamento e preços (aluno e visitante) do almoço e da janta."""
        r = get("/api/restaurante")
        if "erro" in r:
            return _json(r)

        def turno(t: dict[str, Any]) -> dict[str, Any]:
            return {
                "horario": f"{t['abertura'][:5]} às {t['fechamento'][:5]}",
                "precoAluno": t.get("precoAluno"),
                "precoVisitante": t.get("precoVisitante"),
            }

        return _json(
            {
                "nome": r["nome"],
                "responsavel": r.get("nomeResponsavel"),
                "cidade": f"{r.get('cidade')}/{r.get('uf')}",
                "almoco": turno(r["almoco"]),
                "janta": turno(r["janta"]),
            }
        )

    return [
        consultar_calendario,
        consultar_indicadores,
        consultar_feedbacks,
        listar_cardapios,
        listar_pratos,
        consultar_dias_sem_funcionamento,
        listar_avisos,
        dados_do_restaurante,
    ]
