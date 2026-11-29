using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.AvisoAggregate;

/// <summary>
/// Comunicado do restaurante para os estudantes ("RU fechado amanhã", "Cardápio trocado").
/// Aparece no app até a data de expiração (inclusive); sem data, até ser excluído.
/// </summary>
public class Aviso : AggregateRoot, IPertenceAoTenant
{
    public const int TituloTamanhoMaximo = 100;
    public const int MensagemTamanhoMaximo = 1000;

    // Usado pelo EF Core.
    private Aviso()
    {
        Titulo = null!;
        Mensagem = null!;
    }

    public Aviso(int autorUsuarioId, string titulo, string mensagem, DateOnly? expiraEm, DateTime publicadoEmUtc)
    {
        Titulo = null!;
        Mensagem = null!;
        AutorUsuarioId = autorUsuarioId;
        PublicadoEm = publicadoEmUtc;
        Atualizar(titulo, mensagem, expiraEm);
    }

    /// <summary>Restaurante dono do registro (preenchido pelo DbContext ao gravar).</summary>
    public int TenantId { get; private set; }

    /// <summary>Funcionário que publicou (Usuario).</summary>
    public int AutorUsuarioId { get; private set; }

    public string Titulo { get; private set; }

    public string Mensagem { get; private set; }

    /// <summary>Quando foi publicado (UTC).</summary>
    public DateTime PublicadoEm { get; private set; }

    /// <summary>Último dia em que aparece (fuso do RU); nulo = sem prazo.</summary>
    public DateOnly? ExpiraEm { get; private set; }

    public void Atualizar(string titulo, string mensagem, DateOnly? expiraEm)
    {
        if (string.IsNullOrWhiteSpace(titulo))
        {
            throw new DomainException("Informe o título do aviso.");
        }

        if (string.IsNullOrWhiteSpace(mensagem))
        {
            throw new DomainException("Escreva a mensagem do aviso.");
        }

        Titulo = titulo.Trim();
        Mensagem = mensagem.Trim();
        ExpiraEm = expiraEm;
    }

    /// <summary>Ainda aparece no dia <paramref name="hoje"/>?</summary>
    public bool Vigente(DateOnly hoje) => ExpiraEm is null || ExpiraEm >= hoje;
}
