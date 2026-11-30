using CumbucaSaas.API.Behaviors;
using CumbucaSaas.API.Queries;
using CumbucaSaas.API.TempoReal;
using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.Aggregates.TenantAggregate;
using CumbucaSaas.Infrastructure;
using FluentResults;
using FluentValidation;
using MediatR;

namespace CumbucaSaas.API.Commands;

/// <summary>Horário e preços (R$) de um turno do restaurante, iguais todos os dias.</summary>
public sealed record TurnoRestauranteDados(
    TimeOnly Abertura,
    TimeOnly Fechamento,
    decimal PrecoAluno,
    decimal PrecoVisitante);

/// <summary>
/// PUT /api/restaurante: o funcionário altera os dados do restaurante (tenant) em que está:
/// nome, responsável, local, cores do app (principal, secundária e do texto) e o horário e
/// os preços do almoço e da janta. Sem a cor do texto, fica a que já estava.
/// Os dias futuros do calendário ainda sem movimento passam a usar o horário novo.
/// </summary>
public sealed record AtualizarRestauranteCommand(
    string Nome,
    string NomeResponsavel,
    string? Endereco,
    string Cidade,
    string Uf,
    string CorPrincipal,
    string CorSecundaria,
    TurnoRestauranteDados Almoco,
    TurnoRestauranteDados Janta,
    string? CorTexto = null) : IRequest<Result>;

public sealed class AtualizarRestauranteCommandValidator : AbstractValidator<AtualizarRestauranteCommand>
{
    public AtualizarRestauranteCommandValidator()
    {
        RuleFor(c => c.Nome).NotEmpty().WithMessage("Informe o nome do restaurante.")
            .MaximumLength(Tenant.NomeTamanhoMaximo);
        RuleFor(c => c.NomeResponsavel).NotEmpty().WithMessage("Informe o responsável.")
            .MaximumLength(Tenant.NomeResponsavelTamanhoMaximo);
        RuleFor(c => c.Endereco).MaximumLength(Tenant.EnderecoTamanhoMaximo);
        RuleFor(c => c.Cidade).NotEmpty().WithMessage("Informe a cidade.")
            .MaximumLength(Tenant.CidadeTamanhoMaximo);
        RuleFor(c => c.Uf).Must(Tenant.UfValida).WithMessage("Informe uma UF válida (ex.: RN).");

        RuleFor(c => c.CorPrincipal).Cor("principal");
        RuleFor(c => c.CorSecundaria).Cor("secundária");
        RuleFor(c => c.CorTexto!).Cor("do texto").When(c => c.CorTexto is not null);

        // Contraste com a cor do texto (a de agora, se não vier): conferido no handler, que
        // conhece a cor atual; aqui, só quando ela vem no pedido.
        RuleFor(c => c.CorPrincipal)
            .Must((c, cor) => Tenant.ContrasteSuficiente(cor, c.CorTexto))
            .When(c => c.CorTexto is not null && Tenant.CorValida(c.CorTexto) && Tenant.CorValida(c.CorPrincipal))
            .WithMessage(MensagemContraste("principal"));
        RuleFor(c => c.CorSecundaria)
            .Must((c, cor) => Tenant.ContrasteSuficiente(cor, c.CorTexto))
            .When(c => c.CorTexto is not null && Tenant.CorValida(c.CorTexto) && Tenant.CorValida(c.CorSecundaria))
            .WithMessage(MensagemContraste("secundária"));

        RuleFor(c => c.Almoco).NotNull().WithMessage("Informe o horário e os preços do almoço.")
            .SetValidator(new TurnoRestauranteValidator("almoço"));
        RuleFor(c => c.Janta).NotNull().WithMessage("Informe o horário e os preços da janta.")
            .SetValidator(new TurnoRestauranteValidator("janta"));

        // Pelo comando inteiro: sem acessar Almoco/Janta quando vierem nulos.
        RuleFor(c => c)
            .Must(c => c.Almoco is null || c.Janta is null || c.Almoco.Fechamento <= c.Janta.Abertura)
            .OverridePropertyName("Almoco")
            .WithMessage("O almoço precisa terminar antes de a janta abrir.");
    }

