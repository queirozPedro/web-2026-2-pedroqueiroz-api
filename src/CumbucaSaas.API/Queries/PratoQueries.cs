using CumbucaSaas.Domain.Aggregates.PratoAggregate;
using CumbucaSaas.Domain.SeedWork;
using CumbucaSaas.Infrastructure;
using Dapper;
using Npgsql;

namespace CumbucaSaas.API.Queries;

public sealed record AlergenoViewModel(int Id, string Nome);

/// <summary>
/// Prato do restaurante. Tipo: "proteina", "proteina_vegetariana", "guarnicao", "salada",
/// "sobremesa", "bebida" ou "outros".
/// Alergenos: os nomes, em ordem. Cardapios: em quantos cardápios ele está.
/// </summary>
public sealed record PratoViewModel(
    int Id,
    string Nome,
    string Tipo,
    string? Descricao,
    IReadOnlyList<AlergenoViewModel> Alergenos,
    int Cardapios);

/// <summary>Prato dentro de um cardápio (na ordem do cardápio), com os nomes dos alergênicos.</summary>
public sealed record PratoDoCardapioViewModel(int Id, string Nome, string Tipo, IReadOnlyList<string> Alergenos);

public interface IPratoQueries
{
    /// <summary>Por tipo (na ordem da refeição, proteína primeiro) e nome.</summary>
    Task<IReadOnlyList<PratoViewModel>> ListarAsync(CancellationToken cancellationToken = default);

    Task<PratoViewModel?> ObterPorIdAsync(int id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AlergenoViewModel>> ListarAlergenosAsync(CancellationToken cancellationToken = default);
}

/// <summary>Leitura direta no PostgreSQL com Dapper, sempre restrita ao tenant da requisição.</summary>
public sealed class PratoQueries(string connectionString, ITenantAtual tenantAtual) : IPratoQueries
{
    private const string SqlBase = """
        SELECT p."Id", p."Nome", p."TipoId", p."Descricao",
               (SELECT COUNT(*) FROM "CardapiosPratos" cp WHERE cp."PratoId" = p."Id")::int AS "Cardapios"
        FROM "Pratos" p
        WHERE p."TenantId" = @tenantId
        """;

    public async Task<IReadOnlyList<PratoViewModel>> ListarAsync(CancellationToken cancellationToken = default)
    {
        await using var conexao = new NpgsqlConnection(connectionString);
        var linhas = (await conexao.QueryAsync<Linha>(new CommandDefinition(
            SqlBase + "\nORDER BY array_position(ARRAY[" + string.Join(",", TipoPrato.Ordem) + "], p.\"TipoId\"), p.\"Nome\"",
            new { tenantId = tenantAtual.Obrigatorio() },
            cancellationToken: cancellationToken))).ToList();

        var alergenos = await AlergenosDosPratosAsync(conexao, linhas.Select(l => l.Id).ToArray(), cancellationToken);
        return linhas.Select(l => Mapear(l, alergenos)).ToList();
    }

    public async Task<PratoViewModel?> ObterPorIdAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var conexao = new NpgsqlConnection(connectionString);
        var linha = await conexao.QuerySingleOrDefaultAsync<Linha>(new CommandDefinition(
            SqlBase + " AND p.\"Id\" = @id",
            new { id, tenantId = tenantAtual.Obrigatorio() },
            cancellationToken: cancellationToken));
        if (linha is null)
        {
            return null;
        }

        var alergenos = await AlergenosDosPratosAsync(conexao, [linha.Id], cancellationToken);
        return Mapear(linha, alergenos);
    }

    public async Task<IReadOnlyList<AlergenoViewModel>> ListarAlergenosAsync(CancellationToken cancellationToken = default)
    {
        await using var conexao = new NpgsqlConnection(connectionString);
        var alergenos = await conexao.QueryAsync<AlergenoViewModel>(new CommandDefinition(
            """SELECT "Id", "Nome" FROM "Alergenos" ORDER BY "Id" """,
            cancellationToken: cancellationToken));
        return alergenos.ToList();
    }

