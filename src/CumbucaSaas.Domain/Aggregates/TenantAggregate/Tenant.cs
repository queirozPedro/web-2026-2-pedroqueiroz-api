using System.Globalization;
using System.Text.RegularExpressions;
using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.TenantAggregate;

/// <summary>
/// Restaurante Universitário atendido pelo sistema: nome, local, horário e preços do almoço
/// e da janta, foto e cores do app. Usuários, estudantes, cardápios, o calendário, consumos
/// e feedbacks pertencem a um tenant pela coluna TenantId (sem navegação, como entre
/// agregados). Por enquanto existe um só (gravado pela migration) e todo usuário entra nele.
/// </summary>
public class Tenant : AggregateRoot
{
    public const int NomeTamanhoMaximo = 150;
    public const int NomeResponsavelTamanhoMaximo = 150;
    public const int EnderecoTamanhoMaximo = 200;
    public const int CidadeTamanhoMaximo = 100;
    public const int FotoChaveTamanhoMaximo = 300;

    /// <summary>
    /// Contraste mínimo das cores com o texto branco (o menu lateral e o item ativo/botões
    /// têm texto branco): 3:1, o mínimo da WCAG para componentes e texto em destaque.
    /// </summary>
    public const double ContrasteMinimoComBranco = 3.0;

    /// <summary>Tenant em que todo usuário novo entra, até existir a divisão entre tenants.</summary>
    public const int PadraoId = 1;

    public static readonly IReadOnlyList<string> Ufs =
    [
        "AC", "AL", "AM", "AP", "BA", "CE", "DF", "ES", "GO", "MA", "MG", "MS", "MT", "PA",
        "PB", "PE", "PI", "PR", "RJ", "RN", "RO", "RR", "RS", "SC", "SE", "SP", "TO"
    ];

    private static readonly Regex FormatoCor = new("^#[0-9a-fA-F]{6}$", RegexOptions.Compiled);

    // Usado pelo EF Core.
    private Tenant()
    {
        Nome = null!;
        NomeResponsavel = null!;
        Cidade = null!;
        Uf = null!;
        CorPrincipal = null!;
        CorSecundaria = null!;
        Almoco = null!;
        Janta = null!;
    }

    public string Nome { get; private set; }

    public string NomeResponsavel { get; private set; }

    /// <summary>Rua, número, bairro (opcional).</summary>
    public string? Endereco { get; private set; }

    public string Cidade { get; private set; }

    /// <summary>Sigla do estado, em maiúsculas (ex.: "RN").</summary>
    public string Uf { get; private set; }

    /// <summary>"#rrggbb": fundo do menu lateral.</summary>
    public string CorPrincipal { get; private set; }

    /// <summary>"#rrggbb": destaques (item ativo do menu, botões, links).</summary>
    public string CorSecundaria { get; private set; }

    /// <summary>Chave da foto no bucket do S3; nula sem foto.</summary>
    public string? FotoChave { get; private set; }

    /// <summary>Horário e preços do almoço (iguais todos os dias).</summary>
    public TurnoRestaurante Almoco { get; private set; }

    /// <summary>Horário e preços da janta (iguais todos os dias).</summary>
    public TurnoRestaurante Janta { get; private set; }

    /// <summary>Horário e preços do turno pedido.</summary>
    public TurnoRestaurante DoTurno(Turno turno) => turno.Id == Turno.Almoco.Id ? Almoco : Janta;

    public void AtualizarDados(string nome, string nomeResponsavel, string? endereco, string cidade, string uf)
    {
        if (string.IsNullOrWhiteSpace(nome) || string.IsNullOrWhiteSpace(nomeResponsavel) || string.IsNullOrWhiteSpace(cidade))
        {
            throw new DomainException("Nome, responsável e cidade são obrigatórios.");
        }

        if (!UfValida(uf))
        {
            throw new DomainException("Informe uma UF válida (ex.: RN).");
        }

        Nome = nome.Trim();
        NomeResponsavel = nomeResponsavel.Trim();
        Endereco = string.IsNullOrWhiteSpace(endereco) ? null : endereco.Trim();
        Cidade = cidade.Trim();
        Uf = uf.Trim().ToUpperInvariant();
    }

    public void DefinirCores(string principal, string secundaria)
    {
        if (!CorValida(principal) || !CorValida(secundaria))
        {
            throw new DomainException("As cores precisam estar no formato #RRGGBB.");
        }

        if (!ContrasteSuficiente(principal) || !ContrasteSuficiente(secundaria))
        {
            throw new DomainException("As cores precisam ser escuras o bastante para o texto branco ficar legível.");
        }

        CorPrincipal = principal.ToLowerInvariant();
        CorSecundaria = secundaria.ToLowerInvariant();
    }

    /// <summary>O almoço precisa terminar antes de a janta abrir.</summary>
    public void DefinirTurnos(TurnoRestaurante almoco, TurnoRestaurante janta)
    {
        if (almoco.Fechamento > janta.Abertura)
        {
            throw new DomainException("O almoço precisa terminar antes de a janta abrir.");
        }

        Almoco = almoco;
        Janta = janta;
    }

    /// <summary>Troca (ou remove, com nulo) a foto. Devolve a chave anterior, para apagar do bucket.</summary>
    public string? DefinirFoto(string? chave)
    {
        var anterior = FotoChave;
        FotoChave = string.IsNullOrWhiteSpace(chave) ? null : chave;
        return anterior;
    }

    public static bool CorValida(string? cor) => cor is not null && FormatoCor.IsMatch(cor);

    public static bool UfValida(string? uf) =>
        uf is not null && Ufs.Contains(uf.Trim().ToUpperInvariant());

    /// <summary>Contraste (WCAG) entre a cor e o branco, de 1 a 21.</summary>
    public static double ContrasteComBranco(string cor)
    {
        static double Canal(string hex)
        {
            var valor = int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return valor <= 0.03928 ? valor / 12.92 : Math.Pow((valor + 0.055) / 1.055, 2.4);
        }

        var luminancia = 0.2126 * Canal(cor.Substring(1, 2))
                         + 0.7152 * Canal(cor.Substring(3, 2))
                         + 0.0722 * Canal(cor.Substring(5, 2));
        return 1.05 / (luminancia + 0.05);
    }

    public static bool ContrasteSuficiente(string? cor) =>
        CorValida(cor) && ContrasteComBranco(cor!) >= ContrasteMinimoComBranco;
}
