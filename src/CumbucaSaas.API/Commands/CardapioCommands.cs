using CumbucaSaas.API.Behaviors;
using CumbucaSaas.API.TempoReal;
using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.Aggregates.CardapioAggregate;
using CumbucaSaas.Domain.Aggregates.PratoAggregate;
using CumbucaSaas.Domain.SeedWork;
using FluentResults;
using FluentValidation;
using MediatR;

namespace CumbucaSaas.API.Commands;

/// <summary>Regras dos campos do cardápio, iguais na criação e na edição (e no front).</summary>
internal static class RegrasCardapio
{
    public static void CamposDoCardapio<T>(
        this AbstractValidator<T> validator,
        System.Linq.Expressions.Expression<Func<T, string>> nome,
        System.Linq.Expressions.Expression<Func<T, IReadOnlyList<int>>> pratoIds,
        System.Linq.Expressions.Expression<Func<T, string>> categoria)
    {
        validator.RuleFor(nome).NotEmpty().WithMessage("Informe o nome do cardápio.")
            .MaximumLength(Cardapio.NomeTamanhoMaximo);
        validator.RuleFor(pratoIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Escolha os pratos do cardápio.")
            .Must(ids => ids.Count <= Cardapio.PratosMaximo)
            .WithMessage($"Um cardápio tem no máximo {Cardapio.PratosMaximo} pratos.")
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithMessage("O mesmo prato aparece mais de uma vez no cardápio.");
        validator.RuleFor(categoria).NotEmpty().WithMessage("Informe a categoria nutricional.")
            .MaximumLength(Cardapio.CategoriaNutricionalTamanhoMaximo);
    }

    /// <summary>Erro de validação se algum prato não for do restaurante; nulo se todos existem.</summary>
    public static async Task<ValidacaoError?> PratosInexistentesAsync(
        IPratoRepository pratos,
        IReadOnlyList<int> pratoIds,
        CancellationToken cancellationToken)
    {
        var inexistentes = await pratos.InexistentesAsync(pratoIds, cancellationToken);
        return inexistentes.Count == 0
            ? null
            : new ValidacaoError("PratoIds", $"Prato(s) não encontrado(s): {string.Join(", ", inexistentes)}.");
    }
}

/// <summary>Funcionário cria um cardápio de almoço ou de janta. Devolve o Id criado.</summary>
public sealed record CriarCardapioCommand(
    string Nome,
    string Turno,
    IReadOnlyList<int> PratoIds,
    string CategoriaNutricional) : IRequest<Result<int>>;

public sealed class CriarCardapioCommandValidator : AbstractValidator<CriarCardapioCommand>
{
    public CriarCardapioCommandValidator()
    {
        this.CamposDoCardapio(c => c.Nome, c => c.PratoIds, c => c.CategoriaNutricional);

        RuleFor(c => c.Turno)
            .Must(turno => Enumeration.TryFromName<Turno>(turno, out _))
            .WithMessage(c => $"Turno '{c.Turno}' inválido. Use: {string.Join(", ", Enumeration.GetAll<Turno>())}.");
    }
}

public sealed class CriarCardapioCommandHandler(
    ICardapioRepository cardapios,
    IPratoRepository pratos,
    INotificadorTempoReal notificador)
    : IRequestHandler<CriarCardapioCommand, Result<int>>
{
    public async Task<Result<int>> Handle(CriarCardapioCommand command, CancellationToken cancellationToken)
    {
        var turno = Enumeration.FromName<Turno>(command.Turno);
        if (await cardapios.ExisteNomeAsync(command.Nome, turno, cancellationToken: cancellationToken))
        {
            return Result.Fail<int>(new ConflitoError($"Já existe um cardápio de {Rotulo(turno)} chamado \"{command.Nome.Trim()}\"."));
        }

        if (await RegrasCardapio.PratosInexistentesAsync(pratos, command.PratoIds, cancellationToken) is { } erro)
        {
            return Result.Fail<int>(erro);
        }

        var cardapio = cardapios.Adicionar(
            new Cardapio(command.Nome, turno, command.PratoIds, command.CategoriaNutricional));
        await cardapios.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok(cardapio.Id);
    }

    internal static string Rotulo(Turno turno) => turno.Id == Turno.Almoco.Id ? "almoço" : "janta";
}

/// <summary>Funcionário altera nome, pratos e categoria (o turno não muda). Vale para todos os dias do cardápio.</summary>
public sealed record AtualizarCardapioCommand(
    int CardapioId,
    string Nome,
    IReadOnlyList<int> PratoIds,
    string CategoriaNutricional) : IRequest<Result>;

public sealed class AtualizarCardapioCommandValidator : AbstractValidator<AtualizarCardapioCommand>
{
    public AtualizarCardapioCommandValidator()
    {
        RuleFor(c => c.CardapioId).GreaterThan(0);
        this.CamposDoCardapio(c => c.Nome, c => c.PratoIds, c => c.CategoriaNutricional);
    }
}

public sealed class AtualizarCardapioCommandHandler(
    ICardapioRepository cardapios,
    IPratoRepository pratos,
    INotificadorTempoReal notificador)
    : IRequestHandler<AtualizarCardapioCommand, Result>
{
    public async Task<Result> Handle(AtualizarCardapioCommand command, CancellationToken cancellationToken)
    {
        var cardapio = await cardapios.ObterAsync(command.CardapioId, cancellationToken);
        if (cardapio is null)
        {
            return Result.Fail(new NaoEncontradoError($"Cardápio {command.CardapioId} não encontrado."));
        }

        if (await cardapios.ExisteNomeAsync(command.Nome, cardapio.Turno, cardapio.Id, cancellationToken))
        {
            return Result.Fail(new ConflitoError(
                $"Já existe um cardápio de {CriarCardapioCommandHandler.Rotulo(cardapio.Turno)} chamado \"{command.Nome.Trim()}\"."));
        }

        if (await RegrasCardapio.PratosInexistentesAsync(pratos, command.PratoIds, cancellationToken) is { } erro)
        {
            return Result.Fail(erro);
        }

        cardapio.Atualizar(command.Nome, command.PratoIds, command.CategoriaNutricional);
        await cardapios.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok();
    }
}

/// <summary>Funcionário exclui um cardápio que não está em nenhum dia do calendário.</summary>
public sealed record RemoverCardapioCommand(int CardapioId) : IRequest<Result>;

public sealed class RemoverCardapioCommandValidator : AbstractValidator<RemoverCardapioCommand>
{
    public RemoverCardapioCommandValidator()
    {
        RuleFor(c => c.CardapioId).GreaterThan(0);
    }
}

public sealed class RemoverCardapioCommandHandler(ICardapioRepository cardapios, INotificadorTempoReal notificador)
    : IRequestHandler<RemoverCardapioCommand, Result>
{
    public async Task<Result> Handle(RemoverCardapioCommand command, CancellationToken cancellationToken)
    {
        var cardapio = await cardapios.ObterAsync(command.CardapioId, cancellationToken);
        if (cardapio is null)
        {
            return Result.Fail(new NaoEncontradoError($"Cardápio {command.CardapioId} não encontrado."));
        }

        var dias = await cardapios.ContarDiasAsync(cardapio.Id, cancellationToken);
        if (dias > 0)
        {
            return Result.Fail(new ConflitoError(
                $"O cardápio \"{cardapio.Nome}\" está em {dias} {(dias == 1 ? "dia" : "dias")} do calendário. " +
                "Tire-o desses dias antes de excluir."));
        }

        cardapios.Remover(cardapio);
        await cardapios.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok();
    }
}
