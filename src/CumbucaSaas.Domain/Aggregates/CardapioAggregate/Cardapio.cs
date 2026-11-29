using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.CardapioAggregate;

/// <summary>
/// Cardápio do restaurante, de almoço ou de janta, criado à parte e reutilizado: o
/// calendário atribui o mesmo cardápio a quantos dias quiser (CalendarioRefeicao.CardapioId).
/// É uma lista de pratos (agregado Prato, ligado pelo Id). Não tem preço: os preços são do
/// restaurante, por turno.
/// </summary>
public class Cardapio : AggregateRoot, IPertenceAoTenant
{
    public const int NomeTamanhoMaximo = 100;
    public const int CategoriaNutricionalTamanhoMaximo = 60;
    public const int PratosMaximo = 20;

    private readonly List<CardapioPrato> _pratos = [];

    // Usado pelo EF Core.
    private Cardapio()
    {
        Nome = null!;
        Turno = null!;
        CategoriaNutricional = null!;
    }

    public Cardapio(string nome, Turno turno, IReadOnlyList<int> pratoIds, string categoriaNutricional)
    {
        Nome = null!;
        CategoriaNutricional = null!;
        Turno = turno ?? throw new DomainException("Informe se o cardápio é de almoço ou de janta.");
        Atualizar(nome, pratoIds, categoriaNutricional);
    }

    /// <summary>Restaurante dono do registro (preenchido pelo DbContext ao gravar).</summary>
    public int TenantId { get; private set; }

    /// <summary>Ex.: "Frango assado com legumes". Único por restaurante e turno.</summary>
    public string Nome { get; private set; }

    /// <summary>Almoço ou janta; não muda depois de criado.</summary>
    public Turno Turno { get; private set; }

    /// <summary>Pratos na ordem em que aparecem (tabela "CardapiosPratos").</summary>
    public IReadOnlyCollection<CardapioPrato> Pratos => _pratos.AsReadOnly();

    /// <summary>Ex.: "Tradicional", "Vegetariano".</summary>
    public string CategoriaNutricional { get; private set; }

    /// <summary>
    /// Altera nome, pratos e categoria (vale para todos os dias em que está no calendário).
    /// Os pratos ficam na ordem recebida.
    /// </summary>
    public void Atualizar(string nome, IReadOnlyList<int> pratoIds, string categoriaNutricional)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            throw new DomainException("Informe o nome do cardápio.");
        }

        if (pratoIds is null || pratoIds.Count == 0)
        {
            throw new DomainException("Escolha os pratos do cardápio.");
        }

        if (pratoIds.Count > PratosMaximo)
        {
            throw new DomainException($"Um cardápio tem no máximo {PratosMaximo} pratos.");
        }

        if (pratoIds.Distinct().Count() != pratoIds.Count)
        {
            throw new DomainException("O mesmo prato aparece mais de uma vez no cardápio.");
        }

        if (string.IsNullOrWhiteSpace(categoriaNutricional))
        {
            throw new DomainException("Informe a categoria nutricional do cardápio.");
        }

        Nome = NormalizarNome(nome);
        CategoriaNutricional = categoriaNutricional.Trim();

        // Atualiza no lugar: sai o que não veio, os que ficam ganham a ordem nova.
        _pratos.RemoveAll(p => !pratoIds.Contains(p.PratoId));
        for (var ordem = 0; ordem < pratoIds.Count; ordem++)
        {
            var existente = _pratos.FirstOrDefault(p => p.PratoId == pratoIds[ordem]);
            if (existente is null)
            {
                _pratos.Add(new CardapioPrato(pratoIds[ordem], ordem));
            }
            else
            {
                existente.Ordenar(ordem);
            }
        }
    }

    /// <summary>Sem espaços nas pontas nem espaços repetidos (também usado para checar nome repetido).</summary>
    public static string NormalizarNome(string nome) =>
        string.Join(' ', (nome ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}

/// <summary>Prato de um cardápio, com a posição dele na lista (parte do agregado Cardapio).</summary>
public class CardapioPrato
{
    // Usado pelo EF Core.
    private CardapioPrato()
    {
    }

    public CardapioPrato(int pratoId, int ordem)
    {
        PratoId = pratoId;
        Ordem = ordem;
    }

    public int PratoId { get; private set; }

    /// <summary>Posição no cardápio (0 = primeiro).</summary>
    public int Ordem { get; private set; }

    internal void Ordenar(int ordem) => Ordem = ordem;
}