    /// <summary>
    /// Pratos de cada cardápio, na ordem do cardápio (para CardapioQueries e CalendarioQueries).
    /// Cardápio sem linha no dicionário não tem pratos.
    /// </summary>
    internal static async Task<IReadOnlyDictionary<int, IReadOnlyList<PratoDoCardapioViewModel>>> PratosDosCardapiosAsync(
        NpgsqlConnection conexao,
        int[] cardapioIds,
        CancellationToken cancellationToken)
    {
        if (cardapioIds.Length == 0)
        {
            return new Dictionary<int, IReadOnlyList<PratoDoCardapioViewModel>>();
        }

        const string sql = """
            SELECT cp."CardapioId", p."Id", p."Nome", p."TipoId",
                   ARRAY(SELECT a."Nome" FROM "PratosAlergenos" pa
                         JOIN "Alergenos" a ON a."Id" = pa."AlergenoId"
                         WHERE pa."PratoId" = p."Id" ORDER BY a."Id") AS "Alergenos"
            FROM "CardapiosPratos" cp
            JOIN "Pratos" p ON p."Id" = cp."PratoId"
            WHERE cp."CardapioId" = ANY(@cardapioIds)
            ORDER BY cp."CardapioId", cp."Ordem"
            """;

        var linhas = await conexao.QueryAsync<LinhaPratoDoCardapio>(new CommandDefinition(
            sql, new { cardapioIds }, cancellationToken: cancellationToken));

        return linhas
            .GroupBy(l => l.CardapioId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<PratoDoCardapioViewModel>)g
                    .Select(l => new PratoDoCardapioViewModel(
                        l.Id,
                        l.Nome,
                        Enumeration.FromValue<TipoPrato>(l.TipoId).Name,
                        l.Alergenos ?? []))
                    .ToList());
    }

    private static async Task<IReadOnlyDictionary<int, List<AlergenoViewModel>>> AlergenosDosPratosAsync(
        NpgsqlConnection conexao,
        int[] pratoIds,
        CancellationToken cancellationToken)
    {
        if (pratoIds.Length == 0)
        {
            return new Dictionary<int, List<AlergenoViewModel>>();
        }

        const string sql = """
            SELECT pa."PratoId", a."Id", a."Nome"
            FROM "PratosAlergenos" pa
            JOIN "Alergenos" a ON a."Id" = pa."AlergenoId"
            WHERE pa."PratoId" = ANY(@pratoIds)
            ORDER BY pa."PratoId", a."Id"
            """;

        var linhas = await conexao.QueryAsync<LinhaAlergeno>(new CommandDefinition(
            sql, new { pratoIds }, cancellationToken: cancellationToken));

        return linhas
            .GroupBy(l => l.PratoId)
            .ToDictionary(g => g.Key, g => g.Select(l => new AlergenoViewModel(l.Id, l.Nome)).ToList());
    }

    private static PratoViewModel Mapear(Linha linha, IReadOnlyDictionary<int, List<AlergenoViewModel>> alergenos) =>
        new(
            linha.Id,
            linha.Nome,
            Enumeration.FromValue<TipoPrato>(linha.TipoId).Name,
            linha.Descricao,
            alergenos.TryGetValue(linha.Id, out var lista) ? lista : [],
            linha.Cardapios);

    private sealed class Linha
    {
        public int Id { get; init; }
        public string Nome { get; init; } = "";
        public int TipoId { get; init; }
        public string? Descricao { get; init; }
        public int Cardapios { get; init; }
    }

    private sealed class LinhaAlergeno
    {
        public int PratoId { get; init; }
        public int Id { get; init; }
        public string Nome { get; init; } = "";
    }

    private sealed class LinhaPratoDoCardapio
    {
        public int CardapioId { get; init; }
        public int Id { get; init; }
        public string Nome { get; init; } = "";
        public int TipoId { get; init; }
        public string[]? Alergenos { get; init; }
    }
}
