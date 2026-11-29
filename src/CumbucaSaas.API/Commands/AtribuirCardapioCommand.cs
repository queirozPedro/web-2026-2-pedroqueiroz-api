using CumbucaSaas.API.Behaviors;
using CumbucaSaas.API.Queries;
using CumbucaSaas.API.TempoReal;
using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.Aggregates.CardapioAggregate;
using CumbucaSaas.Domain.Aggregates.ConsumoAggregate;
using CumbucaSaas.Domain.Aggregates.DiaSemFuncionamentoAggregate;
using CumbucaSaas.Domain.Aggregates.FeedbackAggregate;
using CumbucaSaas.Domain.Aggregates.ReservaAggregate;
using CumbucaSaas.Domain.Aggregates.TenantAggregate;
using CumbucaSaas.Domain.SeedWork;
using CumbucaSaas.Infrastructure;
using FluentResults;
using FluentValidation;
using MediatR;

using CumbucaSaas.API.Observabilidade;

namespace CumbucaSaas.API.Commands;

/// <summary>
/// PUT /api/calendario/{data}/{turno}: o funcionário atribui um cardápio a um dia do
/// calendário. Se o dia ainda não tem esse turno, ele é criado com o horário do restaurante;
/// se já tem, o cardápio é trocado (a não ser que a refeição já tenha consumo ou feedback).
/// Devolve o Id da refeição (CalendarioRefeicao).
/// </summary>
public sealed record AtribuirCardapioCommand(DateOnly Data, string Turno, int CardapioId) : IRequest<Result<int>>;

public sealed class AtribuirCardapioCommandValidator : AbstractValidator<AtribuirCardapioCommand>
{
    public AtribuirCardapioCommandValidator()
    {
        RuleFor(c => c.Turno)
            .Must(turno => Enumeration.TryFromName<Turno>(turno, out _))
            .WithMessage(c => $"Turno '{c.Turno}' inválido. Use: {string.Join(", ", Enumeration.GetAll<Turno>())}.");
        RuleFor(c => c.CardapioId).GreaterThan(0).WithMessage("Escolha o cardápio.");
    }
}

public sealed class AtribuirCardapioCommandHandler(
    ICalendarioRefeicaoRepository calendarios,
    ICardapioRepository cardapios,
    ITenantRepository tenants,
    IRegistroConsumoRepository consumos,
    IFeedbackRepository feedbacks,
    IDiaSemFuncionamentoRepository diasSemFuncionamento,
    ITenantAtual tenantAtual,
    INotificadorTempoReal notificador)
    : IRequestHandler<AtribuirCardapioCommand, Result<int>>
{
    public async Task<Result<int>> Handle(AtribuirCardapioCommand command, CancellationToken cancellationToken)
    {
        var turno = Enumeration.FromName<Turno>(command.Turno);

        var cardapio = await cardapios.ObterAsync(command.CardapioId, cancellationToken);
        if (cardapio is null)
        {
            return Result.Fail<int>(new NaoEncontradoError($"Cardápio {command.CardapioId} não encontrado."));
        }

        if (cardapio.Turno.Id != turno.Id)
        {
            return Result.Fail<int>(new ValidacaoError(
                nameof(command.CardapioId),
                $"O cardápio \"{cardapio.Nome}\" é de {CriarCardapioCommandHandler.Rotulo(cardapio.Turno)}, " +
                $"não de {CriarCardapioCommandHandler.Rotulo(turno)}."));
        }

        if (await diasSemFuncionamento.FechadoAsync(command.Data, turno, cancellationToken) is { } fechado)
        {
            return Result.Fail<int>(new ConflitoError(
                $"O restaurante não abre no {CriarCardapioCommandHandler.Rotulo(turno)} de {command.Data:dd/MM/yyyy} " +
                $"({fechado.Motivo}). Reabra o dia antes de atribuir um cardápio."));
        }

        var refeicao = await calendarios.ObterPorDataAsync(command.Data, turno, cancellationToken);
        if (refeicao is null)
        {
            var tenant = await tenants.ObterAsync(tenantAtual.Obrigatorio(), cancellationToken);
            if (tenant is null)
            {
                return Result.Fail<int>(new NaoEncontradoError("Restaurante não encontrado."));
            }

            var horario = tenant.DoTurno(turno);
            refeicao = calendarios.Adicionar(
                CalendarioRefeicao.ComCardapio(command.Data, cardapio, horario.Abertura, horario.Fechamento));
        }
        else if (refeicao.CardapioId != cardapio.Id)
        {
            // O que já foi servido ou avaliado não muda de cardápio.
            if (await consumos.ExisteNoTurnoAsync(refeicao.Id, cancellationToken)
                || await feedbacks.ExisteNaRefeicaoAsync(refeicao.Id, cancellationToken: cancellationToken))
            {
                return Result.Fail<int>(new ConflitoError(
                    $"O {CriarCardapioCommandHandler.Rotulo(turno)} de {command.Data:dd/MM/yyyy} já tem consumos ou " +
                    "feedbacks registrados e não pode trocar de cardápio."));
            }

            refeicao.AtribuirCardapio(cardapio);
        }

        await calendarios.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok(refeicao.Id);
    }
}

