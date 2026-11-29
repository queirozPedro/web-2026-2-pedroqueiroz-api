using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.FeedbackAggregate;

public interface IFeedbackRepository : IRepository<Feedback>
{
    Feedback Adicionar(Feedback feedback);

    Task<Feedback?> ObterAsync(int id, CancellationToken cancellationToken = default);

    Task<bool> ExisteCategoriaAsync(int categoriaFeedbackId, CancellationToken cancellationToken = default);

    /// <summary>A refeição tem algum feedback? Com <paramref name="estudanteId"/>, só os desse estudante.</summary>
    Task<bool> ExisteNaRefeicaoAsync(int calendarioRefeicaoId, int? estudanteId = null, CancellationToken cancellationToken = default);
}
