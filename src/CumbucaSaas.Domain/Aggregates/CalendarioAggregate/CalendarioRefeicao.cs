using CumbucaSaas.Domain.Aggregates.CardapioAggregate;
using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.CalendarioAggregate;

/// <summary>
/// Um dia do calendário do restaurante num turno (almoço ou janta), com o horário e o
/// cardápio atribuído. O calendário do restaurante é o conjunto destes registros do tenant.
/// É a âncora do RU: produção, consumo, caixa e feedbacks de uma refeição se ligam a ele.
/// </summary>
public class CalendarioRefeicao : AggregateRoot, IPertenceAoTenant
{
    public const int ObservacoesTamanhoMaximo = 500;

    // Usado pelo EF Core.
    private CalendarioRefeicao()
    {
        Turno = null!;
    }

    public CalendarioRefeicao(DateOnly data, Turno turno, TimeOnly abertura, TimeOnly fechamento, string? observacoes)
    {
        Turno = null!;
        Atualizar(data, turno, abertura, fechamento, observacoes);
    }

    /// <summary>Restaurante dono do registro (preenchido pelo DbContext ao gravar).</summary>
    public int TenantId { get; private set; }

    public DateOnly Data { get; private set; }

    public Turno Turno { get; private set; }

    public TimeOnly Abertura { get; private set; }

    public TimeOnly Fechamento { get; private set; }

    public string? Observacoes { get; private set; }

    /// <summary>Cardápio atribuído (outro agregado). Nulo só nos turnos antigos, de antes dos cardápios.</summary>
    public int? CardapioId { get; private set; }

    /// <summary>
    /// Atribuição no calendário: cria o dia/turno com o cardápio e o horário do restaurante.
    /// </summary>
    public static CalendarioRefeicao ComCardapio(DateOnly data, Cardapio cardapio, TimeOnly abertura, TimeOnly fechamento)
    {
        var calendario = new CalendarioRefeicao(data, cardapio.Turno, abertura, fechamento, null);
        calendario.AtribuirCardapio(cardapio);
        return calendario;
    }

    /// <summary>Nulo até o funcionário registrar a produção do turno.</summary>
    public Producao? Producao { get; private set; }

    /// <summary>Nulo até o funcionário fechar o caixa do turno.</summary>
    public FechamentoCaixa? FechamentoCaixa { get; private set; }

    /// <summary>
    /// Turno com produção ou caixa já registrados não pode ser removido (perderia o histórico).
    /// Os consumos são outro agregado e são checados no command de remoção.
    /// </summary>
    public bool PossuiMovimento => Producao is not null || FechamentoCaixa is not null;

    public void Atualizar(DateOnly data, Turno turno, TimeOnly abertura, TimeOnly fechamento, string? observacoes)
    {
        if (fechamento <= abertura)
        {
            throw new DomainException("O fechamento do turno deve ser depois da abertura.");
        }

        Data = data;
        Turno = turno;
        Abertura = abertura;
        Fechamento = fechamento;
        Observacoes = string.IsNullOrWhiteSpace(observacoes) ? null : observacoes.Trim();
    }

    /// <summary>
    /// Troca o cardápio do turno. O cardápio precisa ser do mesmo turno. Se a refeição já
    /// teve consumo ou feedback, o command barra antes (outros agregados).
    /// </summary>
    public void AtribuirCardapio(Cardapio cardapio)
    {
        if (cardapio.Turno.Id != Turno.Id)
        {
            throw new DomainException($"O cardápio \"{cardapio.Nome}\" é de {cardapio.Turno} e não pode ir para o {Turno}.");
        }

        CardapioId = cardapio.Id;
    }

    /// <summary>Novo horário (quando o restaurante muda o horário do turno, para os dias futuros).</summary>
    public void AjustarHorario(TimeOnly abertura, TimeOnly fechamento)
    {
        if (fechamento <= abertura)
        {
            throw new DomainException("O fechamento do turno deve ser depois da abertura.");
        }

        Abertura = abertura;
        Fechamento = fechamento;
    }

    /// <summary>Cria o registro de produção do turno ou corrige o atual.</summary>
    public void RegistrarProducao(
        int quantidadeProduzida,
        decimal? quilosProduzidos,
        decimal? quilosSobra,
        int? pessoasAtendidas,
        string? observacoes)
    {
        if (Producao is null)
        {
            Producao = new Producao(quantidadeProduzida, quilosProduzidos, quilosSobra, pessoasAtendidas, observacoes);
        }
        else
        {
            Producao.Atualizar(quantidadeProduzida, quilosProduzidos, quilosSobra, pessoasAtendidas, observacoes);
        }
    }

    /// <summary>
    /// Registra (ou corrige) os valores contados no fechamento do caixa. Exige o cardápio
    /// atribuído: sem ele o turno não foi servido.
    /// </summary>
    public void FecharCaixa(decimal valorDinheiro, decimal valorPix)
    {
        if (CardapioId is null)
        {
            throw new DomainException("Atribua o cardápio do turno no calendário antes de fechar o caixa.");
        }

        if (FechamentoCaixa is null)
        {
            FechamentoCaixa = new FechamentoCaixa(valorDinheiro, valorPix);
        }
        else
        {
            FechamentoCaixa.Atualizar(valorDinheiro, valorPix);
        }
    }
}
