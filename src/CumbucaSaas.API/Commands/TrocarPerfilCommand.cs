using CumbucaSaas.API.Behaviors;
using CumbucaSaas.API.Observabilidade;
using CumbucaSaas.API.TempoReal;
using CumbucaSaas.Domain.Aggregates.EstudanteAggregate;
using CumbucaSaas.Domain.Aggregates.UsuarioAggregate;
using CumbucaSaas.Domain.SeedWork;
using FluentResults;
using FluentValidation;
using MediatR;

namespace CumbucaSaas.API.Commands;

/// <summary>
/// Quem entra pelo Google troca entre estudante do campus ("estudante") e visitante federado
/// ("visitante") em "Meu perfil".
/// <para>
/// Para virar estudante: com cadastro do RU para o e-mail (de antes ou feito pela equipe),
/// matrícula e curso são opcionais (se vierem, atualizam o cadastro); sem cadastro, são
/// obrigatórios e criam um. Ao virar visitante, o cadastro do RU continua guardado (com a
/// matrícula, para voltar sem digitar de novo), mas o visitante não reserva nem avalia.
/// </para>
/// </summary>
public sealed record TrocarPerfilCommand(
    string IdExterno,
    string Perfil,
    string? Matricula = null,
    string? Curso = null) : IRequest<Result>;

public sealed class TrocarPerfilCommandValidator : AbstractValidator<TrocarPerfilCommand>
{
    public TrocarPerfilCommandValidator()
    {
        RuleFor(c => c.IdExterno).NotEmpty();
        RuleFor(c => c.Perfil)
            .Must(p => p == Perfil.Estudante.Name || p == Perfil.VisitanteFederado.Name)
            .WithMessage("Escolha \"estudante\" (do campus) ou \"visitante\" (visitante federado).");
        RuleFor(c => c.Matricula)
            .MaximumLength(Estudante.MatriculaTamanhoMaximo)
            .Matches(DadosAcademicos.FormatoMatricula).When(c => !string.IsNullOrWhiteSpace(c.Matricula))
            .WithMessage(DadosAcademicos.MensagemFormatoMatricula);
        RuleFor(c => c.Curso).MaximumLength(Estudante.CursoTamanhoMaximo);
    }
}

public sealed class TrocarPerfilCommandHandler(
    IUsuarioRepository usuarios,
    IEstudanteRepository estudantes,
    INotificadorTempoReal notificador,
    ILogger<TrocarPerfilCommandHandler> logger)
    : IRequestHandler<TrocarPerfilCommand, Result>
{
    public async Task<Result> Handle(TrocarPerfilCommand command, CancellationToken cancellationToken)
    {
        var usuario = await usuarios.ObterPorIdExternoAsync(command.IdExterno, cancellationToken);
        if (usuario is null)
        {
            return Result.Fail(new NaoEncontradoError("Usuário não encontrado."));
        }

        if (!usuario.Perfil.LoginGoogle)
        {
            return Result.Fail(new ConflitoError(
                "Só quem entra com o Google institucional troca entre estudante e visitante."));
        }

        var novo = Enumeration.FromName<Perfil>(command.Perfil);
        if (novo.Id == usuario.Perfil.Id)
        {
            return Result.Ok();
        }

        DadosAcademicosConferidos? academicos = null;
        if (novo.Id == Perfil.Estudante.Id)
        {
            var existente = await estudantes.ObterPorEmailAsync(Estudante.NormalizarEmail(usuario.Email), cancellationToken);
            var informou = !string.IsNullOrWhiteSpace(command.Matricula) || !string.IsNullOrWhiteSpace(command.Curso);

            // Sem cadastro no RU, matrícula e curso são obrigatórios; com, só se quiser corrigir.
            if (existente is null || informou)
            {
                var conferidos = await DadosAcademicos.ConferirAsync(
                    estudantes, usuario, command.Matricula, command.Curso, cancellationToken);
                if (conferidos.IsFailed)
                {
                    return conferidos.ToResult();
                }

                academicos = conferidos.Value;
            }
            else if (existente.UsuarioId is null)
            {
                existente.VincularUsuario(usuario.Id);
            }
        }

        var anterior = usuario.Perfil.Name;
        usuario.TrocarPerfil(novo);
        if (academicos is not null)
        {
            DadosAcademicos.Aplicar(estudantes, usuario, academicos);
        }

        await usuarios.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        logger.LogInformation(
            EventosLog.PerfilEscolhido,
            "Usuário {UsuarioId} trocou o perfil de {PerfilAnterior} para {Perfil}.",
            usuario.Id, anterior, novo.Name);

        // Alunos da Administração mudam (o visitante não aparece como aluno).
        await notificador.NotificarAsync("dashboard-atualizado", cancellationToken);
        return Result.Ok();
    }
}
