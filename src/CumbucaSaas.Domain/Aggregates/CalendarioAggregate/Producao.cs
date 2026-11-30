using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.CalendarioAggregate;

/// <summary>
/// O que a cozinha registra de um turno (tela "Registro diário"); só existe dentro de um
/// CalendarioRefeicao. Refeições produzidas são obrigatórias; quilos produzidos, quilos de
/// sobra e pessoas que comeram são opcionais. O servido do dashboard é a contagem dos
/// registros de consumo; sem consumo registrado, vale <see cref="PessoasAtendidas"/>.
/// </summary>
public class Producao
{
    public const int ObservacoesTamanhoMaximo = 500;

    /// <summary>Limite de sanidade para os quilos (evita erro de digitação, como 15000 no lugar de 150).</summary>
    public const decimal QuilosMaximo = 10_000m;

    // Usado pelo EF Core.
    private Producao()
    {
    }

    internal Producao(
        int quantidadeProduzida,
        decimal? quilosProduzidos,
        decimal? quilosSobra,
        int? pessoasAtendidas,
        string? observacoes)
    {
        Atualizar(quantidadeProduzida, quilosProduzidos, quilosSobra, pessoasAtendidas, observacoes);
    }

    /// <summary>Número de refeições preparadas para o turno.</summary>
    public int QuantidadeProduzida { get; private set; }

    /// <summary>Quilos de comida feitos no turno (opcional).</summary>
    public decimal? QuilosProduzidos { get; private set; }

    /// <summary>Quilos que sobraram no fim do turno (opcional; não passa do produzido).</summary>
    public decimal? QuilosSobra { get; private set; }

    /// <summary>Pessoas que comeram, contadas pela equipe (opcional).</summary>
    public int? PessoasAtendidas { get; private set; }

    public string? Observacoes { get; private set; }

    internal void Atualizar(
        int quantidadeProduzida,
        decimal? quilosProduzidos,
        decimal? quilosSobra,
        int? pessoasAtendidas,
        string? observacoes)
    {
        if (quantidadeProduzida < 0)
        {
            throw new DomainException("A quantidade produzida não pode ser negativa.");
        }

        if (quilosProduzidos is < 0 or > QuilosMaximo || quilosSobra is < 0 or > QuilosMaximo)
        {
            throw new DomainException($"Os quilos precisam estar entre 0 e {QuilosMaximo:N0}.");
        }

        if (quilosProduzidos is not null && quilosSobra > quilosProduzidos)
        {
            throw new DomainException("A sobra não pode passar do que foi produzido.");
        }

        if (pessoasAtendidas < 0)
        {
            throw new DomainException("O número de pessoas não pode ser negativo.");
        }

        QuantidadeProduzida = quantidadeProduzida;
        QuilosProduzidos = quilosProduzidos is null ? null : decimal.Round(quilosProduzidos.Value, 2);
        QuilosSobra = quilosSobra is null ? null : decimal.Round(quilosSobra.Value, 2);
        PessoasAtendidas = pessoasAtendidas;
        Observacoes = string.IsNullOrWhiteSpace(observacoes) ? null : observacoes.Trim();
    }
}
