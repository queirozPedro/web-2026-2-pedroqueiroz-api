using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.ReservaAggregate;

public interface IReservaRepository : IRepository<Reserva>
{
    Reserva Adicionar(Reserva reserva);

    void Remover(Reserva reserva);

    Task<Reserva?> ObterAsync(int estudanteId, int calendarioRefeicaoId, CancellationToken cancellationToken = default);

    /// <summary>Todas as reservas de uma refeição (para tirá-las junto com a refeição).</summary>
    Task<IReadOnlyList<Reserva>> ListarDaRefeicaoAsync(int calendarioRefeicaoId, CancellationToken cancellationToken = default);
}
