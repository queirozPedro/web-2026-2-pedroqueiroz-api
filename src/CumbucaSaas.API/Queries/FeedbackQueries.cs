using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.Aggregates.FeedbackAggregate;
using CumbucaSaas.Domain.SeedWork;
using CumbucaSaas.Infrastructure;
using Dapper;
using Npgsql;

namespace CumbucaSaas.API.Queries;

/// <summary>
/// Assunto do feedback. Criterios: nomes dos critérios que a avaliação de uma refeição com este
/// assunto pede (ex.: "tempo_espera", "organizacao"), na ordem da tela.
/// </summary>
public sealed record CategoriaFeedbackViewModel(int Id, string Nome, string Descricao, IReadOnlyList<string> Criterios);

public interface IFeedbackQueries
{
    Task<FeedbackViewModel?> ObterPorIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Feedbacks do mais recente para o mais antigo. Filtros opcionais: status
    /// ("novo", "em_analise", "resolvido"), período e estudante (histórico dele).
    /// </summary>
    Task<IReadOnlyList<FeedbackViewModel>> ListarAsync(
        string? status,
        DateOnly? inicio,
        DateOnly? fim,
        int? estudanteId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CategoriaFeedbackViewModel>> ListarCategoriasAsync(CancellationToken cancellationToken = default);
}

/// <summary>Leitura direta no PostgreSQL com Dapper, sem passar pelo EF nem pelo domínio.</summary>
public sealed class FeedbackQueries(string connectionString, ITenantAtual tenantAtual) : IFeedbackQueries
{
    /// <summary>
    /// Uma linha por avaliação; FeedbackQueries.Agrupar junta as notas de cada feedback.
    /// Também usado pelo dashboard (DashboardQueries), com o filtro de período.
    /// </summary>
    internal const string SqlBase = """
        SELECT f."Id", f."Data", f."StatusId", cf."Nome" AS "Categoria", f."Comentario",
               a."CategoriaId", a."Nota",
               fr."Id" AS "RefeicaoId", fr."Data" AS "RefeicaoData", fr."TurnoId" AS "RefeicaoTurnoId",
               fca."Nome" AS "CardapioNome"
        FROM "Feedbacks" f
        JOIN "CategoriasFeedback" cf ON cf."Id" = f."CategoriaFeedbackId"
        LEFT JOIN "Avaliacoes" a ON a."FeedbackId" = f."Id"
        LEFT JOIN "CalendarioRefeicoes" fr ON fr."Id" = f."CalendarioRefeicaoId"
        LEFT JOIN "Cardapios" fca ON fca."Id" = fr."CardapioId"
        """;

    public async Task<FeedbackViewModel?> ObterPorIdAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var conexao = new NpgsqlConnection(connectionString);
        var linhas = await conexao.QueryAsync<LinhaFeedback>(new CommandDefinition(
            SqlBase + "\nWHERE f.\"Id\" = @id AND f.\"TenantId\" = @tenantId",
            new { id, tenantId = tenantAtual.Obrigatorio() },
            cancellationToken: cancellationToken));

        var respostas = await RespostasAsync(conexao, [id], cancellationToken);
        return Agrupar(linhas, respostas).FirstOrDefault();
    }

    public async Task<IReadOnlyList<FeedbackViewModel>> ListarAsync(
        string? status,
        DateOnly? inicio,
        DateOnly? fim,
        int? estudanteId,
        CancellationToken cancellationToken = default)
    {
        int? statusId = Enumeration.TryFromName<StatusFeedback>(status, out var filtro) ? filtro.Id : null;

        // Datas como texto ISO convertidas no PostgreSQL (evita DateOnly -> timestamp nos parâmetros).
        var condicoes = new List<string> { "f.\"TenantId\" = @tenantId" };
        if (statusId is not null)
        {
            condicoes.Add("f.\"StatusId\" = @statusId");
        }

        if (inicio is not null)
        {
            condicoes.Add("f.\"Data\" >= CAST(@inicio AS date)");
        }

        if (fim is not null)
        {
            condicoes.Add("f.\"Data\" <= CAST(@fim AS date)");
        }

        if (estudanteId is not null)
        {
            condicoes.Add("f.\"EstudanteId\" = @estudanteId");
        }

        var sql = SqlBase
            + "\nWHERE " + string.Join(" AND ", condicoes)
            + "\nORDER BY f.\"Data\" DESC, f.\"Id\" DESC";

        await using var conexao = new NpgsqlConnection(connectionString);
        var linhas = await conexao.QueryAsync<LinhaFeedback>(new CommandDefinition(
            sql,
            new
            {
                tenantId = tenantAtual.Obrigatorio(),
                statusId,
                inicio = inicio?.ToString("yyyy-MM-dd"),
                fim = fim?.ToString("yyyy-MM-dd"),
                estudanteId
            },
            cancellationToken: cancellationToken));

        var lista = linhas.ToList();
        var respostas = await RespostasAsync(conexao, lista.Select(l => l.Id).Distinct().ToArray(), cancellationToken);
        return Agrupar(lista, respostas);
    }

