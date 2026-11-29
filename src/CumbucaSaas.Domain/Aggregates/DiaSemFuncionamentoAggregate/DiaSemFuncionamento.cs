using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.DiaSemFuncionamentoAggregate;

/// <summary>
/// Dia (ou só um turno do dia) em que o restaurante não abre: feriado, recesso, greve...
/// Nesse dia e turno o calendário não aceita cardápio, e o estudante vê o motivo.
/// </summary>
public class DiaSemFuncionamento : AggregateRoot, IPertenceAoTenant
{
    public const int MotivoTamanhoMaximo = 200;

    // Usado pelo EF Core.
    private DiaSemFuncionamento()
    {
        Motivo = null!;
    }

    public DiaSemFuncionamento(DateOnly data, Turno? turno, string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new DomainException("Informe o motivo de o restaurante não abrir.");
        }

        Data = data;
        Turno = turno;
        Motivo = motivo.Trim();
    }

    /// <summary>Restaurante dono do registro (preenchido pelo DbContext ao gravar).</summary>
    public int TenantId { get; private set; }

    public DateOnly Data { get; private set; }

    /// <summary>Turno fechado; nulo = o dia inteiro (almoço e janta).</summary>
    public Turno? Turno { get; private set; }

    /// <summary>Ex.: "Feriado de Tiradentes", "Recesso acadêmico".</summary>
    public string Motivo { get; private set; }

    /// <summary>Fecha o turno informado (o dia inteiro fecha os dois).</summary>
    public bool Fecha(Turno turno) => Turno is null || Turno.Id == turno.Id;
}
