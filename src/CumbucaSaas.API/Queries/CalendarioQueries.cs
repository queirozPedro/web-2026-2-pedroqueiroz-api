using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.SeedWork;
using CumbucaSaas.Infrastructure;
using Dapper;
using Npgsql;

namespace CumbucaSaas.API.Queries;

/// <summary>Cardápio atribuído ao dia, com os pratos na ordem do cardápio.</summary>
public sealed record CardapioDoDiaViewModel(
    int Id,
    string Nome,
    IReadOnlyList<PratoDoCardapioViewModel> Pratos,
    string CategoriaNutricional);

/// <summary>Produção do turno; quilos e pessoas vêm nulos quando não foram informados.</summary>
public sealed record ProducaoViewModel(
    int QuantidadeProduzida,
    string? Observacoes,
    decimal? QuilosProduzidos,
    decimal? QuilosSobra,
    int? PessoasAtendidas);

/// <summary>Valores informados no fechamento; ValorTotal é o arrecadado real do turno.</summary>
public sealed record FechamentoCaixaViewModel(decimal ValorDinheiro, decimal ValorPix, decimal ValorTotal);

/// <summary>
/// Refeição do calendário (um dia num turno). Datas saem como "YYYY-MM-DD", horários como
/// "HH:mm:ss" e o turno pelo Name. Cardápio, produção e caixa vêm nulos enquanto não existirem.
/// CardapioTravado: já tem consumo ou feedback (o cardápio não pode mais ser trocado).
/// PossuiMovimento: tem produção, caixa, consumo ou feedback (o dia não pode ser tirado).
/// Reservas: quantos estudantes disseram que vão comer. Reservada: o estudante logado reservou
/// (sempre false para o funcionário).
/// </summary>
public sealed record CalendarioRefeicaoViewModel(
    int Id,
    DateOnly Data,
    string Turno,
    TimeOnly Abertura,
    TimeOnly Fechamento,
    string? Observacoes,
    CardapioDoDiaViewModel? Cardapio,
    ProducaoViewModel? Producao,
    FechamentoCaixaViewModel? FechamentoCaixa,
    bool CardapioTravado,
    bool PossuiMovimento,
    int Reservas,
    bool Reservada);

public interface ICalendarioQueries
{
    /// <summary>
    /// Turnos em ordem cronológica (almoço antes da janta). Sem período, devolve todos.
    /// <paramref name="estudanteId"/>: marca as refeições que esse estudante reservou.
    /// </summary>
    Task<IReadOnlyList<CalendarioRefeicaoViewModel>> ListarAsync(
        DateOnly? inicio,
        DateOnly? fim,
        int? estudanteId,
        CancellationToken cancellationToken = default);

    Task<CalendarioRefeicaoViewModel?> ObterPorIdAsync(
        int id,
        int? estudanteId,
        CancellationToken cancellationToken = default);
}

/// <summary>Leitura direta no PostgreSQL com Dapper, sem passar pelo EF nem pelo domínio.</summary>
public sealed class CalendarioQueries(string connectionString, ITenantAtual tenantAtual) : ICalendarioQueries
{
    private const string SqlBase = """
        SELECT c."Id", c."Data", c."TurnoId", c."Abertura", c."Fechamento", c."Observacoes",
               ca."Id" AS "CardapioId", ca."Nome" AS "CardapioNome", ca."CategoriaNutricional",
               pr."QuantidadeProduzida", pr."Observacoes" AS "ObservacoesProducao",
               pr."QuilosProduzidos", pr."QuilosSobra", pr."PessoasAtendidas",
               fc."ValorDinheiro", fc."ValorPix",
               EXISTS (SELECT 1 FROM "RegistrosConsumo" r WHERE r."CalendarioRefeicaoId" = c."Id")
                   OR EXISTS (SELECT 1 FROM "Feedbacks" f WHERE f."CalendarioRefeicaoId" = c."Id") AS "CardapioTravado",
               (SELECT COUNT(*) FROM "Reservas" rs WHERE rs."CalendarioRefeicaoId" = c."Id")::int AS "Reservas",
               EXISTS (SELECT 1 FROM "Reservas" rs
                       WHERE rs."CalendarioRefeicaoId" = c."Id" AND rs."EstudanteId" = @estudanteId) AS "Reservada"
        FROM "CalendarioRefeicoes" c
        LEFT JOIN "Cardapios" ca ON ca."Id" = c."CardapioId"
        LEFT JOIN "Producoes" pr ON pr."CalendarioRefeicaoId" = c."Id"
        LEFT JOIN "FechamentosCaixa" fc ON fc."CalendarioRefeicaoId" = c."Id"
        """;