    public async Task<IReadOnlyList<CategoriaFeedbackViewModel>> ListarCategoriasAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT "Id", "Nome", "Descricao" FROM "CategoriasFeedback" ORDER BY "Id"
            """;

        await using var conexao = new NpgsqlConnection(connectionString);
        var categorias = await conexao.QueryAsync<(int Id, string Nome, string Descricao)>(
            new CommandDefinition(sql, cancellationToken: cancellationToken));

        return categorias
            .Select(c => new CategoriaFeedbackViewModel(
                c.Id, c.Nome, c.Descricao, CategoriaAvaliacao.DoAssunto(c.Id).Select(x => x.Name).ToList()))
            .ToList();
    }

    /// <summary>Respostas da equipe de cada feedback, da mais antiga para a mais nova.</summary>
    internal static async Task<IReadOnlyDictionary<int, List<RespostaFeedbackViewModel>>> RespostasAsync(
        NpgsqlConnection conexao,
        int[] feedbackIds,
        CancellationToken cancellationToken)
    {
        if (feedbackIds.Length == 0)
        {
            return new Dictionary<int, List<RespostaFeedbackViewModel>>();
        }

        const string sql = """
            SELECT r."FeedbackId", r."Id", r."Texto", r."CriadaEm", COALESCE(u."Nome", u."Email") AS "Autor"
            FROM "RespostasFeedback" r
            JOIN "Usuarios" u ON u."Id" = r."UsuarioId"
            WHERE r."FeedbackId" = ANY(@feedbackIds)
            ORDER BY r."FeedbackId", r."CriadaEm", r."Id"
            """;

        var linhas = await conexao.QueryAsync<LinhaResposta>(new CommandDefinition(
            sql, new { feedbackIds }, cancellationToken: cancellationToken));

        return linhas
            .GroupBy(l => l.FeedbackId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(l => new RespostaFeedbackViewModel(
                        l.Id, l.Texto, DateTime.SpecifyKind(l.CriadaEm, DateTimeKind.Utc), l.Autor))
                    .ToList());
    }

    /// <summary>O LEFT JOIN traz uma linha por avaliação; junta as notas de cada feedback, mantendo a ordem.</summary>
    internal static List<FeedbackViewModel> Agrupar(
        IEnumerable<LinhaFeedback> linhas,
        IReadOnlyDictionary<int, List<RespostaFeedbackViewModel>> respostas) =>
        linhas
            .GroupBy(l => l.Id)
            .Select(grupo =>
            {
                var primeira = grupo.First();
                var notas = grupo
                    .Where(l => l.CategoriaId is not null)
                    .ToDictionary(
                        l => Enumeration.FromValue<CategoriaAvaliacao>(l.CategoriaId!.Value).Name,
                        l => l.Nota!.Value);

                return new FeedbackViewModel(
                    primeira.Id,
                    DateOnly.FromDateTime(primeira.Data),
                    Enumeration.FromValue<StatusFeedback>(primeira.StatusId).Name,
                    primeira.Categoria,
                    primeira.Comentario,
                    notas,
                    primeira.RefeicaoId is null
                        ? null
                        : new RefeicaoAvaliadaViewModel(
                            primeira.RefeicaoId.Value,
                            DateOnly.FromDateTime(primeira.RefeicaoData!.Value),
                            Enumeration.FromValue<Turno>(primeira.RefeicaoTurnoId!.Value).Name,
                            primeira.CardapioNome),
                    respostas.TryGetValue(primeira.Id, out var lista) ? lista : []);
            })
            .ToList();

    private sealed class LinhaResposta
    {
        public int FeedbackId { get; init; }
        public int Id { get; init; }
        public string Texto { get; init; } = "";
        public DateTime CriadaEm { get; init; }
        public string Autor { get; init; } = "";
    }

    /// <summary>Formato bruto do Npgsql: date chega como DateTime.</summary>
    internal sealed class LinhaFeedback
    {
        public int Id { get; init; }
        public DateTime Data { get; init; }
        public int StatusId { get; init; }
        public string Categoria { get; init; } = "";
        public string Comentario { get; init; } = "";
        public int? CategoriaId { get; init; }
        public int? Nota { get; init; }
        public int? RefeicaoId { get; init; }
        public DateTime? RefeicaoData { get; init; }
        public int? RefeicaoTurnoId { get; init; }
        public string? CardapioNome { get; init; }
    }
}
