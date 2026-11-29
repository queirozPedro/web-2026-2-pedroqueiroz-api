using CumbucaSaas.API.Behaviors;
using CumbucaSaas.API.PerfilUsuario;
using CumbucaSaas.Domain.Aggregates.EstudanteAggregate;
using CumbucaSaas.Domain.Aggregates.UsuarioAggregate;
using FluentResults;
using FluentValidation;
using MediatR;

using CumbucaSaas.API.Observabilidade;

namespace CumbucaSaas.API.Commands;

/// <summary>Foto enviada no PUT /profile (multipart/form-data).</summary>
public sealed record FotoEnviada(Stream Conteudo, string ContentType, long Tamanho);

/// <summary>
/// PUT /profile: o usuário logado altera nome completo e data de nascimento (mesmas
/// regras do cadastro) e, se mandar, a foto de perfil. A foto vai para o S3 e o perfil
/// completo para o DynamoDB; nome e data também são atualizados no Usuario (Postgres),
/// para o app mostrar o mesmo nome em todo lugar.
/// O estudante informa também <b>matrícula e curso</b> (obrigatórios para ele): sem cadastro
/// no RU, ele é criado aqui (vínculo ativo, subsídio padrão) e ligado ao usuário; com, é
/// atualizado. Sem esse cadastro o estudante não reserva nem envia feedback.
/// </summary>
public sealed record AtualizarPerfilCommand(
    string IdExterno,
    string Nome,
    DateOnly DataNascimento,
    FotoEnviada? Foto,
    string? Matricula = null,
    string? Curso = null) : IRequest<Result>;

public sealed class AtualizarPerfilCommandValidator : AbstractValidator<AtualizarPerfilCommand>
{
    public AtualizarPerfilCommandValidator()
    {
        RuleFor(c => c.IdExterno).NotEmpty();
        RuleFor(c => c.Nome).NomeCompleto();
        RuleFor(c => c.DataNascimento).DataNascimento();
        RuleFor(c => c.Matricula)
            .MaximumLength(Estudante.MatriculaTamanhoMaximo)
            .Matches("^[0-9A-Za-z.-]+$").When(c => !string.IsNullOrWhiteSpace(c.Matricula))
            .WithMessage("A matrícula aceita só letras, números, ponto e hífen.");
        RuleFor(c => c.Curso).MaximumLength(Estudante.CursoTamanhoMaximo);

        When(c => c.Foto is not null, () =>
        {
            RuleFor(c => c.Foto!.ContentType)
                .Must(tipo => PerfilOptions.TiposFoto.ContainsKey(tipo))
                .OverridePropertyName("Foto")
                .WithMessage("A foto precisa ser JPG, PNG ou WebP.");

            RuleFor(c => c.Foto!.Tamanho)
                .InclusiveBetween(1, PerfilOptions.FotoTamanhoMaximo)
                .OverridePropertyName("Foto")
                .WithMessage($"A foto pode ter no máximo {PerfilOptions.FotoTamanhoMaximo / (1024 * 1024)} MB.");
        });
    }
}

