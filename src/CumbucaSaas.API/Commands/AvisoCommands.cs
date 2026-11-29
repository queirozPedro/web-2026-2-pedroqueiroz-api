using CumbucaSaas.API.TempoReal;
using CumbucaSaas.Domain.Aggregates.AvisoAggregate;
using CumbucaSaas.Infrastructure;
using FluentResults;
using FluentValidation;
using MediatR;

namespace CumbucaSaas.API.Commands;

/// <summary>Regras dos campos do aviso, iguais na criação e na edição (e no front).</summary>
internal static class RegrasAviso
{
    public static void CamposDoAviso<T>(
        this AbstractValidator<T> validator,
        System.Linq.Expressions.Expression<Func<T, string>> titulo,
        System.Linq.Expressions.Expression<Func<T, string>> mensagem,
        System.Linq.Expressions.Expression<Func<T, DateOnly?>> expiraEm)
    {
        validator.RuleFor(titulo).NotEmpty().WithMessage("Informe o título do aviso.")
            .MaximumLength(Aviso.TituloTamanhoMaximo);
        validator.RuleFor(mensagem).NotEmpty().WithMessage("Escreva a mensagem do aviso.")
            .MaximumLength(Aviso.MensagemTamanhoMaximo);
        validator.RuleFor(expiraEm)
            .Must(data => data is null || data >= HoraLocal.Hoje)
            .WithMessage("A data de expiração não pode ser no passado.");
    }
}

/// <summary>Funcionário publica um aviso para os estudantes. Devolve o Id criado.</summary>
public sealed record CriarAvisoCommand(string Titulo, string Mensagem, DateOnly? ExpiraEm) : IRequest<Result<int>>;

public sealed class CriarAvisoCommandValidator : AbstractValidator<CriarAvisoCommand>
{
    public CriarAvisoCommandValidator()
    {
        this.CamposDoAviso(c => c.Titulo, c => c.Mensagem, c => c.ExpiraEm);
    }
}

public sealed class CriarAvisoCommandHandler(
    IAvisoRepository avisos,
    IUsuarioAtual usuarioAtual,
    INotificadorTempoReal notificador)
    : IRequestHandler<CriarAvisoCommand, Result<int>>
{
    public async Task<Result<int>> Handle(CriarAvisoCommand command, CancellationToken cancellationToken)
    {
        if (usuarioAtual.UsuarioId is not { } autorId)
        {
            return Result.Fail<int>(new ConflitoError("Usuário logado não identificado."));
        }

        var aviso = avisos.Adicionar(
            new Aviso(autorId, command.Titulo, command.Mensagem, command.ExpiraEm, DateTime.UtcNow));
        await avisos.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("avisos-atualizados", cancellationToken);

        return Result.Ok(aviso.Id);
    }
}

/// <summary>Funcionário corrige título, mensagem ou expiração de um aviso.</summary>
public sealed record AtualizarAvisoCommand(int AvisoId, string Titulo, string Mensagem, DateOnly? ExpiraEm)
    : IRequest<Result>;

public sealed class AtualizarAvisoCommandValidator : AbstractValidator<AtualizarAvisoCommand>
{
    public AtualizarAvisoCommandValidator()
    {
        RuleFor(c => c.AvisoId).GreaterThan(0);
        this.CamposDoAviso(c => c.Titulo, c => c.Mensagem, c => c.ExpiraEm);
    }
}

public sealed class AtualizarAvisoCommandHandler(IAvisoRepository avisos, INotificadorTempoReal notificador)
    : IRequestHandler<AtualizarAvisoCommand, Result>
{
    public async Task<Result> Handle(AtualizarAvisoCommand command, CancellationToken cancellationToken)
    {
        var aviso = await avisos.ObterAsync(command.AvisoId, cancellationToken);
        if (aviso is null)
        {
            return Result.Fail(new NaoEncontradoError($"Aviso {command.AvisoId} não encontrado."));
        }

        aviso.Atualizar(command.Titulo, command.Mensagem, command.ExpiraEm);
        await avisos.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("avisos-atualizados", cancellationToken);

        return Result.Ok();
    }
}

/// <summary>Funcionário exclui um aviso (some do app na hora).</summary>
public sealed record RemoverAvisoCommand(int AvisoId) : IRequest<Result>;

public sealed class RemoverAvisoCommandValidator : AbstractValidator<RemoverAvisoCommand>
{
    public RemoverAvisoCommandValidator()
    {
        RuleFor(c => c.AvisoId).GreaterThan(0);
    }
}

public sealed class RemoverAvisoCommandHandler(IAvisoRepository avisos, INotificadorTempoReal notificador)
    : IRequestHandler<RemoverAvisoCommand, Result>
{
    public async Task<Result> Handle(RemoverAvisoCommand command, CancellationToken cancellationToken)
    {
        var aviso = await avisos.ObterAsync(command.AvisoId, cancellationToken);
        if (aviso is null)
        {
            return Result.Fail(new NaoEncontradoError($"Aviso {command.AvisoId} não encontrado."));
        }

        avisos.Remover(aviso);
        await avisos.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("avisos-atualizados", cancellationToken);

        return Result.Ok();
    }
}
