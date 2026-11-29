using CumbucaSaas.API.TempoReal;
using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.Aggregates.DiaSemFuncionamentoAggregate;
using CumbucaSaas.Domain.SeedWork;
using FluentResults;
using FluentValidation;
using MediatR;

namespace CumbucaSaas.API.Commands;

/// <summary>
/// Funcionário marca que o restaurante não abre num dia (Turno nulo ou vazio) ou num turno
/// do dia. Barrado se o dia/turno já tem refeição no calendário ou já está fechado.
/// Devolve o Id criado.
/// </summary>
public sealed record FecharDiaCommand(DateOnly Data, string? Turno, string Motivo) : IRequest<Result<int>>;

public sealed class FecharDiaCommandValidator : AbstractValidator<FecharDiaCommand>
{
    public FecharDiaCommandValidator()
    {
        RuleFor(c => c.Turno)
            .Must(turno => string.IsNullOrEmpty(turno) || Enumeration.TryFromName<Turno>(turno, out _))
            .WithMessage(c => $"Turno '{c.Turno}' inválido. Use: {string.Join(", ", Enumeration.GetAll<Turno>())} (ou vazio para o dia inteiro).");
        RuleFor(c => c.Motivo).NotEmpty().WithMessage("Informe o motivo.")
            .MaximumLength(DiaSemFuncionamento.MotivoTamanhoMaximo);
    }
}

public sealed class FecharDiaCommandHandler(
    IDiaSemFuncionamentoRepository dias,
    ICalendarioRefeicaoRepository calendarios,
    INotificadorTempoReal notificador)
    : IRequestHandler<FecharDiaCommand, Result<int>>
{
    public async Task<Result<int>> Handle(FecharDiaCommand command, CancellationToken cancellationToken)
    {
        Turno? turno = string.IsNullOrEmpty(command.Turno) ? null : Enumeration.FromName<Turno>(command.Turno);
        List<Turno> turnos = turno is null ? [.. Enumeration.GetAll<Turno>()] : [turno];
        var data = $"{command.Data:dd/MM/yyyy}";

        // Repetido: o dia inteiro já fecha tudo; fechar o dia inteiro com um turno já fechado também.
        var existentes = await dias.ListarDaDataAsync(command.Data, cancellationToken);
        if (existentes.Any(d => turnos.Any(d.Fecha)))
        {
            return Result.Fail<int>(new ConflitoError(
                turno is null
                    ? $"O restaurante já tem fechamento registrado em {data}. Exclua-o antes de fechar o dia inteiro."
                    : $"O {CriarCardapioCommandHandler.Rotulo(turno)} de {data} já está fechado."));
        }

        foreach (var t in turnos)
        {
            if (await calendarios.ObterPorDataAsync(command.Data, t, cancellationToken) is not null)
            {
                return Result.Fail<int>(new ConflitoError(
                    $"O {CriarCardapioCommandHandler.Rotulo(t)} de {data} tem cardápio no calendário. " +
                    "Tire o cardápio desse dia antes de fechar."));
            }
        }

        var dia = dias.Adicionar(new DiaSemFuncionamento(command.Data, turno, command.Motivo));
        await dias.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok(dia.Id);
    }
}

/// <summary>Funcionário reabre o dia (exclui o registro de fechamento).</summary>
public sealed record ReabrirDiaCommand(int Id) : IRequest<Result>;

public sealed class ReabrirDiaCommandValidator : AbstractValidator<ReabrirDiaCommand>
{
    public ReabrirDiaCommandValidator()
    {
        RuleFor(c => c.Id).GreaterThan(0);
    }
}

public sealed class ReabrirDiaCommandHandler(IDiaSemFuncionamentoRepository dias, INotificadorTempoReal notificador)
    : IRequestHandler<ReabrirDiaCommand, Result>
{
    public async Task<Result> Handle(ReabrirDiaCommand command, CancellationToken cancellationToken)
    {
        var dia = await dias.ObterAsync(command.Id, cancellationToken);
        if (dia is null)
        {
            return Result.Fail(new NaoEncontradoError($"Fechamento {command.Id} não encontrado."));
        }

        dias.Remover(dia);
        await dias.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok();
    }
}