    internal static string MensagemContraste(string qual) =>
        $"A cor {qual} e a cor do texto ficam parecidas demais: o contraste precisa ser de pelo menos " +
        $"{Tenant.ContrasteMinimo:0.#}:1. Escureça ou clareie uma das duas.";

    private sealed class TurnoRestauranteValidator : AbstractValidator<TurnoRestauranteDados>
    {
        public TurnoRestauranteValidator(string turno)
        {
            RuleFor(t => t.Fechamento).GreaterThan(t => t.Abertura)
                .WithMessage($"O fechamento do {turno} deve ser depois da abertura.");

            // numeric(10,2) no banco: até 8 dígitos inteiros e 2 casas decimais.
            RuleFor(t => t.PrecoAluno).GreaterThan(0).PrecisionScale(10, 2, true)
                .WithMessage($"Informe o preço do aluno no {turno} (maior que zero, com até 2 casas).");
            RuleFor(t => t.PrecoVisitante).GreaterThan(0).PrecisionScale(10, 2, true)
                .WithMessage($"Informe o preço do visitante no {turno} (maior que zero, com até 2 casas).");
            RuleFor(t => t.PrecoAluno).LessThanOrEqualTo(t => t.PrecoVisitante)
                .WithMessage($"No {turno}, o preço do aluno não pode ser maior que o do visitante.");
        }
    }
}

internal static class RegrasRestaurante
{
    public static IRuleBuilderOptions<T, string> Cor<T>(this IRuleBuilder<T, string> regra, string qual) =>
        regra
            .Must(Tenant.CorValida)
            .WithMessage($"A cor {qual} precisa estar no formato #RRGGBB.");
}

public sealed class AtualizarRestauranteCommandHandler(
    ITenantRepository tenants,
    ICalendarioRefeicaoRepository calendarios,
    ITenantAtual tenantAtual,
    INotificadorTempoReal notificador)
    : IRequestHandler<AtualizarRestauranteCommand, Result>
{
    public async Task<Result> Handle(AtualizarRestauranteCommand command, CancellationToken cancellationToken)
    {
        var tenant = await tenants.ObterAsync(tenantAtual.Obrigatorio(), cancellationToken);
        if (tenant is null)
        {
            return Result.Fail(new NaoEncontradoError("Restaurante não encontrado."));
        }

        var almoco = Converter(command.Almoco);
        var janta = Converter(command.Janta);
        var almocoMudou = !tenant.Almoco.MesmoHorario(almoco);
        var jantaMudou = !tenant.Janta.MesmoHorario(janta);

        tenant.AtualizarDados(command.Nome, command.NomeResponsavel, command.Endereco, command.Cidade, command.Uf);
        // Sem a cor do texto no pedido (cliente antigo), vale a atual.
        var corTexto = command.CorTexto ?? tenant.CorTexto;
        foreach (var (cor, qual) in new[] { (command.CorPrincipal, "principal"), (command.CorSecundaria, "secundária") })
        {
            if (!Tenant.ContrasteSuficiente(cor, corTexto))
            {
                return Result.Fail(new ValidacaoError(
                    qual == "principal" ? nameof(command.CorPrincipal) : nameof(command.CorSecundaria),
                    AtualizarRestauranteCommandValidator.MensagemContraste(qual)));
            }
        }

        tenant.DefinirCores(command.CorPrincipal, command.CorSecundaria, corTexto);
        tenant.DefinirTurnos(almoco, janta);

        // Dias que ainda vão acontecer seguem o horário novo; passado e hoje ficam como foram.
        foreach (var (turno, mudou, horario) in new[] { (Turno.Almoco, almocoMudou, almoco), (Turno.Janta, jantaMudou, janta) })
        {
            if (!mudou)
            {
                continue;
            }

            foreach (var dia in await calendarios.ListarFuturosSemMovimentoAsync(turno, HoraLocal.Hoje, cancellationToken))
            {
                dia.AjustarHorario(horario.Abertura, horario.Fechamento);
            }
        }

        await tenants.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        await notificador.NotificarAsync("restaurante-atualizado", cancellationToken);
        if (almocoMudou || jantaMudou)
        {
            await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);
        }

        return Result.Ok();
    }

    private static TurnoRestaurante Converter(TurnoRestauranteDados dados) =>
        new(dados.Abertura, dados.Fechamento, dados.PrecoAluno, dados.PrecoVisitante);
}
