using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.PratoAggregate;

public interface IPratoRepository : IRepository<Prato>
{
    Prato Adicionar(Prato prato);

    void Remover(Prato prato);

    /// <summary>Com os alergênicos.</summary>
    Task<Prato?> ObterAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Já existe um prato com esse nome? <paramref name="ignorarId"/> exclui o próprio numa edição.</summary>
    Task<bool> ExisteNomeAsync(string nome, int? ignorarId = null, CancellationToken cancellationToken = default);

    /// <summary>Dos Ids informados, os que não são pratos do restaurante.</summary>
    Task<IReadOnlyList<int>> InexistentesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Dos Ids informados, os que não são alergênicos cadastrados.</summary>
    Task<IReadOnlyList<int>> AlergenosInexistentesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Em quantos cardápios o prato está.</summary>
    Task<int> ContarCardapiosAsync(int pratoId, CancellationToken cancellationToken = default);
}
