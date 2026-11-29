using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.DiaSemFuncionamentoAggregate;

public interface IDiaSemFuncionamentoRepository : IRepository<DiaSemFuncionamento>
{
    DiaSemFuncionamento Adicionar(DiaSemFuncionamento dia);

    void Remover(DiaSemFuncionamento dia);

    Task<DiaSemFuncionamento?> ObterAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Registros da data (o dia inteiro e/ou um dos turnos).</summary>
    Task<IReadOnlyList<DiaSemFuncionamento>> ListarDaDataAsync(DateOnly data, CancellationToken cancellationToken = default);

    /// <summary>O restaurante está fechado nesse dia e turno? Devolve o registro que fecha.</summary>
    Task<DiaSemFuncionamento?> FechadoAsync(DateOnly data, Turno turno, CancellationToken cancellationToken = default);
}
