using CumbucaSaas.API.PerfilUsuario;
using CumbucaSaas.Infrastructure;
using Dapper;
using Npgsql;

namespace CumbucaSaas.API.Queries;

/// <summary>Horário e preços (R$) de um turno, iguais todos os dias. Preços nulos = não configurados.</summary>
public sealed record TurnoRestauranteViewModel(
    TimeOnly Abertura,
    TimeOnly Fechamento,
    decimal? PrecoAluno,
    decimal? PrecoVisitante);

/// <summary>
/// Restaurante (tenant) do usuário logado. FotoUrl é um link temporário (1 hora) para a logo
/// no S3, ou nulo sem logo (o nome do campo ficou o antigo). CorTexto: texto sobre a
/// principal e a secundária.
/// </summary>
public sealed record RestauranteViewModel(
    int Id,
    string Nome,
    string NomeResponsavel,
    string? Endereco,
    string Cidade,
    string Uf,
    string CorPrincipal,
    string CorSecundaria,
    string CorTexto,
    string? FotoUrl,
    TurnoRestauranteViewModel Almoco,
    TurnoRestauranteViewModel Janta);

public interface IRestauranteQueries
{
    Task<RestauranteViewModel?> ObterAsync(CancellationToken cancellationToken = default);
}

/// <summary>Leitura direta no PostgreSQL com Dapper, do tenant da requisição.</summary>
public sealed class RestauranteQueries(string connectionString, ITenantAtual tenantAtual, IFotosPerfil fotos)
    : IRestauranteQueries
{
    public async Task<RestauranteViewModel?> ObterAsync(CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT t."Id", t."Nome", t."NomeResponsavel", t."Endereco", t."Cidade", t."Uf",
                   t."CorPrincipal", t."CorSecundaria", t."CorTexto", t."FotoChave",
                   t."AlmocoAbertura", t."AlmocoFechamento", t."AlmocoPrecoAluno", t."AlmocoPrecoVisitante",
                   t."JantaAbertura", t."JantaFechamento", t."JantaPrecoAluno", t."JantaPrecoVisitante"
            FROM "Tenants" t
            WHERE t."Id" = @tenantId
            """;

        await using var conexao = new NpgsqlConnection(connectionString);
        var tenant = await conexao.QuerySingleOrDefaultAsync<Linha>(new CommandDefinition(
            sql, new { tenantId = tenantAtual.Obrigatorio() }, cancellationToken: cancellationToken));
        if (tenant is null)
        {
            return null;
        }

        return new RestauranteViewModel(
            tenant.Id,
            tenant.Nome,
            tenant.NomeResponsavel,
            tenant.Endereco,
            tenant.Cidade,
            tenant.Uf.Trim(),
            tenant.CorPrincipal.Trim(),
            tenant.CorSecundaria.Trim(),
            tenant.CorTexto.Trim(),
            tenant.FotoChave is null ? null : await fotos.LinkTemporarioAsync(tenant.FotoChave),
            new TurnoRestauranteViewModel(
                TimeOnly.FromTimeSpan(tenant.AlmocoAbertura),
                TimeOnly.FromTimeSpan(tenant.AlmocoFechamento),
                tenant.AlmocoPrecoAluno,
                tenant.AlmocoPrecoVisitante),
            new TurnoRestauranteViewModel(
                TimeOnly.FromTimeSpan(tenant.JantaAbertura),
                TimeOnly.FromTimeSpan(tenant.JantaFechamento),
                tenant.JantaPrecoAluno,
                tenant.JantaPrecoVisitante));
    }

    private sealed class Linha
    {
        public int Id { get; init; }
        public string Nome { get; init; } = "";
        public string NomeResponsavel { get; init; } = "";
        public string? Endereco { get; init; }
        public string Cidade { get; init; } = "";
        public string Uf { get; init; } = "";
        public string CorPrincipal { get; init; } = "";
        public string CorSecundaria { get; init; } = "";
        public string CorTexto { get; init; } = "";
        public string? FotoChave { get; init; }

        // time chega como TimeSpan.
        public TimeSpan AlmocoAbertura { get; init; }
        public TimeSpan AlmocoFechamento { get; init; }
        public decimal? AlmocoPrecoAluno { get; init; }
        public decimal? AlmocoPrecoVisitante { get; init; }
        public TimeSpan JantaAbertura { get; init; }
        public TimeSpan JantaFechamento { get; init; }
        public decimal? JantaPrecoAluno { get; init; }
        public decimal? JantaPrecoVisitante { get; init; }
    }
}
