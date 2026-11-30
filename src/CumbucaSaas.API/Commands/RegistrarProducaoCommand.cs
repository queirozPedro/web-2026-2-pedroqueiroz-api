using CumbucaSaas.API.TempoReal;
using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using FluentResults;
using FluentValidation;
using MediatR;

namespace CumbucaSaas.API.Commands;

/// <summary>
/// Funcionário registra a produção do turno (cria ou corrige): refeições produzidas e, se
/// quiser, quilos produzidos, quilos de sobra e quantas pessoas comeram.
/// </summary>
public sealed record RegistrarProducaoCommand(
    int CalendarioRefeicaoId,
    int QuantidadeProduzida,
    string? Observacoes,
    decimal? QuilosProduzidos = null,
    decimal? QuilosSobra = null,
    int? PessoasAtendidas = null) : IRequest<Result<Unit>>;

public sealed class RegistrarProducaoCommandValidator : AbstractValidator<RegistrarProducaoCommand>
{
    public RegistrarProducaoCommandValidator()
    {
        RuleFor(c => c.CalendarioRefeicaoId).GreaterThan(0);
        RuleFor(c => c.QuantidadeProduzida).GreaterThanOrEqualTo(0);
        RuleFor(c => c.Observacoes).MaximumLength(Producao.ObservacoesTamanhoMaximo);
        RuleFor(c => c.QuilosProduzidos)
            .InclusiveBetween(0, Producao.QuilosMaximo)
            .PrecisionScale(8, 2, true)
            .WithMessage($"Informe os quilos produzidos entre 0 e {Producao.QuilosMaximo:N0}, com até 2 casas.");
        RuleFor(c => c.QuilosSobra)
            .InclusiveBetween(0, Producao.QuilosMaximo)
            .PrecisionScale(8, 2, true)
            .WithMessage($"Informe os quilos de sobra entre 0 e {Producao.QuilosMaximo:N0}, com até 2 casas.");
        RuleFor(c => c.QuilosSobra)
            .LessThanOrEqualTo(c => c.QuilosProduzidos)
            .When(c => c.QuilosProduzidos is not null && c.QuilosSobra is not null)
            .WithMessage("A sobra não pode passar do que foi produzido.");
        RuleFor(c => c.PessoasAtendidas).GreaterThanOrEqualTo(0);
    }
}

public sealed class RegistrarProducaoCommandHandler(
    ICalendarioRefeicaoRepository calendarios,
    INotificadorTempoReal notificador)
    : IRequestHandler<RegistrarProducaoCommand, Result<Unit>>
{
    public async Task<Result<Unit>> Handle(RegistrarProducaoCommand command, CancellationToken cancellationToken)
    {
        var calendario = await calendarios.ObterAsync(command.CalendarioRefeicaoId, cancellationToken);
        if (calendario is null)
        {
            return Result.Fail<Unit>(new NaoEncontradoError(
                $"Turno {command.CalendarioRefeicaoId} não encontrado no calendário."));
        }

        calendario.RegistrarProducao(
            command.QuantidadeProduzida,
            command.QuilosProduzidos,
            command.QuilosSobra,
            command.PessoasAtendidas,
            command.Observacoes);
        await calendarios.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok(Unit.Value);
    }
}
