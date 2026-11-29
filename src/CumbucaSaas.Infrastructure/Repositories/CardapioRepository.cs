using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.Aggregates.CardapioAggregate;
using CumbucaSaas.Domain.SeedWork;
using Microsoft.EntityFrameworkCore;

namespace CumbucaSaas.Infrastructure.Repositories;

internal sealed class CardapioRepository(CumbucaDbContext context) : ICardapioRepository
{
    public IUnitOfWork UnitOfWork => context;

    public Cardapio Adicionar(Cardapio cardapio) => context.Cardapios.Add(cardapio).Entity;

    public void Remover(Cardapio cardapio) => context.Cardapios.Remove(cardapio);

    public Task<Cardapio?> ObterAsync(int id, CancellationToken cancellationToken = default) =>
        context.Cardapios.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    // Sem diferenciar maiúsculas: "Frango Assado" e "frango assado" são o mesmo cardápio.
    public Task<bool> ExisteNomeAsync(
        string nome,
        Turno turno,
        int? ignorarId = null,
        CancellationToken cancellationToken = default)
    {
        var normalizado = Cardapio.NormalizarNome(nome).ToLower();
        return context.Cardapios.AnyAsync(
            c => c.Turno == turno && c.Nome.ToLower() == normalizado && (ignorarId == null || c.Id != ignorarId),
            cancellationToken);
    }

    public Task<int> ContarDiasAsync(int cardapioId, CancellationToken cancellationToken = default) =>
        context.CalendarioRefeicoes.CountAsync(c => c.CardapioId == cardapioId, cancellationToken);
}
