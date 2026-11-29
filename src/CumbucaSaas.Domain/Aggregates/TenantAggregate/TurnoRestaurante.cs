using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.TenantAggregate;

/// <summary>
/// Horário e preços de um turno (almoço ou janta) do restaurante, iguais em todos os dias.
/// O horário vira o do dia quando um cardápio é atribuído no calendário; os preços são os
/// cobrados no consumo. Preços nulos = ainda não configurados (o consumo fica bloqueado).
/// </summary>
public sealed class TurnoRestaurante
{
    // Usado pelo EF Core.
    private TurnoRestaurante()
    {
    }

    public TurnoRestaurante(TimeOnly abertura, TimeOnly fechamento, decimal? precoAluno, decimal? precoVisitante)
    {
        if (fechamento <= abertura)
        {
            throw new DomainException("O fechamento do turno deve ser depois da abertura.");
        }

        if (precoAluno is <= 0 || precoVisitante is <= 0)
        {
            throw new DomainException("Os preços devem ser maiores que zero.");
        }

        if (precoAluno is not null && precoVisitante is not null && precoAluno > precoVisitante)
        {
            throw new DomainException("O preço do aluno não pode ser maior que o do visitante.");
        }

        Abertura = abertura;
        Fechamento = fechamento;
        PrecoAluno = precoAluno;
        PrecoVisitante = precoVisitante;
    }

    public TimeOnly Abertura { get; private set; }

    public TimeOnly Fechamento { get; private set; }

    /// <summary>Preço pago pelo aluno com subsídio padrão (R$). O isento não paga.</summary>
    public decimal? PrecoAluno { get; private set; }

    /// <summary>Preço pago pelo visitante, o público externo (R$).</summary>
    public decimal? PrecoVisitante { get; private set; }

    public bool MesmoHorario(TurnoRestaurante outro) =>
        Abertura == outro.Abertura && Fechamento == outro.Fechamento;
}
