using CumbucaSaas.Domain.Aggregates.UsuarioAggregate;
using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.EstudanteAggregate;

/// <summary>
/// Estudante da UFERSA que consome no RU e envia feedbacks. Nome e e-mail ficam aqui
/// porque o cadastro pode vir antes do primeiro login (funcionário, pela API); na
/// autenticação, o Usuario criado no login é ligado ao Estudante pelo e-mail institucional.
/// O próprio estudante também cria o cadastro ao informar matrícula e curso no perfil.
/// </summary>
public class Estudante : AggregateRoot, IPertenceAoTenant
{
    /// <summary>Para mensagens: o e-mail vale com o mesmo domínio do login (ufersa.edu.br e subdomínios).</summary>
    public const string DominioInstitucional = Perfil.DominioInstitucional;
    public const int NomeTamanhoMaximo = 150;
    public const int EmailTamanhoMaximo = 150;
    public const int MatriculaTamanhoMaximo = 20;

    /// <summary>A matrícula da UFERSA tem pelo menos 10 dígitos (letras, ponto e hífen não contam).</summary>
    public const int MatriculaDigitosMinimos = 10;

    public static string MensagemMatriculaCurta =>
        $"A matrícula precisa ter pelo menos {MatriculaDigitosMinimos} dígitos.";

    /// <summary>Quantos dígitos a matrícula tem (ignora letras, ponto e hífen).</summary>
    public static int DigitosDaMatricula(string? matricula) => (matricula ?? "").Count(char.IsAsciiDigit);

    public static bool MatriculaComDigitosSuficientes(string? matricula) =>
        DigitosDaMatricula(matricula) >= MatriculaDigitosMinimos;
    public const int CursoTamanhoMaximo = 100;

    // Usado pelo EF Core.
    private Estudante()
    {
        Nome = null!;
        Email = null!;
        Matricula = null!;
        Curso = null!;
        Vinculo = null!;
        TipoSubsidio = null!;
    }

    public Estudante(string nome, string email, string matricula, string curso, TipoSubsidio tipoSubsidio)
    {
        if (string.IsNullOrWhiteSpace(nome) || string.IsNullOrWhiteSpace(matricula) || string.IsNullOrWhiteSpace(curso))
        {
            throw new DomainException("Nome, matrícula e curso são obrigatórios.");
        }

        if (!MatriculaComDigitosSuficientes(matricula))
        {
            throw new DomainException(MensagemMatriculaCurta);
        }

        Email = NormalizarEmail(email);
        if (!Perfil.EmailInstitucional(Email))
        {
            throw new DomainException($"O e-mail do estudante deve ser do domínio {DominioInstitucional}.");
        }

        Nome = nome.Trim();
        Matricula = matricula.Trim();
        Curso = curso.Trim();
        TipoSubsidio = tipoSubsidio;
        Vinculo = Vinculo.Ativo;
    }

    /// <summary>Restaurante dono do registro (preenchido pelo DbContext ao gravar).</summary>
    public int TenantId { get; private set; }

    public string Nome { get; private set; }

    /// <summary>E-mail institucional, sempre em minúsculas.</summary>
    public string Email { get; private set; }

    public string Matricula { get; private set; }

    public string Curso { get; private set; }

    public Vinculo Vinculo { get; private set; }

    public TipoSubsidio TipoSubsidio { get; private set; }

    /// <summary>Usuário (login) do estudante; nulo até o primeiro acesso dele ao sistema.</summary>
    public int? UsuarioId { get; private set; }

    public const int QrCodeChaveTamanhoMaximo = 300;

    /// <summary>
    /// Chave no bucket do S3 da foto do QR Code com que o estudante paga no restaurante
    /// ("Meu QR Code"); nula sem QR Code.
    /// </summary>
    public string? QrCodeChave { get; private set; }

    /// <summary>Troca (ou remove, com nulo) o QR Code. Devolve a chave anterior, para apagar do bucket.</summary>
    public string? DefinirQrCode(string? chave)
    {
        var anterior = QrCodeChave;
        QrCodeChave = string.IsNullOrWhiteSpace(chave) ? null : chave;
        return anterior;
    }

    /// <summary>Só estudante com vínculo ativo consome como estudante e envia feedback.</summary>
    public bool EstaAtivo => Vinculo.Id == Vinculo.Ativo.Id;

    public void AlterarVinculo(Vinculo vinculo) => Vinculo = vinculo;

    /// <summary>O estudante corrige matrícula e curso no perfil (o nome segue o do login).</summary>
    public void AtualizarDadosAcademicos(string nome, string matricula, string curso)
    {
        if (string.IsNullOrWhiteSpace(nome) || string.IsNullOrWhiteSpace(matricula) || string.IsNullOrWhiteSpace(curso))
        {
            throw new DomainException("Nome, matrícula e curso são obrigatórios.");
        }

        if (!MatriculaComDigitosSuficientes(matricula))
        {
            throw new DomainException(MensagemMatriculaCurta);
        }

        Nome = nome.Trim();
        Matricula = matricula.Trim();
        Curso = curso.Trim();
    }

    /// <summary>Liga o cadastro ao usuário que fez login com o mesmo e-mail institucional.</summary>
    public void VincularUsuario(int usuarioId)
    {
        if (UsuarioId is not null && UsuarioId != usuarioId)
        {
            throw new DomainException("Este estudante já está ligado a outro usuário.");
        }

        UsuarioId = usuarioId;
    }

    /// <summary>Mesma normalização usada para checar e-mail duplicado.</summary>
    public static string NormalizarEmail(string email) => (email ?? string.Empty).Trim().ToLowerInvariant();
}