/// <summary>
/// DELETE /api/calendario/{data}/{turno}: o funcionário tira o cardápio de um dia, o que
/// remove a refeição do calendário (e as reservas dela). Bloqueado quando já há produção,
/// caixa, consumo ou feedback.
/// </summary>
public sealed record TirarCardapioCommand(DateOnly Data, string Turno) : IRequest<Result>;

public sealed class TirarCardapioCommandValidator : AbstractValidator<TirarCardapioCommand>
{
    public TirarCardapioCommandValidator()
    {
        RuleFor(c => c.Turno)
            .Must(turno => Enumeration.TryFromName<Turno>(turno, out _))
            .WithMessage(c => $"Turno '{c.Turno}' inválido. Use: {string.Join(", ", Enumeration.GetAll<Turno>())}.");
    }
}

public sealed class TirarCardapioCommandHandler(
    ICalendarioRefeicaoRepository calendarios,
    IRegistroConsumoRepository consumos,
    IFeedbackRepository feedbacks,
    IReservaRepository reservas,
    INotificadorTempoReal notificador)
    : IRequestHandler<TirarCardapioCommand, Result>
{
    public async Task<Result> Handle(TirarCardapioCommand command, CancellationToken cancellationToken)
    {
        var turno = Enumeration.FromName<Turno>(command.Turno);
        var refeicao = await calendarios.ObterPorDataAsync(command.Data, turno, cancellationToken);
        if (refeicao is null)
        {
            return Result.Fail(new NaoEncontradoError(
                $"Não há {CriarCardapioCommandHandler.Rotulo(turno)} no calendário em {command.Data:dd/MM/yyyy}."));
        }

        // Consumo e feedback são outros agregados; no banco, as chaves estrangeiras com
        // Restrict também impedem apagar a refeição.
        if (refeicao.PossuiMovimento
            || await consumos.ExisteNoTurnoAsync(refeicao.Id, cancellationToken)
            || await feedbacks.ExisteNaRefeicaoAsync(refeicao.Id, cancellationToken: cancellationToken))
        {
            return Result.Fail(new ConflitoError(
                $"O {CriarCardapioCommandHandler.Rotulo(turno)} de {command.Data:dd/MM/yyyy} já tem produção, caixa, " +
                "consumos ou feedbacks registrados e não pode sair do calendário."));
        }

        // As reservas não são movimento: saem junto (e ficam na auditoria).
        foreach (var reserva in await reservas.ListarDaRefeicaoAsync(refeicao.Id, cancellationToken))
        {
            reservas.Remover(reserva);
        }

        calendarios.Remover(refeicao);
        await calendarios.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);

        return Result.Ok();
    }
}

/// <summary>
/// POST /api/calendario/periodo: o funcionário atribui o mesmo cardápio a um intervalo de dias
/// (de Inicio a Fim, até <see cref="DiasMaximo"/> dias), só nos dias da semana escolhidos.
/// Dias fechados ficam de fora; dias que já têm outro cardápio só são trocados com Substituir
/// (e nunca os que já têm consumo ou feedback).
/// </summary>
/// <param name="DiasDaSemana">0 = domingo ... 6 = sábado (como <see cref="DayOfWeek"/>).</param>
public sealed record AtribuirCardapioPeriodoCommand(
    DateOnly Inicio,
    DateOnly Fim,
    string Turno,
    int CardapioId,
    IReadOnlyList<int> DiasDaSemana,
    bool Substituir) : IRequest<Result<ResultadoPeriodo>>
{
    public const int DiasMaximo = 120;
}

/// <summary>Resumo do que foi feito no período.</summary>
public sealed record ResultadoPeriodo(
    int Atribuidos,
    int JaTinham,
    IReadOnlyList<DiaIgnorado> Ignorados);

/// <param name="Motivo">"fechado", "outro_cardapio" ou "com_movimento".</param>
public sealed record DiaIgnorado(DateOnly Data, string Motivo, string Detalhe);

public sealed class AtribuirCardapioPeriodoCommandValidator : AbstractValidator<AtribuirCardapioPeriodoCommand>
{
    public AtribuirCardapioPeriodoCommandValidator()
    {
        RuleFor(c => c.Turno)
            .Must(turno => Enumeration.TryFromName<Turno>(turno, out _))
            .WithMessage(c => $"Turno '{c.Turno}' inválido. Use: {string.Join(", ", Enumeration.GetAll<Turno>())}.");
        RuleFor(c => c.CardapioId).GreaterThan(0).WithMessage("Escolha o cardápio.");
        RuleFor(c => c.Fim)
            .GreaterThanOrEqualTo(c => c.Inicio)
            .WithMessage("O fim do período não pode ser antes do início.");
        RuleFor(c => c.Fim)
            .Must((c, fim) => fim.DayNumber - c.Inicio.DayNumber < AtribuirCardapioPeriodoCommand.DiasMaximo)
            .WithMessage($"Escolha um período de até {AtribuirCardapioPeriodoCommand.DiasMaximo} dias.");
        RuleFor(c => c.DiasDaSemana)
            .NotEmpty().WithMessage("Marque ao menos um dia da semana.")
            .Must(dias => dias.All(dia => dia is >= 0 and <= 6)).WithMessage("Dia da semana inválido (0 a 6).");
    }
}