public sealed class AtualizarPerfilCommandHandler(
    IUsuarioRepository usuarios,
    IEstudanteRepository estudantes,
    IPerfisUsuario perfis,
    IFotosPerfil fotos,
    ILogger<AtualizarPerfilCommandHandler> logger)
    : IRequestHandler<AtualizarPerfilCommand, Result>
{
    public async Task<Result> Handle(AtualizarPerfilCommand command, CancellationToken cancellationToken)
    {
        var usuario = await usuarios.ObterPorIdExternoAsync(command.IdExterno, cancellationToken);
        if (usuario is null)
        {
            return Result.Fail(new NaoEncontradoError("Usuário não encontrado."));
        }

        // Estudante: matrícula e curso, conferidos antes de subir a foto.
        Estudante? estudante = null;
        string? matricula = null;
        string? curso = null;
        if (usuario.Perfil.Id == Perfil.Estudante.Id)
        {
            matricula = command.Matricula?.Trim();
            curso = command.Curso?.Trim();
            if (string.IsNullOrEmpty(matricula))
            {
                return Result.Fail(new ValidacaoError(nameof(command.Matricula), "Informe sua matrícula."));
            }

            if (string.IsNullOrEmpty(curso))
            {
                return Result.Fail(new ValidacaoError(nameof(command.Curso), "Informe seu curso."));
            }

            estudante = await estudantes.ObterPorEmailAsync(Estudante.NormalizarEmail(usuario.Email), cancellationToken);
            if (await estudantes.ExisteMatriculaAsync(matricula, estudante?.Id, cancellationToken))
            {
                return Result.Fail(new ConflitoError(
                    $"A matrícula {matricula} já está cadastrada para outro estudante. Procure a equipe do restaurante."));
            }
        }

        var anterior = await perfis.ObterAsync(usuario.IdExterno, usuario.TenantId, cancellationToken);

        // A foto sobe primeiro; se o resto falhar, ela é apagada e nada fica pela metade.
        string? fotoNova = null;
        if (command.Foto is not null)
        {
            fotoNova = await fotos.SalvarAsync(
                $"perfis/{usuario.IdExterno}", command.Foto.Conteudo, command.Foto.ContentType, cancellationToken);
        }

        try
        {
            usuario.ConcluirCadastro(command.Nome, command.DataNascimento, HoraLocal.Hoje, DateTime.UtcNow);

            var estudanteNovo = false;
            if (matricula is not null && curso is not null)
            {
                estudanteNovo = estudante is null;
                if (estudante is null)
                {
                    estudante = estudantes.Adicionar(
                        new Estudante(usuario.Nome!, usuario.Email, matricula, curso, TipoSubsidio.Padrao));
                    estudante.VincularUsuario(usuario.Id);
                }
                else
                {
                    estudante.AtualizarDadosAcademicos(usuario.Nome!, matricula, curso);
                    if (estudante.UsuarioId is null)
                    {
                        estudante.VincularUsuario(usuario.Id);
                    }
                }
            }

            // Mesmo DbContext: usuário e estudante gravam juntos.
            await usuarios.UnitOfWork.SaveEntitiesAsync(cancellationToken);

            if (estudante is not null)
            {
                logger.LogInformation(
                    estudanteNovo ? EventosLog.EstudanteCadastradoPeloPerfil : EventosLog.EstudanteAtualizadoPeloPerfil,
                    estudanteNovo
                        ? "Estudante {EstudanteId} cadastrado pelo próprio aluno (usuário {UsuarioId}) ao informar matrícula e curso."
                        : "Estudante {EstudanteId} atualizou matrícula e curso no perfil (usuário {UsuarioId}).",
                    estudante.Id, usuario.Id);
            }

            await perfis.SalvarAsync(
                new PerfilSalvo(
                    usuario.IdExterno,
                    usuario.TenantId,
                    usuario.Email,
                    usuario.Nome!,
                    usuario.DataNascimento!.Value,
                    usuario.Perfil.Name,
                    fotoNova ?? anterior?.FotoChave,
                    DateTime.UtcNow),
                cancellationToken);
        }
        catch (Exception erro)
        {
            // A exceção segue para o middleware (500, com a pilha no log); aqui fica o que foi desfeito.
            logger.LogWarning(
                "Perfil do usuário {UsuarioId} não foi salvo ({TipoErro}); foto nova {FotoDesfeita}.",
                usuario.Id, erro.GetType().Name, fotoNova is null ? "não havia" : "apagada do S3");
            if (fotoNova is not null)
            {
                await fotos.RemoverAsync(fotoNova);
            }

            throw;
        }

        // A foto antiga só sai depois que a nova está gravada no perfil.
        if (fotoNova is not null && anterior?.FotoChave is { } fotoAntiga && fotoAntiga != fotoNova)
        {
            await fotos.RemoverAsync(fotoAntiga);
        }

        return Result.Ok();
    }
}
