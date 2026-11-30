using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CumbucaSaas.API.Commands;
using CumbucaSaas.API.Observabilidade;
using CumbucaSaas.API.Queries;

namespace CumbucaSaas.API.Assistente;

/// <summary>
/// Consultas que o Gemini pode pedir (function calling). Todas são <b>só de leitura</b> e
/// usam as queries da API, então ficam no tenant do funcionário logado. Os resultados saem
/// enxutos (sem foto, cor, ids internos desnecessários) e <b>sem dados pessoais de
/// estudantes</b>: o conteúdo vai para o Google.
/// Para criar uma ferramenta: declare em <see cref="Declaracoes"/> e trate em
/// <see cref="ExecutarAsync"/>.
/// </summary>
public sealed class FerramentasAssistente(
    ICalendarioQueries calendario,
    IDashboardQueries dashboard,
    IFeedbackQueries feedbacks,
    ICardapioQueries cardapios,
    IPratoQueries pratos,
    IDiaSemFuncionamentoQueries diasSemFuncionamento,
    IAvisoQueries avisos,
    IRestauranteQueries restaurante,
    ILogger<FerramentasAssistente> logger)
{
    private const int DiasMaximoCalendario = 62;
    private const int DiasMaximoIndicadores = 186;
    private const int FeedbacksMaximo = 40;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Declarações no formato do Gemini (OpenAPI simplificado).</summary>
    public static JsonArray Declaracoes() => new(
        Funcao(
            "consultar_calendario",
            "Refeições do calendário num período: para cada dia e turno (almoço/janta), o cardápio servido ou previsto com os pratos e alergênicos, horário, reservas de estudantes, quantidade produzida e caixa. Use para perguntas como 'qual foi o cardápio de ontem' ou 'o que tem na janta de sexta'.",
            Periodo($"Período de no máximo {DiasMaximoCalendario} dias."),
            ["inicio", "fim"]),
        Funcao(
            "consultar_indicadores",
            "Números da operação por dia e turno num período, com totais: refeições produzidas, servidas, excedente (desperdício), estudantes x externos (visitantes), arrecadação real (caixa: dinheiro e Pix) e estimada. Use para volume, desperdício, faturamento e comparações.",
            Periodo($"Período de no máximo {DiasMaximoIndicadores} dias."),
            ["inicio", "fim"]),
        Funcao(
            "consultar_feedbacks",
            $"Feedbacks dos estudantes (sem identificar quem enviou): resumo por status e assunto, média das notas (1 a 5) e os {FeedbacksMaximo} mais recentes com comentário, refeição avaliada e se já foram respondidos. Feedback sem refeição é geral sobre o RU.",
            new JsonObject
            {
                ["inicio"] = Texto("Data inicial (AAAA-MM-DD), opcional."),
                ["fim"] = Texto("Data final (AAAA-MM-DD), opcional."),
                ["status"] = Opcoes("Filtra pelo status, opcional.", "novo", "em_analise", "resolvido")
            },
            []),
        Funcao(
            "listar_cardapios",
            "Cardápios cadastrados (modelos reutilizáveis) com os pratos e em quantos dias cada um está no calendário.",
            new JsonObject { ["turno"] = Opcoes("Filtra pelo turno, opcional.", "almoco", "janta") },
            []),
        Funcao(
            "listar_pratos",
            "Pratos cadastrados com tipo (proteína, proteína vegetariana, guarnição, salada, sobremesa, bebida, outros), descrição, alergênicos e em quantos cardápios aparecem.",
            new JsonObject(),
            []),
        Funcao(
            "consultar_dias_sem_funcionamento",
            "Dias (ou turnos) em que o restaurante fechou ou vai fechar, com o motivo (feriado, recesso...).",
            Periodo("Período a consultar."),
            ["inicio", "fim"]),
        Funcao(
            "listar_avisos",
            "Avisos publicados para os estudantes.",
            new JsonObject { ["somente_vigentes"] = new JsonObject { ["type"] = "boolean", ["description"] = "true: só os que ainda aparecem hoje." } },
            []),
        Funcao(
            "dados_do_restaurante",
            "Nome, cidade, responsável, horário de abertura e fechamento e preços (aluno e visitante) do almoço e da janta.",
            new JsonObject(),
            []));

    /// <summary>Executa a ferramenta pedida. Erros de parâmetro voltam como { erro } para o modelo corrigir.</summary>
    public async Task<JsonNode> ExecutarAsync(string nome, JsonObject? argumentos, CancellationToken cancellationToken)
    {
        var cronometro = Stopwatch.StartNew();
        try
        {
            var resultado = nome switch
            {
                "consultar_calendario" => await CalendarioAsync(argumentos, cancellationToken),
                "consultar_indicadores" => await IndicadoresAsync(argumentos, cancellationToken),
                "consultar_feedbacks" => await FeedbacksAsync(argumentos, cancellationToken),
                "listar_cardapios" => Serializar(await cardapios.ListarAsync(TextoOpcional(argumentos, "turno"), cancellationToken)),
                "listar_pratos" => Serializar((await pratos.ListarAsync(cancellationToken)).Select(p => new
                {
                    p.Nome, p.Tipo, p.Descricao, Alergenos = p.Alergenos.Select(a => a.Nome), EmCardapios = p.Cardapios
                })),
                "consultar_dias_sem_funcionamento" => await DiasSemFuncionamentoAsync(argumentos, cancellationToken),
                "listar_avisos" => Serializar((await avisos.ListarAsync(
                        HoraLocal.Hoje, argumentos?["somente_vigentes"] is JsonValue vigentes && vigentes.TryGetValue<bool>(out var so) && so, cancellationToken))
                    .Select(a => new { a.Titulo, a.Mensagem, PublicadoEm = DateOnly.FromDateTime(a.PublicadoEm), a.ExpiraEm, a.Vigente })),
                "dados_do_restaurante" => await RestauranteAsync(cancellationToken),
                _ => Erro($"Ferramenta '{nome}' não existe.")
            };

            logger.LogInformation(
                EventosLog.AssistenteConsulta,
                "Assistente consultou {Ferramenta} em {DuracaoMs} ms.",
                nome, cronometro.ElapsedMilliseconds);
            return resultado;
        }
        catch (ArgumentException erro)
        {
            logger.LogInformation(
                EventosLog.AssistenteConsulta,
                "Assistente pediu {Ferramenta} com parâmetros inválidos: {Motivo}",
                nome, erro.Message);
            return Erro(erro.Message);
        }
    }

    private async Task<JsonNode> CalendarioAsync(JsonObject? argumentos, CancellationToken cancellationToken)
    {
        var (inicio, fim) = Periodo(argumentos, DiasMaximoCalendario);
        var refeicoes = await calendario.ListarAsync(inicio, fim, estudanteId: null, cancellationToken);

        return Serializar(new
        {
            Periodo = new { Inicio = inicio, Fim = fim },
            Refeicoes = refeicoes.Select(r => new
            {
                r.Data,
                DiaDaSemana = DiaDaSemana(r.Data),
                r.Turno,
                Horario = $"{r.Abertura:HH\\:mm} às {r.Fechamento:HH\\:mm}",
                Cardapio = r.Cardapio is null ? null : new
                {
                    r.Cardapio.Nome,
                    r.Cardapio.CategoriaNutricional,
                    Pratos = r.Cardapio.Pratos.Select(p => new { p.Nome, p.Tipo, p.Alergenos })
                },
                r.Reservas,
                Produzido = r.Producao?.QuantidadeProduzida,
                ObservacoesProducao = r.Producao?.Observacoes,
                Caixa = r.FechamentoCaixa is null ? null : new
                {
                    Dinheiro = r.FechamentoCaixa.ValorDinheiro,
                    Pix = r.FechamentoCaixa.ValorPix,
                    Total = r.FechamentoCaixa.ValorTotal
                },
                r.Observacoes
            }),
            Observacao = refeicoes.Count == 0 ? "Nenhuma refeição no calendário nesse período." : null
        });
    }

    private async Task<JsonNode> IndicadoresAsync(JsonObject? argumentos, CancellationToken cancellationToken)
    {
        var (inicio, fim) = Periodo(argumentos, DiasMaximoIndicadores);
        var dados = await dashboard.ObterAsync(inicio, fim, cancellationToken);
        var registros = dados.Registros;

        return Serializar(new
        {
            Periodo = new { Inicio = inicio, Fim = fim },
            Totais = new
            {
                Turnos = registros.Count,
                Produzido = registros.Sum(r => r.Produzido),
                Servido = registros.Sum(r => r.Servido),
                Excedente = registros.Sum(r => r.Excedente),
                Estudantes = registros.Sum(r => r.Estudantes),
                Externos = registros.Sum(r => r.Externos),
                ArrecadadoReal = Math.Round(registros.Sum(r => r.Real), 2),
                ArrecadadoEstimado = Math.Round(registros.Sum(r => r.Estimado), 2),
                Dinheiro = Math.Round(registros.Sum(r => r.Dinheiro), 2),
                Pix = Math.Round(registros.Sum(r => r.Pix), 2)
            },
            PorTurno = registros.Select(r => new
            {
                r.Data,
                DiaDaSemana = DiaDaSemana(r.Data),
                r.Turno,
                r.Produzido,
                r.Servido,
                r.Excedente,
                r.Estudantes,
                r.Externos,
                ArrecadadoReal = r.Real,
                ArrecadadoEstimado = r.Estimado
            }),
            Observacao = registros.Count == 0 ? "Sem produção nem consumo registrados nesse período." : null
        });
    }

    private async Task<JsonNode> FeedbacksAsync(JsonObject? argumentos, CancellationToken cancellationToken)
    {
        var inicio = DataOpcional(argumentos, "inicio");
        var fim = DataOpcional(argumentos, "fim");
        var status = TextoOpcional(argumentos, "status");
        var lista = await feedbacks.ListarAsync(status, inicio, fim, estudanteId: null, cancellationToken);
        var comNotas = lista.Where(f => f.Notas.Count > 0).ToList();

        return Serializar(new
        {
            Total = lista.Count,
            PorStatus = lista.GroupBy(f => f.Status).ToDictionary(g => g.Key, g => g.Count()),
            PorAssunto = lista.GroupBy(f => f.Categoria).ToDictionary(g => g.Key, g => g.Count()),
            Gerais = lista.Count(f => f.Refeicao is null),
            MediaDasNotas = comNotas.Count == 0
                ? null
                : comNotas.SelectMany(f => f.Notas)
                    .GroupBy(n => n.Key)
                    .ToDictionary(g => g.Key, g => Math.Round(g.Average(n => n.Value), 2)),
            MaisRecentes = lista.OrderByDescending(f => f.Data).ThenByDescending(f => f.Id).Take(FeedbacksMaximo).Select(f => new
            {
                f.Data,
                f.Status,
                Assunto = f.Categoria,
                f.Comentario,
                f.Notas,
                Refeicao = f.Refeicao is null ? "geral (sem refeição)" : $"{f.Refeicao.Turno} de {f.Refeicao.Data:yyyy-MM-dd} ({f.Refeicao.Cardapio})",
                Respondido = f.Respostas.Count > 0
            })
        });
    }

    private async Task<JsonNode> DiasSemFuncionamentoAsync(JsonObject? argumentos, CancellationToken cancellationToken)
    {
        var (inicio, fim) = Periodo(argumentos, 400);
        var dias = await diasSemFuncionamento.ListarAsync(inicio, fim, cancellationToken);
        return Serializar(dias.Select(d => new
        {
            d.Data,
            DiaDaSemana = DiaDaSemana(d.Data),
            Turno = d.Turno ?? "dia inteiro",
            d.Motivo
        }));
    }

    private async Task<JsonNode> RestauranteAsync(CancellationToken cancellationToken)
    {
        var r = await restaurante.ObterAsync(cancellationToken);
        if (r is null)
        {
            return Erro("Restaurante não encontrado.");
        }

        return Serializar(new
        {
            r.Nome,
            r.NomeResponsavel,
            r.Endereco,
            r.Cidade,
            r.Uf,
            Almoco = Turno(r.Almoco),
            Janta = Turno(r.Janta)
        });

        static object Turno(TurnoRestauranteViewModel t) => new
        {
            Horario = $"{t.Abertura:HH\\:mm} às {t.Fechamento:HH\\:mm}",
            t.PrecoAluno,
            t.PrecoVisitante
        };
    }

    // ---------- parâmetros ----------

    private static (DateOnly Inicio, DateOnly Fim) Periodo(JsonObject? argumentos, int diasMaximo)
    {
        var inicio = DataOpcional(argumentos, "inicio") ?? throw new ArgumentException("Informe inicio (AAAA-MM-DD).");
        var fim = DataOpcional(argumentos, "fim") ?? inicio;
        if (fim < inicio)
        {
            (inicio, fim) = (fim, inicio);
        }

        if (fim.DayNumber - inicio.DayNumber >= diasMaximo)
        {
            throw new ArgumentException($"Período grande demais: use no máximo {diasMaximo} dias por consulta.");
        }

        return (inicio, fim);
    }

    private static DateOnly? DataOpcional(JsonObject? argumentos, string nome)
    {
        var texto = TextoOpcional(argumentos, nome);
        if (texto is null)
        {
            return null;
        }

        return DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
            ? data
            : throw new ArgumentException($"{nome} deve estar no formato AAAA-MM-DD (recebido: {texto}).");
    }

    private static string? TextoOpcional(JsonObject? argumentos, string nome) =>
        argumentos?[nome] is JsonValue valor && valor.TryGetValue<string>(out var texto) && !string.IsNullOrWhiteSpace(texto)
            ? texto.Trim()
            : null;

    private static string DiaDaSemana(DateOnly data) =>
        data.ToString("dddd", CultureInfo.GetCultureInfo("pt-BR"));

    private static JsonNode Serializar<T>(T valor) => JsonSerializer.SerializeToNode(valor, Json) ?? new JsonObject();

    private static JsonNode Erro(string mensagem) => new JsonObject { ["erro"] = mensagem };

    // ---------- declarações ----------

    private static JsonObject Funcao(string nome, string descricao, JsonObject propriedades, string[] obrigatorios)
    {
        var parametros = new JsonObject { ["type"] = "object", ["properties"] = propriedades };
        if (obrigatorios.Length > 0)
        {
            parametros["required"] = new JsonArray(obrigatorios.Select(o => (JsonNode)JsonValue.Create(o)!).ToArray());
        }

        return new JsonObject { ["name"] = nome, ["description"] = descricao, ["parameters"] = parametros };
    }

    private static JsonObject Periodo(string descricao) => new()
    {
        ["inicio"] = Texto($"Data inicial (AAAA-MM-DD). {descricao}"),
        ["fim"] = Texto("Data final (AAAA-MM-DD), inclusive. Igual ao início para um dia só.")
    };

    private static JsonObject Texto(string descricao) => new() { ["type"] = "string", ["description"] = descricao };

    private static JsonObject Opcoes(string descricao, params string[] valores) => new()
    {
        ["type"] = "string",
        ["description"] = descricao,
        ["enum"] = new JsonArray(valores.Select(v => (JsonNode)JsonValue.Create(v)!).ToArray())
    };
}
