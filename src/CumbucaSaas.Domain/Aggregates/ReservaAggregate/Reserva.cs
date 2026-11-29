using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.ReservaAggregate;

/// <summary>
/// Intenção de refeição: o estudante avisa que vai comer numa refeição do calendário (um
/// dia num turno). A contagem ajuda a cozinha a decidir quanto produzir. Uma por estudante
/// em cada refeição; criada e cancelada até a abertura do turno.
/// </summary>
public class Reserva : AggregateRoot, IPertenceAoTenant
{
    // Usado pelo EF Core.
    private Reserva()
    {
    }

    public Reserva(int estudanteId, int calendarioRefeicaoId, DateTime criadaEmUtc)
    {
        EstudanteId = estudanteId;
        CalendarioRefeicaoId = calendarioRefeicaoId;
        CriadaEm = criadaEmUtc;
    }

    /// <summary>Restaurante dono do registro (preenchido pelo DbContext ao gravar).</summary>
    public int TenantId { get; private set; }

    public int EstudanteId { get; private set; }

    public int CalendarioRefeicaoId { get; private set; }

    /// <summary>Quando a reserva foi feita (UTC).</summary>
    public DateTime CriadaEm { get; private set; }
}
