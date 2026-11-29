using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.PratoAggregate;

/// <summary>
/// Prato do restaurante ("Arroz branco", "Frango assado"...), cadastrado uma vez e usado
/// em quantos cardápios quiser. Guarda os alergênicos que contém.
/// </summary>
public class Prato : AggregateRoot, IPertenceAoTenant
{
    public const int NomeTamanhoMaximo = 100;
    public const int DescricaoTamanhoMaximo = 300;

    private readonly List<PratoAlergeno> _alergenos = [];

    // Usado pelo EF Core.
    private Prato()
    {
        Nome = null!;
        Tipo = null!;
    }

    public Prato(string nome, TipoPrato tipo, string? descricao, IEnumerable<int> alergenoIds)
    {
        Nome = null!;
        Tipo = null!;
        Atualizar(nome, tipo, descricao, alergenoIds);
    }

    /// <summary>Restaurante dono do registro (preenchido pelo DbContext ao gravar).</summary>
    public int TenantId { get; private set; }

    /// <summary>Único por restaurante (sem diferenciar maiúsculas).</summary>
    public string Nome { get; private set; }

    public TipoPrato Tipo { get; private set; }

    /// <summary>Opcional: modo de preparo, ingredientes principais...</summary>
    public string? Descricao { get; private set; }

    public IReadOnlyCollection<PratoAlergeno> Alergenos => _alergenos.AsReadOnly();

    public void Atualizar(string nome, TipoPrato tipo, string? descricao, IEnumerable<int> alergenoIds)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            throw new DomainException("Informe o nome do prato.");
        }

        Nome = NormalizarNome(nome);
        Tipo = tipo ?? throw new DomainException("Informe o tipo do prato.");
        Descricao = string.IsNullOrWhiteSpace(descricao) ? null : descricao.Trim();

        // A lista é atualizada no lugar: sai o que não veio, entra o que é novo.
        var novos = alergenoIds.Distinct().ToHashSet();
        _alergenos.RemoveAll(a => !novos.Contains(a.AlergenoId));
        foreach (var id in novos.Where(id => _alergenos.All(a => a.AlergenoId != id)))
        {
            _alergenos.Add(new PratoAlergeno(id));
        }
    }

    /// <summary>Sem espaços nas pontas nem espaços repetidos (também usado para checar nome repetido).</summary>
    public static string NormalizarNome(string nome) =>
        string.Join(' ', (nome ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}

/// <summary>Alergênico de um prato (tabela "PratosAlergenos", parte do agregado Prato).</summary>
public class PratoAlergeno
{
    // Usado pelo EF Core.
    private PratoAlergeno()
    {
    }

    public PratoAlergeno(int alergenoId)
    {
        AlergenoId = alergenoId;
    }

    public int AlergenoId { get; private set; }
}
