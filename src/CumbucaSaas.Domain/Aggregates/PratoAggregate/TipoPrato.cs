using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.PratoAggregate;

/// <summary>Lugar do prato na refeição; também é a ordem em que aparece no cardápio.</summary>
public sealed class TipoPrato : Enumeration
{
    public static readonly TipoPrato Principal = new(1, "principal");
    public static readonly TipoPrato Guarnicao = new(2, "guarnicao");
    public static readonly TipoPrato Salada = new(3, "salada");
    public static readonly TipoPrato Sobremesa = new(4, "sobremesa");
    public static readonly TipoPrato Bebida = new(5, "bebida");

    private TipoPrato(int id, string name) : base(id, name)
    {
    }
}