public sealed class AtribuirCardapioPeriodoCommandHandler(
    ICalendarioRefeicaoRepository calendarios,
    ICardapioRepository cardapios,
    ITenantRepository tenants,
    IRegistroConsumoRepository consumos,
    IFeedbackRepository feedbacks,
    IDiaSemFuncionamentoRepository diasSemFuncionamento,
    ITenantAtual tenantAtual,
    INotificadorTempoReal notificador,
    ILogger<AtribuirCardapioPeriodoCommandHandler> logger)
    : IRequestHandler<AtribuirCardapioPeriodoCommand, Result<ResultadoPeriodo>>
{
    public async Task<Result<ResultadoPeriodo>> Handle(
        AtribuirCardapioPeriodoCommand command,
        CancellationToken cancellationToken)
    {
        var turno = Enumeration.FromName<Turno>(command.Turno);

        var cardapio = await cardapios.ObterAsync(command.CardapioId, cancellationToken);
        if (cardapio is null)
        {
            return Result.Fail<ResultadoPeriodo>(new NaoEncontradoError($"Cardápio {command.CardapioId} não encontrado."));
        }

        if (cardapio.Turno.Id != turno.Id)
        {
            return Result.Fail<ResultadoPeriodo>(new ValidacaoError(
                nameof(command.CardapioId),
                $"O cardápio \"{cardapio.Nome}\" é de {CriarCardapioCommandHandler.Rotulo(cardapio.Turno)}, " +
                $"não de {CriarCardapioCommandHandler.Rotulo(turno)}."));
        }

        var tenant = await tenants.ObterAsync(tenantAtual.Obrigatorio(), cancellationToken);
        if (tenant is null)
        {
            return Result.Fail<ResultadoPeriodo>(new NaoEncontradoError("Restaurante não encontrado."));
        }

        var horario = tenant.DoTurno(turno);
        var diasDaSemana = command.DiasDaSemana.Select(dia => (DayOfWeek)dia).ToHashSet();
        var atribuidos = 0;
        var jaTinham = 0;
        var ignorados = new List<DiaIgnorado>();

        for (var data = command.Inicio; data <= command.Fim; data = data.AddDays(1))
        {
            if (!diasDaSemana.Contains(data.DayOfWeek))
            {
                continue;
            }

            if (await diasSemFuncionamento.FechadoAsync(data, turno, cancellationToken) is { } fechado)
            {
                ignorados.Add(new DiaIgnorado(data, "fechado", fechado.Motivo));
                continue;
            }

            var refeicao = await calendarios.ObterPorDataAsync(data, turno, cancellationToken);
            if (refeicao is null)
            {
                calendarios.Adicionar(
                    CalendarioRefeicao.ComCardapio(data, cardapio, horario.Abertura, horario.Fechamento));
                atribuidos++;
                continue;
            }

            if (refeicao.CardapioId == cardapio.Id)
            {
                jaTinham++;
                continue;
            }

            if (!command.Substituir)
            {
                ignorados.Add(new DiaIgnorado(data, "outro_cardapio", "Já tem outro cardápio."));
                continue;
            }

            if (await consumos.ExisteNoTurnoAsync(refeicao.Id, cancellationToken)
                || await feedbacks.ExisteNaRefeicaoAsync(refeicao.Id, cancellationToken: cancellationToken))
            {
                ignorados.Add(new DiaIgnorado(data, "com_movimento", "Já tem consumos ou feedbacks."));
                continue;
            }

            refeicao.AtribuirCardapio(cardapio);
            atribuidos++;
        }

        if (atribuidos > 0)
        {
            await calendarios.UnitOfWork.SaveEntitiesAsync(cancellationToken);
            await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);
        }

        logger.LogInformation(
            EventosLog.CardapioAtribuidoNoPeriodo,
            "Cardápio {CardapioId} no {Turno} de {Inicio:yyyy-MM-dd} a {Fim:yyyy-MM-dd}: {Atribuidos} dias atribuídos, {JaTinham} já tinham, {Ignorados} ignorados (fechados {Fechados}, outro cardápio {OutroCardapio}, com movimento {ComMovimento}).",
            cardapio.Id, turno.Name, command.Inicio, command.Fim, atribuidos, jaTinham, ignorados.Count,
            ignorados.Count(d => d.Motivo == "fechado"),
            ignorados.Count(d => d.Motivo == "outro_cardapio"),
            ignorados.Count(d => d.Motivo == "com_movimento"));

        return Result.Ok(new ResultadoPeriodo(atribuidos, jaTinham, ignorados));
    }
}
