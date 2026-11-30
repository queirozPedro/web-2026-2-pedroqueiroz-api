using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.FeedbackAggregate;

/// <summary>
/// Critérios que o estudante avalia de 1 a 5 ao avaliar uma refeição. Quais são pedidos
/// depende do assunto do feedback (<see cref="DoAssunto"/>): fila não pergunta o sabor.
/// </summary>
public sealed class CategoriaAvaliacao : Enumeration
{
    public static readonly CategoriaAvaliacao Qualidade = new(1, "qualidade");
    public static readonly CategoriaAvaliacao Sabor = new(2, "sabor");
    public static readonly CategoriaAvaliacao Temperatura = new(3, "temperatura");
    public static readonly CategoriaAvaliacao Variedade = new(4, "variedade");
    public static readonly CategoriaAvaliacao Atendimento = new(5, "atendimento");
    public static readonly CategoriaAvaliacao Limpeza = new(6, "limpeza");
    public static readonly CategoriaAvaliacao Estrutura = new(7, "estrutura");
    public static readonly CategoriaAvaliacao TempoEspera = new(8, "tempo_espera");
    public static readonly CategoriaAvaliacao Organizacao = new(9, "organizacao");
    public static readonly CategoriaAvaliacao CustoBeneficio = new(10, "custo_beneficio");

    /// <summary>Ids das categorias de feedback (assuntos) gravadas pela migration.</summary>
    private static readonly Dictionary<int, CategoriaAvaliacao[]> PorAssunto = new()
    {
        [1] = [Qualidade, Sabor, Temperatura, Variedade],   // Cardápio
        [2] = [TempoEspera, Organizacao, Atendimento],      // Filas e espera
        [3] = [Atendimento, TempoEspera, Organizacao],      // Atendimento
        [4] = [Limpeza, Estrutura],                         // Higiene
        [5] = [Estrutura, Limpeza, Organizacao],            // Estrutura
        [6] = [CustoBeneficio, Qualidade, Variedade]        // Preço
    };

    /// <summary>Os 7 critérios de antes da personalização (assunto sem mapa próprio).</summary>
    private static readonly CategoriaAvaliacao[] Padrao =
        [Qualidade, Sabor, Temperatura, Variedade, Atendimento, Limpeza, Estrutura];

    private CategoriaAvaliacao(int id, string name) : base(id, name)
    {
    }

    /// <summary>Critérios pedidos na avaliação de uma refeição com este assunto, na ordem da tela.</summary>
    public static IReadOnlyList<CategoriaAvaliacao> DoAssunto(int categoriaFeedbackId) =>
        PorAssunto.TryGetValue(categoriaFeedbackId, out var criterios) ? criterios : Padrao;
}
