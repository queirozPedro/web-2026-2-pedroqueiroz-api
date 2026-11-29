using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.SeedWork;
using CumbucaSaas.Infrastructure;
using Dapper;
using Npgsql;

namespace CumbucaSaas.API.Queries;

/// <summary>Dia sem funcionamento. Turno: "almoco", "janta" ou nulo (o dia inteiro).</summary>
public sealed record DiaSemFuncionamentoViewModel(int Id, DateOnly Data, string? Turno, string Motivo);

/// <summary>
/// Aviso do restaurante. PublicadoEm em UTC; ExpiraEm é o último dia em que aparece (nulo =
/// sem prazo). Autor: nome do funcionário (ou o e-mail, se ainda não tiver nome). Vigente:
/// ainda aparece hoje.
/// </summary>
public sealed record AvisoViewModel(
    int Id,
    string Titulo,
    string Mensagem,
    DateTime PublicadoEm,
    DateOnly? ExpiraEm,
    string Autor,
    bool Vigente);

public interface IDiaSemFuncionamentoQueries
{
    /// <summary>Em ordem de data (o dia inteiro antes dos turnos). Sem período, todos.</summary>
    Task<IReadOnlyList<DiaSemFuncionamentoViewModel>> ListarAsync(
        DateOnly? inicio,
        DateOnly? fim,
        CancellationToken cancellationToken = default);
}

public interface IAvisoQueries
{
    /// <summary>
    /// Do mais recente para o mais antigo. Com <paramref name="somenteVigentes"/>, só os que
    /// aparecem em <paramref name="hoje"/>; sem, todos (tela do funcionário).
    /// </summary>
    Task<IReadOnlyList<AvisoViewModel>> ListarAsync(DateOnly hoje, bool somenteVigentes, CancellationToken cancellationToken = default);

    Task<AvisoViewModel?> ObterPorIdAsync(int id, DateOnly hoje, CancellationToken cancellationToken = default);
}

/// <summary>Leitura direta no PostgreSQL com Dapper, sempre restrita ao tenant da requisição.</summary>
public sealed class DiaSemFuncionamentoQueries(string connectionString, ITenantAtual tenantAtual)
    : IDiaSemFuncionamentoQueries
{
    public async Task<IReadOnlyList<DiaSemFuncionamentoViewModel>> ListarAsync(
        DateOnly? inicio,
        DateOnly? fim,
        CancellationToken cancellationToken = default)
    {
        var condicoes = new List<string> { """d."TenantId" = @tenantId""" };
        if (inicio is not null)
        {
            condicoes.Add("""d."Data" >= CAST(@inicio AS date)""");
        }

        if (fim is not null)
        {
            condicoes.Add("""d."Data" <= CAST(@fim AS date)""");
        }

        var sql = """
            SELECT d."Id", d."Data", d."TurnoId", d."Motivo"
            FROM "DiasSemFuncionamento" d
            """
            + "\nWHERE " + string.Join(" AND ", condicoes)
            + "\nORDER BY d.\"Data\", d.\"TurnoId\" NULLS FIRST";

        await using var conexao = new NpgsqlConnection(connectionString);
        var linhas = await conexao.QueryAsync<Linha>(new CommandDefinition(
            sql,
            new
            {
                tenantId = tenantAtual.Obrigatorio(),
                inicio = inicio?.ToString("yyyy-MM-dd"),
                fim = fim?.ToString("yyyy-MM-dd")
            },
            cancellationToken: cancellationToken));

        return linhas
            .Select(l => new DiaSemFuncionamentoViewModel(
                l.Id,
                DateOnly.FromDateTime(l.Data),
                l.TurnoId is null ? null : Enumeration.FromValue<Turno>(l.TurnoId.Value).Name,
                l.Motivo))
            .ToList();
    }

    private sealed class Linha
    {
        public int Id { get; init; }
        public DateTime Data { get; init; }
        public int? TurnoId { get; init; }
        public string Motivo { get; init; } = "";
    }
}

/// <summary>Leitura direta no PostgreSQL com Dapper, sempre restrita ao tenant da requisição.</summary>
public sealed class AvisoQueries(string connectionString, ITenantAtual tenantAtual) : IAvisoQueries
{
    private const string SqlBase = """
        SELECT a."Id", a."Titulo", a."Mensagem", a."PublicadoEm", a."ExpiraEm",
               COALESCE(u."Nome", u."Email") AS "Autor"
        FROM "Avisos" a
        JOIN "Usuarios" u ON u."Id" = a."AutorUsuarioId"
        WHERE a."TenantId" = @tenantId
        """;

    public async Task<IReadOnlyList<AvisoViewModel>> ListarAsync(
        DateOnly hoje,
        bool somenteVigentes,
        CancellationToken cancellationToken = default)
    {
        var sql = SqlBase
            + (somenteVigentes ? "\nAND (a.\"ExpiraEm\" IS NULL OR a.\"ExpiraEm\" >= CAST(@hoje AS date))" : "")
            + "\nORDER BY a.\"PublicadoEm\" DESC, a.\"Id\" DESC";

        await using var conexao = new NpgsqlConnection(connectionString);
        var linhas = await conexao.QueryAsync<Linha>(new CommandDefinition(
            sql,
            new { tenantId = tenantAtual.Obrigatorio(), hoje = hoje.ToString("yyyy-MM-dd") },
            cancellationToken: cancellationToken));

        return linhas.Select(l => Mapear(l, hoje)).ToList();
    }

    public async Task<AvisoViewModel?> ObterPorIdAsync(int id, DateOnly hoje, CancellationToken cancellationToken = default)
    {
        await using var conexao = new NpgsqlConnection(connectionString);
        var linha = await conexao.QuerySingleOrDefaultAsync<Linha>(new CommandDefinition(
            SqlBase + " AND a.\"Id\" = @id",
            new { id, tenantId = tenantAtual.Obrigatorio() },
            cancellationToken: cancellationToken));

        return linha is null ? null : Mapear(linha, hoje);
    }

    private static AvisoViewModel Mapear(Linha linha, DateOnly hoje)
    {
        DateOnly? expiraEm = linha.ExpiraEm is null ? null : DateOnly.FromDateTime(linha.ExpiraEm.Value);
        return new AvisoViewModel(
            linha.Id,
            linha.Titulo,
            linha.Mensagem,
            DateTime.SpecifyKind(linha.PublicadoEm, DateTimeKind.Utc),
            expiraEm,
            linha.Autor,
            expiraEm is null || expiraEm >= hoje);
    }

    /// <summary>Formato bruto do Npgsql: date chega como DateTime.</summary>
    private sealed class Linha
    {
        public int Id { get; init; }
        public string Titulo { get; init; } = "";
        public string Mensagem { get; init; } = "";
        public DateTime PublicadoEm { get; init; }
        public DateTime? ExpiraEm { get; init; }
        public string Autor { get; init; } = "";
    }
}
