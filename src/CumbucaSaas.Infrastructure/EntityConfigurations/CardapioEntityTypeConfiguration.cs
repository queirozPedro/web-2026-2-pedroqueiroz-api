using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.Aggregates.CardapioAggregate;
using CumbucaSaas.Domain.Aggregates.PratoAggregate;
using CumbucaSaas.Domain.SeedWork;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CumbucaSaas.Infrastructure.EntityConfigurations;

/// <summary>
/// Tabelas "Cardapios" e "CardapiosPratos": cardápios do restaurante, reutilizados nos dias
/// do calendário, e os pratos de cada um (com a ordem).
/// </summary>
internal sealed class CardapioEntityTypeConfiguration : IEntityTypeConfiguration<Cardapio>
{
    public void Configure(EntityTypeBuilder<Cardapio> builder)
    {
        builder.ToTable("Cardapios");
        builder.HasKey(c => c.Id);
        builder.Ignore(c => c.DomainEvents);
        builder.PertenceAoTenant();

        builder.Property(c => c.Nome).HasMaxLength(Cardapio.NomeTamanhoMaximo).IsRequired();
        builder.Property(c => c.CategoriaNutricional)
            .HasMaxLength(Cardapio.CategoriaNutricionalTamanhoMaximo)
            .IsRequired();

        // Enumeration é gravada pelo Id.
        builder.Property(c => c.Turno)
            .HasColumnName("TurnoId")
            .HasConversion(t => t.Id, id => Enumeration.FromValue<Turno>(id))
            .IsRequired();

        // O nome repetido no mesmo turno é barrado no command (sem diferenciar maiúsculas);
        // o índice garante no banco o caso exato.
        builder.HasIndex(c => new { c.TenantId, c.Turno, c.Nome }).IsUnique();

        // Pratos do cardápio: parte do agregado, ligados ao Prato só pelo Id. Restrict: o
        // prato que está em algum cardápio não pode ser excluído.
        builder.OwnsMany(c => c.Pratos, prato =>
        {
            prato.ToTable("CardapiosPratos");
            prato.WithOwner().HasForeignKey("CardapioId");
            prato.HasKey("CardapioId", nameof(CardapioPrato.PratoId));
            prato.Property(p => p.Ordem).IsRequired();
            prato.HasOne<Prato>()
                .WithMany()
                .HasForeignKey(p => p.PratoId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // A coleção pública é somente leitura; o EF escreve no campo _pratos.
        builder.Navigation(c => c.Pratos).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
