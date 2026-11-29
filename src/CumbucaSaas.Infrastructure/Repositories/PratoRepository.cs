using CumbucaSaas.Domain.Aggregates.PratoAggregate;
using CumbucaSaas.Domain.SeedWork;
using Microsoft.EntityFrameworkCore;

namespace CumbucaSaas.Infrastructure.Repositories;

internal sealed class PratoRepository(CumbucaDbContext context) : IPratoRepository
{
    public IUnitOfWork UnitOfWork => context;

    public Prato Adicionar(Prato prato) => context.Pratos.Add(prato).Entity;

    public void Remover(Prato prato) => context.Pratos.Remove(prato);

    // Os alergênicos são owned: o EF já os carrega junto.
    public Task<Prato?> ObterAsync(int id, CancellationToken cancellationToken = default) =>
        context.Pratos.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    // Sem diferenciar maiúsculas: "Arroz Branco" e "arroz branco" são o mesmo prato.
    public Task<bool> ExisteNomeAsync(string nome, int? ignorarId = null, CancellationToken cancellationToken = default)
    {
        var normalizado = Prato.NormalizarNome(nome).ToLower();
        return context.Pratos.AnyAsync(
            p => p.Nome.ToLower() == normalizado && (ignorarId == null || p.Id != ignorarId),
            cancellationToken);
    }

    public async Task<IReadOnlyList<int>> InexistentesAsync(
        IReadOnlyCollection<int> ids,
        CancellationToken cancellationToken = default)
    {
        var existentes = await context.Pratos
            .Where(p => ids.Contains(p.Id))
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
        return ids.Except(existentes).ToList();
    }

    public async Task<IReadOnlyList<int>> AlergenosInexistentesAsync(
        IReadOnlyCollection<int> ids,
        CancellationToken cancellationToken = default)
    {
        var existentes = await context.Alergenos
            .Where(a => ids.Contains(a.Id))
            .Select(a => a.Id)
            .ToListAsync(cancellationToken);
        return ids.Except(existentes).ToList();
    }

    public Task<int> ContarCardapiosAsync(int pratoId, CancellationToken cancellationToken = default) =>
        context.Cardapios.CountAsync(c => c.Pratos.Any(p => p.PratoId == pratoId), cancellationToken);
}
