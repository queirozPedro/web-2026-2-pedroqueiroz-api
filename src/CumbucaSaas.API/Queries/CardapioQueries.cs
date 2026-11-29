using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.SeedWork;
using CumbucaSaas.Infrastructure;
using Dapper;
using Npgsql;

namespace CumbucaSaas.API.Queries;

/// <summary>
/// Cardápio do restaurante. Turno: "almoco" ou "janta". Pratos: na ordem do cardápio, com os
/// alergênicos. DiasAtribuidos: em quantos dias do calendário ele está.
/// </summary>
public sealed record CardapioViewModel(
    int Id,
    string Nome,
    string Turno,
    IReadOnlyList<PratoDoCardapioViewModel> Pratos,
    string CategoriaNutricional,
    int DiasAtribuidos);

public interface ICardapioQueries
{
    /// <summary>Em ordem alfabética. <paramref name="turno"/> ("almoco"/"janta") filtra quando informado.</summary>
    Task<IReadOnlyList<CardapioViewModel>> ListarAsync(string? turno, CancellationToken cancellationToken = default);

    Task<CardapioViewModel?> ObterPorIdAsync(int id, CancellationToken cancellationToken = default);
}

/// <summary>Leitura direta no PostgreSQL com Dapper, sempre restrita ao tenant da requisição.</summary>
public sealed class CardapioQueries(string connectionString, ITenantAtual tenantAtual) : ICardapioQueries
{
    private const string SqlBase = """
        SELECT ca."Id", ca."Nome", ca."TurnoId", ca."CategoriaNutricional",
               (SELECT COUNT(*) FROM "CalendarioRefeicoes" c WHERE c."CardapioId" = ca."Id")::int AS "DiasAtribuidos"
        FROM "Cardapios" ca
        WHERE ca."TenantId" = @tenantId
        """;

    public async Task<IReadOnlyList<CardapioViewModel>> ListarAsync(
        string? turno,
        CancellationToken cancellationToken = default)
    {
        int? turnoId = Enumeration.TryFromName<Turno>(turno, out var filtro) ? filtro.Id : null;
        var sql = SqlBase
                  + (turnoId is null ? "" : " AND ca.\"TurnoId\" = @turnoId")
                  + "\nORDER BY ca.\"TurnoId\", ca.\"Nome\"";

        await using var conexao = new NpgsqlConnection(connectionString);
        var linhas = (await conexao.QueryAsync<Linha>(new CommandDefinition(
            sql, new { tenantId = tenantAtual.Obrigatorio(), turnoId }, cancellationToken: cancellationToken))).ToList();

        var pratos = await PratoQueries.PratosDosCardapiosAsync(
            conexao, linhas.Select(l => l.Id).ToArray(), cancellationToken);
        return linhas.Select(l => Mapear(l, pratos)).ToList();
    }

    public async Task<CardapioViewModel?> ObterPorIdAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var conexao = new NpgsqlConnection(connectionString);
        var linha = await conexao.QuerySingleOrDefaultAsync<Linha>(new CommandDefinition(
            SqlBase + " AND ca.\"Id\" = @id",
            new { id, tenantId = tenantAtual.Obrigatorio() },
            cancellationToken: cancellationToken));

        if (linha is null)
        {
            return null;
        }

        var pratos = await PratoQueries.PratosDosCardapiosAsync(conexao, [linha.Id], cancellationToken);
        return Mapear(linha, pratos);
    }

    private static CardapioViewModel Mapear(
        Linha linha,
        IReadOnlyDictionary<int, IReadOnlyList<PratoDoCardapioViewModel>> pratos) =>
        new(
            linha.Id,
            linha.Nome,
            Enumeration.FromValue<Turno>(linha.TurnoId).Name,
            pratos.TryGetValue(linha.Id, out var lista) ? lista : [],
            linha.CategoriaNutricional,
            linha.DiasAtribuidos);

    private sealed class Linha
    {
        public int Id { get; init; }
        public string Nome { get; init; } = "";
        public int TurnoId { get; init; }
        public string CategoriaNutricional { get; init; } = "";
        public int DiasAtribuidos { get; init; }
    }
}
