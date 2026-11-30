using CumbucaSaas.API.Behaviors;
using CumbucaSaas.API.TempoReal;
using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.Aggregates.EstudanteAggregate;
using CumbucaSaas.Domain.Aggregates.FeedbackAggregate;
using CumbucaSaas.Domain.SeedWork;
using FluentResults;
using FluentValidation;
using MediatR;

namespace CumbucaSaas.API.Commands;

/// <summary>
/// Estudante envia um feedback, de dois jeitos:
/// <list type="bullet">
/// <item>Sobre uma <b>refeição servida</b> (<see cref="CalendarioRefeicaoId"/> preenchido, com
/// cardápio): assunto, comentário e nota de 1 a 5 para cada categoria de avaliação. Um por
/// estudante em cada refeição.</item>
/// <item><b>Geral</b> sobre o RU (<see cref="CalendarioRefeicaoId"/> nulo): só assunto e
/// comentário, sem notas. Pode mandar quantos quiser.</item>
/// </list>
/// A data do feedback é a de hoje (Brasília). Devolve o Id criado. O EstudanteId vem do token
/// do estudante logado (FeedbacksController), nunca do corpo.
/// </summary>
public sealed record EnviarFeedbackCommand(
    int EstudanteId,
    int? CalendarioRefeicaoId,
    int CategoriaFeedbackId,
    string Comentario,
    IReadOnlyDictionary<string, int>? Notas) : IRequest<Result<int>>;

public sealed class EnviarFeedbackCommandValidator : AbstractValidator<EnviarFeedbackCommand>
{
    public EnviarFeedbackCommandValidator()
    {
        RuleFor(c => c.EstudanteId).GreaterThan(0);
        RuleFor(c => c.CalendarioRefeicaoId)
            .GreaterThan(0)
            .When(c => c.CalendarioRefeicaoId is not null)
            .WithMessage("Escolha a refeição que você vai avaliar.");
        RuleFor(c => c.CategoriaFeedbackId).GreaterThan(0).WithMessage("Escolha o assunto.");
        RuleFor(c => c.Comentario).NotEmpty().MaximumLength(Feedback.ComentarioTamanhoMaximo);

        // Refeição: uma nota para cada critério do assunto (CategoriaAvaliacao.DoAssunto), nem
        // mais nem menos. Stop: sem notas, nem tenta conferir os nomes (evita NullReference).
        When(c => c.CalendarioRefeicaoId is not null, () =>
        {
            RuleFor(c => c.Notas)
                .Cascade(CascadeMode.Stop)
                .NotNull()
                .WithMessage(c => $"Informe uma nota para cada item: {Criterios(c)}.")
                .Must((c, notas) => NotasDoAssunto(c.CategoriaFeedbackId, notas!))
                .WithMessage(c => $"Informe uma nota para cada item deste assunto: {Criterios(c)}.");

            RuleForEach(c => c.Notas)
                .Must(par => par.Value is >= Avaliacao.NotaMinima and <= Avaliacao.NotaMaxima)
                .WithMessage(
                    (_, par) => $"A nota de '{par.Key}' deve ficar entre {Avaliacao.NotaMinima} e {Avaliacao.NotaMaxima}.");
        });

        // Geral: as notas são da refeição, então não vão aqui.
        RuleFor(c => c.Notas)
            .Must(notas => notas is null || notas.Count == 0)
            .When(c => c.CalendarioRefeicaoId is null)
            .WithMessage("O feedback geral não leva notas; elas são só para a avaliação de uma refeição.");
    }

    private static string Criterios(EnviarFeedbackCommand c) =>
        string.Join(", ", CategoriaAvaliacao.DoAssunto(c.CategoriaFeedbackId).Select(x => x.Name));

    /// <summary>As chaves são exatamente os critérios do assunto (sem diferenciar maiúsculas).</summary>
    private static bool NotasDoAssunto(int categoriaFeedbackId, IReadOnlyDictionary<string, int> notas)
    {
        var criterios = CategoriaAvaliacao.DoAssunto(categoriaFeedbackId).Select(x => x.Name).ToList();
        return notas.Count == criterios.Count
               && criterios.All(nome => notas.Keys.Any(k => string.Equals(k, nome, StringComparison.OrdinalIgnoreCase)));
    }
}

public sealed class EnviarFeedbackCommandHandler(
    IFeedbackRepository feedbacks,
    IEstudanteRepository estudantes,
    ICalendarioRefeicaoRepository calendarios,
    INotificadorTempoReal notificador)
    : IRequestHandler<EnviarFeedbackCommand, Result<int>>
{
    public async Task<Result<int>> Handle(EnviarFeedbackCommand command, CancellationToken cancellationToken)
    {
        var estudante = await estudantes.ObterAsync(command.EstudanteId, cancellationToken);
        if (estudante is null)
        {
            return Result.Fail<int>(new NaoEncontradoError($"Estudante {command.EstudanteId} não encontrado."));
        }

        if (!estudante.EstaAtivo)
        {
            return Result.Fail<int>(new ConflitoError("Estudante com vínculo inativo não pode enviar feedback."));
        }

        if (!await feedbacks.ExisteCategoriaAsync(command.CategoriaFeedbackId, cancellationToken))
        {
            return Result.Fail<int>(new ValidacaoError(
                nameof(command.CategoriaFeedbackId),
                $"Categoria de feedback {command.CategoriaFeedbackId} não existe. Veja GET /api/categorias-feedback."));
        }

        var hoje = HoraLocal.Hoje;
        Feedback feedback;

        if (command.CalendarioRefeicaoId is not { } refeicaoId)
        {
            feedback = Feedback.EnviarGeral(estudante.Id, hoje, command.CategoriaFeedbackId, command.Comentario);
        }
        else
        {
            var refeicao = await calendarios.ObterAsync(refeicaoId, cancellationToken);
            if (refeicao is null)
            {
                return Result.Fail<int>(new NaoEncontradoError($"Refeição {refeicaoId} não encontrada no calendário."));
            }

            if (refeicao.CardapioId is null)
            {
                return Result.Fail<int>(new ConflitoError("Esta refeição não tem cardápio para avaliar."));
            }

            // Só o que já foi servido: dias anteriores, ou hoje depois da abertura do turno.
            if (refeicao.Data > hoje || (refeicao.Data == hoje && HoraLocal.HorarioAtual < refeicao.Abertura))
            {
                return Result.Fail<int>(new ConflitoError(
                    "Esta refeição ainda não foi servida. Avalie depois que o turno abrir."));
            }

            if (await feedbacks.ExisteNaRefeicaoAsync(refeicao.Id, estudante.Id, cancellationToken))
            {
                return Result.Fail<int>(new ConflitoError("Você já avaliou esta refeição."));
            }

            // O validator já garantiu os critérios do assunto (sem diferenciar maiúsculas), um de cada.
            var notas = command.Notas!.ToDictionary(
                par => Enumeration.FromName<CategoriaAvaliacao>(par.Key),
                par => par.Value);

            feedback = Feedback.Enviar(
                estudante.Id, refeicao.Id, hoje, command.CategoriaFeedbackId, command.Comentario, notas);
        }

        feedbacks.Adicionar(feedback);
        await feedbacks.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok(feedback.Id);
    }
}
