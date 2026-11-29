using CumbucaSaas.Domain.Aggregates.AvisoAggregate;
using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.Aggregates.DiaSemFuncionamentoAggregate;
using CumbucaSaas.Domain.Aggregates.ReservaAggregate;
using CumbucaSaas.Domain.SeedWork;
using Microsoft.EntityFrameworkCore;

namespace CumbucaSaas.Infrastructure.Repositories;

internal sealed class ReservaRepository(CumbucaDbContext context) : IReservaRepository
{
    public IUnitOfWork UnitOfWork => context;

    public Reserva Adicionar(Reserva reserva) => context.Reservas.Add(reserva).Entity;

    public void Remover(Reserva reserva) => context.Reservas.Remove(reserva);

    public Task<Reserva?> ObterAsync(int estudanteId, int calendarioRefeicaoId, CancellationToken cancellationToken = default) =>
        context.Reservas.FirstOrDefaultAsync(
            r => r.EstudanteId == estudanteId && r.CalendarioRefeicaoId == calendarioRefeicaoId,
            cancellationToken);

    public async Task<IReadOnlyList<Reserva>> ListarDaRefeicaoAsync(
        int calendarioRefeicaoId,
        CancellationToken cancellationToken = default) =>
        await context.Reservas.Where(r => r.CalendarioRefeicaoId == calendarioRefeicaoId).ToListAsync(cancellationToken);
}

internal sealed class DiaSemFuncionamentoRepository(CumbucaDbContext context) : IDiaSemFuncionamentoRepository
{
    public IUnitOfWork UnitOfWork => context;

    public DiaSemFuncionamento Adicionar(DiaSemFuncionamento dia) => context.DiasSemFuncionamento.Add(dia).Entity;

    public void Remover(DiaSemFuncionamento dia) => context.DiasSemFuncionamento.Remove(dia);

    public Task<DiaSemFuncionamento?> ObterAsync(int id, CancellationToken cancellationToken = default) =>
        context.DiasSemFuncionamento.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DiaSemFuncionamento>> ListarDaDataAsync(
        DateOnly data,
        CancellationToken cancellationToken = default) =>
        await context.DiasSemFuncionamento.Where(d => d.Data == data).ToListAsync(cancellationToken);

    // Poucos registros por data: o filtro do turno (com o "dia inteiro") é feito em memória.
    public async Task<DiaSemFuncionamento?> FechadoAsync(
        DateOnly data,
        Turno turno,
        CancellationToken cancellationToken = default) =>
        (await ListarDaDataAsync(data, cancellationToken)).FirstOrDefault(d => d.Fecha(turno));
}

internal sealed class AvisoRepository(CumbucaDbContext context) : IAvisoRepository
{
    public IUnitOfWork UnitOfWork => context;

    public Aviso Adicionar(Aviso aviso) => context.Avisos.Add(aviso).Entity;

    public void Remover(Aviso aviso) => context.Avisos.Remove(aviso);

    public Task<Aviso?> ObterAsync(int id, CancellationToken cancellationToken = default) =>
        context.Avisos.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
}