    public async Task<IReadOnlyList<CalendarioRefeicaoViewModel>> ListarAsync(
        DateOnly? inicio,
        DateOnly? fim,
        int? estudanteId,
        CancellationToken cancellationToken = default)
    {
        // As datas vão como texto ISO e o PostgreSQL converte para date: evita a
        // conversão de DateOnly/DateTime para timestamp nos parâmetros.
        var condicoes = new List<string> { """c."TenantId" = @tenantId""" };
        if (inicio is not null)
        {
            condicoes.Add("""c."Data" >= CAST(@inicio AS date)""");
        }

        if (fim is not null)
        {
            condicoes.Add("""c."Data" <= CAST(@fim AS date)""");
        }

        var sql = SqlBase
            + "\nWHERE " + string.Join(" AND ", condicoes)
            + "\nORDER BY c.\"Data\", c.\"TurnoId\"";

        await using var conexao = new NpgsqlConnection(connectionString);
        var linhas = (await conexao.QueryAsync<Linha>(new CommandDefinition(
            sql,
            new
            {
                tenantId = tenantAtual.Obrigatorio(),
                inicio = inicio?.ToString("yyyy-MM-dd"),
                fim = fim?.ToString("yyyy-MM-dd"),
                // Sem estudante, nenhuma reserva bate (Ids começam em 1).
                estudanteId = estudanteId ?? 0
            },
            cancellationToken: cancellationToken))).ToList();

        var pratos = await PratosAsync(conexao, linhas, cancellationToken);
        return linhas.Select(l => Mapear(l, pratos)).ToList();
    }

    public async Task<CalendarioRefeicaoViewModel?> ObterPorIdAsync(
        int id,
        int? estudanteId,
        CancellationToken cancellationToken = default)
    {
        await using var conexao = new NpgsqlConnection(connectionString);
        var linha = await conexao.QuerySingleOrDefaultAsync<Linha>(new CommandDefinition(
            SqlBase + "\nWHERE c.\"Id\" = @id AND c.\"TenantId\" = @tenantId",
            new { id, tenantId = tenantAtual.Obrigatorio(), estudanteId = estudanteId ?? 0 },
            cancellationToken: cancellationToken));
        if (linha is null)
        {
            return null;
        }

        var pratos = await PratosAsync(conexao, [linha], cancellationToken);
        return Mapear(linha, pratos);
    }

    private static Task<IReadOnlyDictionary<int, IReadOnlyList<PratoDoCardapioViewModel>>> PratosAsync(
        NpgsqlConnection conexao,
        IEnumerable<Linha> linhas,
        CancellationToken cancellationToken) =>
        PratoQueries.PratosDosCardapiosAsync(
            conexao,
            linhas.Where(l => l.CardapioId is not null).Select(l => l.CardapioId!.Value).Distinct().ToArray(),
            cancellationToken);

    private static CalendarioRefeicaoViewModel Mapear(
        Linha linha,
        IReadOnlyDictionary<int, IReadOnlyList<PratoDoCardapioViewModel>> pratos) =>
        new(
            linha.Id,
            DateOnly.FromDateTime(linha.Data),
            Enumeration.FromValue<Turno>(linha.TurnoId).Name,
            TimeOnly.FromTimeSpan(linha.Abertura),
            TimeOnly.FromTimeSpan(linha.Fechamento),
            linha.Observacoes,
            // Sem linha na tabela do LEFT JOIN, as colunas dela chegam nulas.
            linha.CardapioId is null
                ? null
                : new CardapioDoDiaViewModel(
                    linha.CardapioId.Value,
                    linha.CardapioNome!,
                    pratos.TryGetValue(linha.CardapioId.Value, out var lista) ? lista : [],
                    linha.CategoriaNutricional!),
            linha.QuantidadeProduzida is null
                ? null
                : new ProducaoViewModel(
                    linha.QuantidadeProduzida.Value,
                    linha.ObservacoesProducao,
                    linha.QuilosProduzidos,
                    linha.QuilosSobra,
                    linha.PessoasAtendidas),
            linha.ValorDinheiro is null
                ? null
                : new FechamentoCaixaViewModel(
                    linha.ValorDinheiro.Value,
                    linha.ValorPix!.Value,
                    linha.ValorDinheiro.Value + linha.ValorPix!.Value),
            linha.CardapioTravado,
            linha.CardapioTravado || linha.QuantidadeProduzida is not null || linha.ValorDinheiro is not null,
            linha.Reservas,
            linha.Reservada);

    /// <summary>Formato bruto do Npgsql: date chega como DateTime e time como TimeSpan.</summary>
    private sealed class Linha
    {
        public int Id { get; init; }
        public DateTime Data { get; init; }
        public int TurnoId { get; init; }
        public TimeSpan Abertura { get; init; }
        public TimeSpan Fechamento { get; init; }
        public string? Observacoes { get; init; }
        public int? CardapioId { get; init; }
        public string? CardapioNome { get; init; }
        public string? CategoriaNutricional { get; init; }
        public int? QuantidadeProduzida { get; init; }
        public string? ObservacoesProducao { get; init; }
        public decimal? QuilosProduzidos { get; init; }
        public decimal? QuilosSobra { get; init; }
        public int? PessoasAtendidas { get; init; }
        public decimal? ValorDinheiro { get; init; }
        public decimal? ValorPix { get; init; }
        public bool CardapioTravado { get; init; }
        public int Reservas { get; init; }
        public bool Reservada { get; init; }
    }
}
