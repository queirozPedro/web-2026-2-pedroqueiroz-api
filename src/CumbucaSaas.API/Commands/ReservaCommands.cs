using CumbucaSaas.API.TempoReal;
using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.Aggregates.EstudanteAggregate;
using CumbucaSaas.Domain.Aggregates.ReservaAggregate;
using FluentResults;
using FluentValidation;
using MediatR;

namespace CumbucaSaas.API.Commands;

/// <summary>Regras comuns de reservar e cancelar.</summary>
internal static class RegrasReserva
{
    /// <summary>Reserva só até a abertura do turno (fuso do RU).</summary>
    public static bool Aberta(CalendarioRefeicao refeicao) =>
        refeicao.Data > HoraLocal.Hoje
        || (refeicao.Data == HoraLocal.Hoje && HoraLocal.HorarioAtual < refeicao.Abertura);

    public static string Rotulo(CalendarioRefeicao refeicao) =>
        $"{CriarCardapioCommandHandler.Rotulo(refeicao.Turno)} de {refeicao.Data:dd/MM/yyyy}";
}

/// <summary>
/// O estudante logado avisa que vai comer numa refeição do calendário (com cardápio e ainda
/// não aberta). Repetir não dá erro: a reserva já existe.
/// </summary>
public sealed record ReservarRefeicaoCommand(int EstudanteId, int CalendarioRefeicaoId) : IRequest<Result>;

public sealed class ReservarRefeicaoCommandValidator : AbstractValidator<ReservarRefeicaoCommand>
{
    public ReservarRefeicaoCommandValidator()
    {
        RuleFor(c => c.EstudanteId).GreaterThan(0);
        RuleFor(c => c.CalendarioRefeicaoId).GreaterThan(0);
    }
}

public sealed class ReservarRefeicaoCommandHandler(
    IReservaRepository reservas,
    ICalendarioRefeicaoRepository calendarios,
    IEstudanteRepository estudantes,
    INotificadorTempoReal notificador)
    : IRequestHandler<ReservarRefeicaoCommand, Result>
{
    public async Task<Result> Handle(ReservarRefeicaoCommand command, CancellationToken cancellationToken)
    {
        var estudante = await estudantes.ObterAsync(command.EstudanteId, cancellationToken);
        if (estudante is null)
        {
            return Result.Fail(new NaoEncontradoError($"Estudante {command.EstudanteId} não encontrado."));
        }

        if (!estudante.EstaAtivo)
        {
            return Result.Fail(new ConflitoError("Seu vínculo com o RU está inativo. Procure a equipe do restaurante."));
        }

        var refeicao = await calendarios.ObterAsync(command.CalendarioRefeicaoId, cancellationToken);
        if (refeicao is null)
        {
            return Result.Fail(new NaoEncontradoError($"Refeição {command.CalendarioRefeicaoId} não encontrada no calendário."));
        }

        if (refeicao.CardapioId is null)
        {
            return Result.Fail(new ConflitoError("Esta refeição ainda não tem cardápio."));
        }

        if (!RegrasReserva.Aberta(refeicao))
        {
            return Result.Fail(new ConflitoError(
                $"O {RegrasReserva.Rotulo(refeicao)} já começou: as reservas vão até a abertura do turno."));
        }

        if (await reservas.ObterAsync(estudante.Id, refeicao.Id, cancellationToken) is not null)
        {
            return Result.Ok();
        }

        reservas.Adicionar(new Reserva(estudante.Id, refeicao.Id, DateTime.UtcNow));
        await reservas.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok();
    }
}

/// <summary>O estudante logado desiste da reserva (até a abertura do turno).</summary>
public sealed record CancelarReservaCommand(int EstudanteId, int CalendarioRefeicaoId) : IRequest<Result>;

public sealed class CancelarReservaCommandValidator : AbstractValidator<CancelarReservaCommand>
{
    public CancelarReservaCommandValidator()
    {
        RuleFor(c => c.EstudanteId).GreaterThan(0);
        RuleFor(c => c.CalendarioRefeicaoId).GreaterThan(0);
    }
}

public sealed class CancelarReservaCommandHandler(
    IReservaRepository reservas,
    ICalendarioRefeicaoRepository calendarios,
    INotificadorTempoReal notificador)
    : IRequestHandler<CancelarReservaCommand, Result>
{
    public async Task<Result> Handle(CancelarReservaCommand command, CancellationToken cancellationToken)
    {
        var reserva = await reservas.ObterAsync(command.EstudanteId, command.CalendarioRefeicaoId, cancellationToken);
        var refeicao = await calendarios.ObterAsync(command.CalendarioRefeicaoId, cancellationToken);
        if (reserva is null || refeicao is null)
        {
            return Result.Fail(new NaoEncontradoError("Você não tem reserva nesta refeição."));
        }

        if (!RegrasReserva.Aberta(refeicao))
        {
            return Result.Fail(new ConflitoError(
                $"O {RegrasReserva.Rotulo(refeicao)} já começou: não dá mais para cancelar a reserva."));
        }

        reservas.Remover(reserva);
        await reservas.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok();
    }
}
