using CumbucaSaas.Domain.Aggregates.PratoAggregate;
using CumbucaSaas.Domain.SeedWork;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CumbucaSaas.Infrastructure.EntityConfigurations;

/// <summary>Tabelas "Pratos" e "PratosAlergenos" (os alergênicos fazem parte do agregado Prato).</summary>
internal sealed class PratoEntityTypeConfiguration : IEntityTypeConfiguration<Prato>
{
    public void Configure(EntityTypeBuilder<Prato> builder)
    {
        builder.ToTable("Pratos");
        builder.HasKey(p => p.Id);
        builder.Ignore(p => p.DomainEvents);
        builder.PertenceAoTenant();

        builder.Property(p => p.Nome).HasMaxLength(Prato.NomeTamanhoMaximo).IsRequired();
        builder.Property(p => p.Descricao).HasMaxLength(Prato.DescricaoTamanhoMaximo);

        // Enumeration é gravada pelo Id.
        builder.Property(p => p.Tipo)
            .HasColumnName("TipoId")
            .HasConversion(t => t.Id, id => Enumeration.FromValue<TipoPrato>(id))
            .IsRequired();

        // Nome repetido é barrado no command (sem diferenciar maiúsculas); o índice garante o caso exato.
        builder.HasIndex(p => new { p.TenantId, p.Nome }).IsUnique();

        builder.OwnsMany(p => p.Alergenos, alergeno =>
        {
            alergeno.ToTable("PratosAlergenos");
            alergeno.WithOwner().HasForeignKey("PratoId");
            alergeno.HasKey("PratoId", nameof(PratoAlergeno.AlergenoId));
            alergeno.HasOne<Alergeno>()
                .WithMany()
                .HasForeignKey(a => a.AlergenoId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // A coleção pública é somente leitura; o EF escreve no campo _alergenos.
        builder.Navigation(p => p.Alergenos).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

/// <summary>Tabela "Alergenos", global e já preenchida pela migration (HasData).</summary>
internal sealed class AlergenoEntityTypeConfiguration : IEntityTypeConfiguration<Alergeno>
{
    public void Configure(EntityTypeBuilder<Alergeno> builder)
    {
        builder.ToTable("Alergenos");
        builder.HasKey(a => a.Id);
        builder.Ignore(a => a.DomainEvents);

        builder.Property(a => a.Nome).HasMaxLength(Alergeno.NomeTamanhoMaximo).IsRequired();
        builder.HasIndex(a => a.Nome).IsUnique();

        // Os principais alergênicos da rotulagem (RDC 26/2015 da Anvisa), agrupados.
        builder.HasData(
            new { Id = 1, Nome = "Glúten" },
            new { Id = 2, Nome = "Lactose" },
            new { Id = 3, Nome = "Leite" },
            new { Id = 4, Nome = "Ovo" },
            new { Id = 5, Nome = "Soja" },
            new { Id = 6, Nome = "Amendoim" },
            new { Id = 7, Nome = "Castanhas" },
            new { Id = 8, Nome = "Peixe" },
            new { Id = 9, Nome = "Crustáceos" });
    }
}
