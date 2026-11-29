using CumbucaSaas.API.Behaviors;
using CumbucaSaas.API.TempoReal;
using CumbucaSaas.Domain.Aggregates.PratoAggregate;
using CumbucaSaas.Domain.SeedWork;
using FluentResults;
using FluentValidation;
using MediatR;

namespace CumbucaSaas.API.Commands;

/// <summary>Regras dos campos do prato, iguais na criação e na edição (e no front).</summary>
internal static class RegrasPrato
{
    public static void CamposDoPrato<T>(
        this AbstractValidator<T> validator,
        System.Linq.Expressions.Expression<Func<T, string>> nome,
        System.Linq.Expressions.Expression<Func<T, string>> tipo,
        System.Linq.Expressions.Expression<Func<T, string?>> descricao,
        System.Linq.Expressions.Expression<Func<T, IReadOnlyList<int>>> alergenoIds)
    {
        validator.RuleFor(nome).NotEmpty().WithMessage("Informe o nome do prato.")
            .MaximumLength(Prato.NomeTamanhoMaximo);
        validator.RuleFor(tipo)
            .Must(valor => Enumeration.TryFromName<TipoPrato>(valor, out _))
            .WithMessage($"Tipo de prato inválido. Use: {string.Join(", ", Enumeration.GetAll<TipoPrato>())}.");
        validator.RuleFor(descricao).MaximumLength(Prato.DescricaoTamanhoMaximo);
        validator.RuleFor(alergenoIds).NotNull().WithMessage("Informe os alergênicos (lista vazia se não tiver).");
    }

    /// <summary>Erro de validação se algum alergênico não existir; nulo se todos existem.</summary>
    public static async Task<ValidacaoError?> AlergenosInexistentesAsync(
        IPratoRepository pratos,
        IReadOnlyList<int> alergenoIds,
        CancellationToken cancellationToken)
    {
        var inexistentes = await pratos.AlergenosInexistentesAsync(alergenoIds, cancellationToken);
        return inexistentes.Count == 0
            ? null
            : new ValidacaoError("AlergenoIds", $"Alergênico(s) não encontrado(s): {string.Join(", ", inexistentes)}.");
    }
}

/// <summary>Funcionário cadastra um prato (com os alergênicos). Devolve o Id criado.</summary>
public sealed record CriarPratoCommand(
    string Nome,
    string Tipo,
    string? Descricao,
    IReadOnlyList<int> AlergenoIds) : IRequest<Result<int>>;

public sealed class CriarPratoCommandValidator : AbstractValidator<CriarPratoCommand>
{
    public CriarPratoCommandValidator()
    {
        this.CamposDoPrato(c => c.Nome, c => c.Tipo, c => c.Descricao, c => c.AlergenoIds);
    }
}

public sealed class CriarPratoCommandHandler(IPratoRepository pratos, INotificadorTempoReal notificador)
    : IRequestHandler<CriarPratoCommand, Result<int>>
{
    public async Task<Result<int>> Handle(CriarPratoCommand command, CancellationToken cancellationToken)
    {
        if (await pratos.ExisteNomeAsync(command.Nome, cancellationToken: cancellationToken))
        {
            return Result.Fail<int>(new ConflitoError($"Já existe um prato chamado \"{Prato.NormalizarNome(command.Nome)}\"."));
        }

        if (await RegrasPrato.AlergenosInexistentesAsync(pratos, command.AlergenoIds, cancellationToken) is { } erro)
        {
            return Result.Fail<int>(erro);
        }

        var prato = pratos.Adicionar(new Prato(
            command.Nome,
            Enumeration.FromName<TipoPrato>(command.Tipo),
            command.Descricao,
            command.AlergenoIds));
        await pratos.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok(prato.Id);
    }
}

/// <summary>Funcionário altera um prato (vale para todos os cardápios em que ele está).</summary>
public sealed record AtualizarPratoCommand(
    int PratoId,
    string Nome,
    string Tipo,
    string? Descricao,
    IReadOnlyList<int> AlergenoIds) : IRequest<Result>;

public sealed class AtualizarPratoCommandValidator : AbstractValidator<AtualizarPratoCommand>
{
    public AtualizarPratoCommandValidator()
    {
        RuleFor(c => c.PratoId).GreaterThan(0);
        this.CamposDoPrato(c => c.Nome, c => c.Tipo, c => c.Descricao, c => c.AlergenoIds);
    }
}

public sealed class AtualizarPratoCommandHandler(IPratoRepository pratos, INotificadorTempoReal notificador)
    : IRequestHandler<AtualizarPratoCommand, Result>
{
    public async Task<Result> Handle(AtualizarPratoCommand command, CancellationToken cancellationToken)
    {
        var prato = await pratos.ObterAsync(command.PratoId, cancellationToken);
        if (prato is null)
        {
            return Result.Fail(new NaoEncontradoError($"Prato {command.PratoId} não encontrado."));
        }

        if (await pratos.ExisteNomeAsync(command.Nome, prato.Id, cancellationToken))
        {
            return Result.Fail(new ConflitoError($"Já existe um prato chamado \"{Prato.NormalizarNome(command.Nome)}\"."));
        }

        if (await RegrasPrato.AlergenosInexistentesAsync(pratos, command.AlergenoIds, cancellationToken) is { } erro)
        {
            return Result.Fail(erro);
        }

        prato.Atualizar(command.Nome, Enumeration.FromName<TipoPrato>(command.Tipo), command.Descricao, command.AlergenoIds);
        await pratos.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok();
    }
}

/// <summary>Funcionário exclui um prato que não está em nenhum cardápio.</summary>
public sealed record RemoverPratoCommand(int PratoId) : IRequest<Result>;

public sealed class RemoverPratoCommandValidator : AbstractValidator<RemoverPratoCommand>
{
    public RemoverPratoCommandValidator()
    {
        RuleFor(c => c.PratoId).GreaterThan(0);
    }
}

public sealed class RemoverPratoCommandHandler(IPratoRepository pratos, INotificadorTempoReal notificador)
    : IRequestHandler<RemoverPratoCommand, Result>
{
    public async Task<Result> Handle(RemoverPratoCommand command, CancellationToken cancellationToken)
    {
        var prato = await pratos.ObterAsync(command.PratoId, cancellationToken);
        if (prato is null)
        {
            return Result.Fail(new NaoEncontradoError($"Prato {command.PratoId} não encontrado."));
        }

        var cardapios = await pratos.ContarCardapiosAsync(prato.Id, cancellationToken);
        if (cardapios > 0)
        {
            return Result.Fail(new ConflitoError(
                $"O prato \"{prato.Nome}\" está em {cardapios} {(cardapios == 1 ? "cardápio" : "cardápios")}. " +
                "Tire-o desses cardápios antes de excluir."));
        }

        pratos.Remover(prato);
        await pratos.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok();
    }
}
