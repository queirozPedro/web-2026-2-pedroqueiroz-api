using System.Globalization;
using System.Text.RegularExpressions;
using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.TenantAggregate;

/// <summary>
/// Restaurante Universitário atendido pelo sistema: nome, local, horário e preços do almoço
/// e da janta, logo e cores do app. Usuários, estudantes, cardápios, o calendário, consumos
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
    /// Contraste mínimo entre a cor do texto e as cores principal e secundária (o texto do
    /// menu lateral e dos botões fica sobre elas): 3:1, o mínimo da WCAG para componentes e
    /// texto em destaque.
    /// </summary>
    public const double ContrasteMinimo = 3.0;

    /// <summary>Cor do texto até o funcionário escolher outra (a de antes desta opção).</summary>
    public const string CorTextoPadrao = "#ffffff";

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
        CorTexto = null!;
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

    /// <summary>"#rrggbb": texto sobre a cor principal (menu lateral) e a secundária (botões, item ativo).</summary>
    public string CorTexto { get; private set; }

    /// <summary>
    /// Chave da logo no bucket do S3; nula sem logo (o app mostra a do Cumbuca). A coluna
    /// guarda o nome antigo (foto).
    /// </summary>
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

    /// <summary>
    /// Cores do app. A do texto fica sobre a principal e a secundária, então precisa de
    /// contraste de pelo menos <see cref="ContrasteMinimo"/> com as duas.
    /// </summary>
    public void DefinirCores(string principal, string secundaria, string texto)
    {
        if (!CorValida(principal) || !CorValida(secundaria) || !CorValida(texto))
        {
            throw new DomainException("As cores precisam estar no formato #RRGGBB.");
        }

        if (!ContrasteSuficiente(principal, texto) || !ContrasteSuficiente(secundaria, texto))
        {
            throw new DomainException(
                "A cor do texto precisa contrastar com a principal e a secundária para ficar legível.");
        }

        CorPrincipal = principal.ToLowerInvariant();
        CorSecundaria = secundaria.ToLowerInvariant();
        CorTexto = texto.ToLowerInvariant();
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

    /// <summary>Troca (ou remove, com nulo) a logo. Devolve a chave anterior, para apagar do bucket.</summary>
    public string? DefinirFoto(string? chave)
    {
        var anterior = FotoChave;
        FotoChave = string.IsNullOrWhiteSpace(chave) ? null : chave;
        return anterior;
    }

    public static bool CorValida(string? cor) => cor is not null && FormatoCor.IsMatch(cor);

    public static bool UfValida(string? uf) =>
        uf is not null && Ufs.Contains(uf.Trim().ToUpperInvariant());

    /// <summary>Luminância relativa (WCAG) de "#rrggbb", de 0 (preto) a 1 (branco).</summary>
    private static double Luminancia(string cor)
    {
        static double Canal(string hex)
        {
            var valor = int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return valor <= 0.03928 ? valor / 12.92 : Math.Pow((valor + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Canal(cor.Substring(1, 2))
               + 0.7152 * Canal(cor.Substring(3, 2))
               + 0.0722 * Canal(cor.Substring(5, 2));
    }

    /// <summary>Contraste (WCAG) entre duas cores "#rrggbb", de 1 a 21 (a ordem não importa).</summary>
    public static double Contraste(string cor1, string cor2)
    {
        var a = Luminancia(cor1);
        var b = Luminancia(cor2);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    public static bool ContrasteSuficiente(string? fundo, string? texto) =>
        CorValida(fundo) && CorValida(texto) && Contraste(fundo!, texto!) >= ContrasteMinimo;
}
