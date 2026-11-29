using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.PratoAggregate;

/// <summary>
/// Alergênico que um prato pode conter (Glúten, Lactose...). Tabela de referência global,
/// com os valores gravados pela migration; o prato guarda só os Ids.
/// </summary>
public class Alergeno : Entity
{
    public const int NomeTamanhoMaximo = 40;

    // Usado pelo EF Core.
    private Alergeno()
    {
        Nome = null!;
    }

    public string Nome { get; private set; }
}
