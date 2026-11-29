using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.EstudanteAggregate;

public interface IEstudanteRepository : IRepository<Estudante>
{
    Estudante Adicionar(Estudante estudante);

    Task<Estudante?> ObterAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Recebe o e-mail já normalizado (Estudante.NormalizarEmail).</summary>
    Task<Estudante?> ObterPorEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary><paramref name="ignorarId"/> exclui o próprio estudante numa edição.</summary>
    Task<bool> ExisteMatriculaAsync(string matricula, int? ignorarId = null, CancellationToken cancellationToken = default);

    /// <summary>Recebe o e-mail já normalizado (Estudante.NormalizarEmail).</summary>
    Task<bool> ExisteEmailAsync(string email, CancellationToken cancellationToken = default);
}
