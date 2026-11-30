using CumbucaSaas.API.Behaviors;
using CumbucaSaas.Domain.Aggregates.EstudanteAggregate;
using CumbucaSaas.Domain.Aggregates.UsuarioAggregate;
using FluentResults;

namespace CumbucaSaas.API.Commands;

/// <summary>Matrícula e curso já conferidos, com o cadastro do RU que existe para o e-mail (ou nulo).</summary>
public sealed record DadosAcademicosConferidos(string Matricula, string Curso, Estudante? Existente);

/// <summary>
/// Matrícula e curso do estudante: informados ao concluir o cadastro (primeiro acesso) e
/// em "Meu perfil". Criam o cadastro do RU (vínculo ativo, subsídio padrão) ligado ao
/// usuário ou atualizam o que a equipe já tinha feito com o mesmo e-mail.
/// </summary>
internal static class DadosAcademicos
{
    public const string FormatoMatricula = "^[0-9A-Za-z.-]+$";
    public const string MensagemFormatoMatricula = "A matrícula aceita só letras, números, ponto e hífen.";

    /// <summary>Obrigatórios e matrícula livre (409 se for de outro estudante). Nada é gravado aqui.</summary>
    public static async Task<Result<DadosAcademicosConferidos>> ConferirAsync(
        IEstudanteRepository estudantes,
        Usuario usuario,
        string? matricula,
        string? curso,
        CancellationToken cancellationToken)
    {
        matricula = matricula?.Trim();
        curso = curso?.Trim();
        if (string.IsNullOrEmpty(matricula))
        {
            return Result.Fail(new ValidacaoError("Matricula", "Informe sua matrícula."));
        }

        if (!Estudante.MatriculaComDigitosSuficientes(matricula))
        {
            return Result.Fail(new ValidacaoError("Matricula", Estudante.MensagemMatriculaCurta));
        }

        if (string.IsNullOrEmpty(curso))
        {
            return Result.Fail(new ValidacaoError("Curso", "Informe seu curso."));
        }

        var existente = await estudantes.ObterPorEmailAsync(Estudante.NormalizarEmail(usuario.Email), cancellationToken);
        if (await estudantes.ExisteMatriculaAsync(matricula, existente?.Id, cancellationToken))
        {
            return Result.Fail(new ConflitoError(
                $"A matrícula {matricula} já está cadastrada para outro estudante. Procure a equipe do restaurante."));
        }

        return Result.Ok(new DadosAcademicosConferidos(matricula, curso, existente));
    }

    /// <summary>
    /// Cria ou atualiza o cadastro do RU (o nome é o do usuário, já com o cadastro concluído).
    /// Grava junto com o usuário no próximo SaveEntitiesAsync. Devolve se o cadastro é novo.
    /// </summary>
    public static (Estudante Estudante, bool Novo) Aplicar(
        IEstudanteRepository estudantes,
        Usuario usuario,
        DadosAcademicosConferidos dados)
    {
        var estudante = dados.Existente;
        if (estudante is null)
        {
            estudante = estudantes.Adicionar(
                new Estudante(usuario.Nome!, usuario.Email, dados.Matricula, dados.Curso, TipoSubsidio.Padrao));
            estudante.VincularUsuario(usuario.Id);
            return (estudante, true);
        }

        estudante.AtualizarDadosAcademicos(usuario.Nome!, dados.Matricula, dados.Curso);
        if (estudante.UsuarioId is null)
        {
            estudante.VincularUsuario(usuario.Id);
        }

        return (estudante, false);
    }
}
