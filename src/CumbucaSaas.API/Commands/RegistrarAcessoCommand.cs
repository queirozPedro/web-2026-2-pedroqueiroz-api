using CumbucaSaas.API.Autenticacao;
using CumbucaSaas.API.Observabilidade;
using CumbucaSaas.Domain.Aggregates.EstudanteAggregate;
using CumbucaSaas.Domain.Aggregates.TenantAggregate;
using CumbucaSaas.Domain.Aggregates.UsuarioAggregate;
using FluentResults;
using MediatR;

namespace CumbucaSaas.API.Commands;

/// <summary>
/// O que a API sabe do usuário logado. Perfil nulo = sem acesso (o motivo diz por quê).
/// Cadastro incompleto = só pode acessar as rotas de /api/usuarios/me.
/// </summary>
public sealed record AcessoUsuario(
    int? UsuarioId,
    int? TenantId,
    string? Perfil,
    bool CadastroCompleto,
    int? EstudanteId,
    string? MotivoSemAcesso);

/// <summary>
/// Chamado a cada requisição autenticada (UsuarioClaimsTransformation). O perfil sai
/// da forma de login: e-mail e senha é funcionário; Google institucional é estudante ou
/// visitante federado, conforme a pessoa escolheu no primeiro acesso.
/// No primeiro acesso cria o Usuario no tenant padrão, com o cadastro incompleto (e, no
/// Google, com a escolha do perfil pendente).
/// Define o tenant da requisição e liga o estudante ao cadastro do RU pelo e-mail.
/// </summary>
/// Roda em toda requisição autenticada: o sucesso só vai para o log em Debug
/// (<see cref="ISemLogDeSucesso"/>); primeiro acesso, login recusado e estudante ligado
/// aparecem em Information/Warning.
public sealed record RegistrarAcessoCommand(string IdExterno, string Email, bool LoginGoogle)
    : IRequest<Result<AcessoUsuario>>, ISemLogDeSucesso;

public sealed class RegistrarAcessoCommandHandler(
    IUsuarioRepository usuarios,
    IEstudanteRepository estudantes,
    TenantAtual tenantAtual,
    ILogger<RegistrarAcessoCommandHandler> logger)
    : IRequestHandler<RegistrarAcessoCommand, Result<AcessoUsuario>>
{
    public async Task<Result<AcessoUsuario>> Handle(RegistrarAcessoCommand command, CancellationToken cancellationToken)
    {
        var email = Usuario.NormalizarEmail(command.Email);
        var perfil = Perfil.PorFormaDeLogin(command.LoginGoogle, email);
        if (perfil is null)
        {
            // Google com conta fora da UFERSA: autenticado, mas sem perfil (403 nas rotas).
            // Só o domínio vai para o log, não o e-mail.
            logger.LogWarning(
                EventosLog.LoginSemPerfil,
                "Login com Google recusado: o domínio {Dominio} não é institucional ({Motivo}).",
                Dominio(email), MotivosSemAcesso.DominioNaoPermitido);
            return Result.Ok(SemAcesso(MotivosSemAcesso.DominioNaoPermitido));
        }

        var usuario = await usuarios.ObterPorIdExternoAsync(command.IdExterno, cancellationToken);
        var novo = false;
        if (usuario is null)
        {
            // O mesmo e-mail não pode ter duas contas (Google e e-mail/senha).
            if (await usuarios.ExisteEmailAsync(email, cancellationToken))
            {
                logger.LogWarning(
                    EventosLog.LoginSemPerfil,
                    "Login recusado: o e-mail (domínio {Dominio}) já pertence a outra conta, criada pela outra forma de login ({Motivo}). Login com Google: {LoginGoogle}.",
                    Dominio(email), MotivosSemAcesso.EmailEmUso, command.LoginGoogle);
                return Result.Ok(SemAcesso(MotivosSemAcesso.EmailEmUso));
            }

            usuario = usuarios.Adicionar(new Usuario(Tenant.PadraoId, command.IdExterno, email, perfil, DateTime.UtcNow));
            novo = true;
        }
        else
        {
            if (usuario.Email != email && await usuarios.ExisteEmailAsync(email, cancellationToken))
            {
                logger.LogWarning(
                    EventosLog.LoginSemPerfil,
                    "Acesso recusado ao usuário {UsuarioId}: o e-mail novo dele no Cognito já é de outra conta ({Motivo}).",
                    usuario.Id, MotivosSemAcesso.EmailEmUso);
                return Result.Ok(SemAcesso(MotivosSemAcesso.EmailEmUso));
            }

            // Só vira UPDATE se o e-mail ou o perfil mudaram.
            usuario.RegistrarAcesso(email, perfil);
        }

        await usuarios.UnitOfWork.SaveEntitiesAsync(cancellationToken);

        if (novo)
        {
            logger.LogInformation(
                EventosLog.PrimeiroAcesso,
                "Primeiro acesso: usuário {UsuarioId} criado como {Perfil} no tenant {TenantId}; falta concluir o cadastro.",
                usuario.Id, perfil.Name, usuario.TenantId);
        }

        // Daqui em diante (e no resto da requisição) as consultas ficam no tenant do usuário.
        tenantAtual.Definir(usuario.TenantId);

        // Google: o que a pessoa escolheu (estudante ou visitante federado).
        perfil = usuario.Perfil;

        int? estudanteId = null;
        if (perfil.Id == Perfil.Estudante.Id)
        {
            var estudante = await estudantes.ObterPorEmailAsync(email, cancellationToken);
            if (estudante is not null)
            {
                if (estudante.UsuarioId is null)
                {
                    estudante.VincularUsuario(usuario.Id);
                    await estudantes.UnitOfWork.SaveEntitiesAsync(cancellationToken);
                    logger.LogInformation(
                        EventosLog.EstudanteVinculado,
                        "Estudante {EstudanteId} (cadastrado pela equipe) ligado ao usuário {UsuarioId} pelo e-mail institucional.",
                        estudante.Id, usuario.Id);
                }

                estudanteId = estudante.Id;
            }
        }

        return Result.Ok(new AcessoUsuario(
            usuario.Id, usuario.TenantId, perfil.Name, usuario.CadastroCompleto, estudanteId, null));
    }

    private static AcessoUsuario SemAcesso(string motivo) => new(null, null, null, false, null, motivo);

    /// <summary>Só a parte depois do @, para o log não guardar o e-mail da pessoa.</summary>
    private static string Dominio(string email) =>
        email.LastIndexOf('@') is var arroba and >= 0 ? email[(arroba + 1)..] : "(sem domínio)";
}
