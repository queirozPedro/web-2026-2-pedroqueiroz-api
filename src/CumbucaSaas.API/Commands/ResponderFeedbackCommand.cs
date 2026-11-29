using CumbucaSaas.API.TempoReal;
using CumbucaSaas.Domain.Aggregates.FeedbackAggregate;
using CumbucaSaas.Infrastructure;
using FluentResults;
using FluentValidation;
using MediatR;

namespace CumbucaSaas.API.Commands;

/// <summary>
/// Funcionário responde a um feedback; o estudante vê a resposta em "Meus feedbacks".
/// Feedback "novo" passa a "em_analise". Devolve o Id da resposta.
/// </summary>
public sealed record ResponderFeedbackCommand(int FeedbackId, string Texto) : IRequest<Result<int>>;

public sealed class ResponderFeedbackCommandValidator : AbstractValidator<ResponderFeedbackCommand>
{
    public ResponderFeedbackCommandValidator()
    {
        RuleFor(c => c.FeedbackId).GreaterThan(0);
        RuleFor(c => c.Texto).NotEmpty().WithMessage("Escreva a resposta.")
            .MaximumLength(RespostaFeedback.TextoTamanhoMaximo);
    }
}

public sealed class ResponderFeedbackCommandHandler(
    IFeedbackRepository feedbacks,
    IUsuarioAtual usuarioAtual,
    INotificadorTempoReal notificador)
    : IRequestHandler<ResponderFeedbackCommand, Result<int>>
{
    public async Task<Result<int>> Handle(ResponderFeedbackCommand command, CancellationToken cancellationToken)
    {
        if (usuarioAtual.UsuarioId is not { } usuarioId)
        {
            return Result.Fail<int>(new ConflitoError("Usuário logado não identificado."));
        }

        var feedback = await feedbacks.ObterAsync(command.FeedbackId, cancellationToken);
        if (feedback is null)
        {
            return Result.Fail<int>(new NaoEncontradoError($"Feedback {command.FeedbackId} não encontrado."));
        }

        var resposta = feedback.Responder(usuarioId, command.Texto, DateTime.UtcNow);
        await feedbacks.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok(resposta.Id);
    }
}
