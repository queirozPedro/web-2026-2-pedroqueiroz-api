using CumbucaSaas.API.Behaviors;
using CumbucaSaas.API.Observabilidade;
using CumbucaSaas.Domain.Aggregates.EstudanteAggregate;
using CumbucaSaas.Domain.Aggregates.UsuarioAggregate;
using CumbucaSaas.Domain.SeedWork;
using FluentResults;
using FluentValidation;
using MediatR;

namespace CumbucaSaas.API.Commands;

/// <summary>
/// O usuário logado informa (ou corrige) nome completo e data de nascimento. Até
/// isso acontecer ele não acessa nenhuma tela. O e-mail é o do login e não muda aqui.
/// <para>
/// Primeiro acesso pelo Google: escolhe também o <b>perfil</b> ("estudante" ou "visitante",
/// o visitante federado). O estudante informa ainda <b>matrícula e curso</b>, que criam (ou
/// atualizam) o cadastro dele no RU. Funcionário e quem já escolheu não mandam o perfil.
/// </para>
/// </summary>
public sealed record ConcluirCadastroCommand(
    string IdExterno,
    string Nome,
    DateOnly DataNascimento,
    string? Perfil = null,
    string? Matricula = null,
    string? Curso = null)
    : IRequest<Result>;

public sealed class ConcluirCadastroCommandValidator : AbstractValidator<ConcluirCadastroCommand>
{
    public ConcluirCadastroCommandValidator()
    {
        RuleFor(c => c.IdExterno).NotEmpty();
        RuleFor(c => c.Nome).NomeCompleto();
        RuleFor(c => c.DataNascimento).DataNascimento();
        RuleFor(c => c.Perfil)
            .Must(p => p is null || p == Perfil.Estudante.Name || p == Perfil.VisitanteFederado.Name)
            .WithMessage("Escolha se você é estudante do campus ou visitante federado.");
        RuleFor(c => c.Matricula)
            .MaximumLength(Estudante.MatriculaTamanhoMaximo)
            .Matches(DadosAcademicos.FormatoMatricula).When(c => !string.IsNullOrWhiteSpace(c.Matricula))
            .WithMessage(DadosAcademicos.MensagemFormatoMatricula);
        RuleFor(c => c.Curso).MaximumLength(Estudante.CursoTamanhoMaximo);
    }
}

public sealed class ConcluirCadastroCommandHandler(
    IUsuarioRepository usuarios,
    IEstudanteRepository estudantes,
    ILogger<ConcluirCadastroCommandHandler> logger)
    : IRequestHandler<ConcluirCadastroCommand, Result>
{
    public async Task<Result> Handle(ConcluirCadastroCommand command, CancellationToken cancellationToken)
    {
        var usuario = await usuarios.ObterPorIdExternoAsync(command.IdExterno, cancellationToken);
        if (usuario is null)
        {
            return Result.Fail(new NaoEncontradoError("Usuário não encontrado."));
        }

        // Google no primeiro acesso: o perfil é obrigatório. Depois de escolhido, o campo é ignorado.
        var escolhendo = !usuario.PerfilEscolhido;
        var perfil = usuario.Perfil;
        if (escolhendo)
        {
            if (string.IsNullOrEmpty(command.Perfil))
            {
                return Result.Fail(new ValidacaoError(
                    nameof(command.Perfil), "Escolha se você é estudante do campus ou visitante federado."));
            }

            perfil = Enumeration.FromName<Perfil>(command.Perfil);
        }

        // Estudante escolhendo agora (ou mandando os dados de novo): matrícula e curso obrigatórios.
        DadosAcademicosConferidos? academicos = null;
        if (perfil.Id == Perfil.Estudante.Id
            && (escolhendo || !string.IsNullOrWhiteSpace(command.Matricula) || !string.IsNullOrWhiteSpace(command.Curso)))
        {
            var conferidos = await DadosAcademicos.ConferirAsync(
                estudantes, usuario, command.Matricula, command.Curso, cancellationToken);
            if (conferidos.IsFailed)
            {
                return conferidos.ToResult();
            }

            academicos = conferidos.Value;
        }

        if (escolhendo)
        {
            usuario.EscolherPerfil(perfil, DateTime.UtcNow);
        }

        usuario.ConcluirCadastro(command.Nome, command.DataNascimento, HoraLocal.Hoje, DateTime.UtcNow);

        Estudante? estudante = null;
        var estudanteNovo = false;
        if (academicos is not null)
        {
            (estudante, estudanteNovo) = DadosAcademicos.Aplicar(estudantes, usuario, academicos);
        }

        // Mesmo DbContext: usuário e estudante gravam juntos.
        await usuarios.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        if (escolhendo)
        {
            logger.LogInformation(
                EventosLog.PerfilEscolhido,
                "Usuário {UsuarioId} escolheu o perfil {Perfil} no primeiro acesso.",
                usuario.Id, perfil.Name);
        }

        if (estudante is not null)
        {
            logger.LogInformation(
                estudanteNovo ? EventosLog.EstudanteCadastradoPeloPerfil : EventosLog.EstudanteAtualizadoPeloPerfil,
                estudanteNovo
                    ? "Estudante {EstudanteId} cadastrado pelo próprio aluno (usuário {UsuarioId}) ao concluir o cadastro."
                    : "Estudante {EstudanteId} atualizou matrícula e curso ao concluir o cadastro (usuário {UsuarioId}).",
                estudante.Id, usuario.Id);
        }

        return Result.Ok();
    }
}
