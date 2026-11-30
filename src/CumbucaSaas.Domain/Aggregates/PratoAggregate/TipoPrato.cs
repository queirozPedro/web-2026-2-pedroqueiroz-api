using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.PratoAggregate;

/// <summary>
/// Lugar do prato na refeição. Gravado pelo Id; a ordem em que aparece no cardápio é a de
/// <see cref="Ordem"/>. O Id 1 ("principal") foi retirado: os pratos dele viraram "outros".
/// Um cardápio pode ter mais de um prato do mesmo tipo.
/// </summary>
public sealed class TipoPrato : Enumeration
{
    public static readonly TipoPrato Proteina = new(6, "proteina");
    public static readonly TipoPrato ProteinaVegetariana = new(7, "proteina_vegetariana");
    public static readonly TipoPrato Guarnicao = new(2, "guarnicao");
    public static readonly TipoPrato Salada = new(3, "salada");
    public static readonly TipoPrato Sobremesa = new(4, "sobremesa");
    public static readonly TipoPrato Bebida = new(5, "bebida");
    public static readonly TipoPrato Outros = new(8, "outros");

    /// <summary>Ids na ordem da refeição (para o ORDER BY das consultas).</summary>
    public static readonly int[] Ordem = [6, 7, 2, 3, 4, 5, 8];

    private TipoPrato(int id, string name) : base(id, name)
    {
    }
}
