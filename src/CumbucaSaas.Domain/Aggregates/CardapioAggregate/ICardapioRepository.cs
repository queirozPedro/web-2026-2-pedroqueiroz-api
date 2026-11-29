using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.CardapioAggregate;

public interface ICardapioRepository : IRepository<Cardapio>
{
    Cardapio Adicionar(Cardapio cardapio);

    void Remover(Cardapio cardapio);

    Task<Cardapio?> ObterAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Já existe um cardápio com esse nome no turno? <paramref name="ignorarId"/> exclui o próprio numa edição.</summary>
    Task<bool> ExisteNomeAsync(string nome, Turno turno, int? ignorarId = null, CancellationToken cancellationToken = default);

    /// <summary>Em quantos dias do calendário o cardápio está atribuído.</summary>
    Task<int> ContarDiasAsync(int cardapioId, CancellationToken cancellationToken = default);
}
