using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.FeedbackAggregate;

/// <summary>
/// Resposta de um funcionário a um feedback; o estudante a vê em "Meus feedbacks". Só existe
/// dentro de um Feedback (tabela "RespostasFeedback").
/// </summary>
public class RespostaFeedback : Entity
{
    public const int TextoTamanhoMaximo = 1000;

    // Usado pelo EF Core.
    private RespostaFeedback()
    {
        Texto = null!;
    }

    internal RespostaFeedback(int usuarioId, string texto, DateTime criadaEmUtc)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            throw new DomainException("Escreva a resposta.");
        }

        if (texto.Trim().Length > TextoTamanhoMaximo)
        {
            throw new DomainException($"A resposta tem no máximo {TextoTamanhoMaximo} caracteres.");
        }

        UsuarioId = usuarioId;
        Texto = texto.Trim();
        CriadaEm = criadaEmUtc;
    }

    /// <summary>Funcionário que respondeu (Usuario).</summary>
    public int UsuarioId { get; private set; }

    public string Texto { get; private set; }

    /// <summary>Quando foi respondida (UTC).</summary>
    public DateTime CriadaEm { get; private set; }
}
