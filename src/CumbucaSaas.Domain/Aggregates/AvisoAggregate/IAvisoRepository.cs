using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.AvisoAggregate;

public interface IAvisoRepository : IRepository<Aviso>
{
    Aviso Adicionar(Aviso aviso);

    void Remover(Aviso aviso);

    Task<Aviso?> ObterAsync(int id, CancellationToken cancellationToken = default);
}
