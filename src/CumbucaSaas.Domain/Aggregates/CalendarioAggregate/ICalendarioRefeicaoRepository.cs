using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.CalendarioAggregate;

public interface ICalendarioRefeicaoRepository : IRepository<CalendarioRefeicao>
{
    CalendarioRefeicao Adicionar(CalendarioRefeicao calendario);

    void Remover(CalendarioRefeicao calendario);

    /// <summary>Com produção e caixa carregados.</summary>
    Task<CalendarioRefeicao?> ObterAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>O turno de um dia do calendário (nulo se ainda não tem cardápio atribuído).</summary>
    Task<CalendarioRefeicao?> ObterPorDataAsync(DateOnly data, Turno turno, CancellationToken cancellationToken = default);

    /// <summary>
    /// Turnos depois de <paramref name="depoisDe"/> ainda sem produção, caixa nem consumo
    /// (para seguirem o horário novo do restaurante).
    /// </summary>
    Task<IReadOnlyList<CalendarioRefeicao>> ListarFuturosSemMovimentoAsync(
        Turno turno,
        DateOnly depoisDe,
        CancellationToken cancellationToken = default);

    /// <summary>Já existe um turno nessa data? <paramref name="ignorarId"/> exclui o próprio registro numa edição.</summary>
    Task<bool> ExisteAsync(DateOnly data, Turno turno, int? ignorarId = null, CancellationToken cancellationToken = default);
}
