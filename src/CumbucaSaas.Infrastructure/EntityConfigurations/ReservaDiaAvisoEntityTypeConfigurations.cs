using CumbucaSaas.Domain.Aggregates.AvisoAggregate;
using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.Aggregates.DiaSemFuncionamentoAggregate;
using CumbucaSaas.Domain.Aggregates.EstudanteAggregate;
using CumbucaSaas.Domain.Aggregates.ReservaAggregate;
using CumbucaSaas.Domain.Aggregates.UsuarioAggregate;
using CumbucaSaas.Domain.SeedWork;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CumbucaSaas.Infrastructure.EntityConfigurations;

/// <summary>Tabela "Reservas": um estudante em cada refeição (índice único).</summary>
internal sealed class ReservaEntityTypeConfiguration : IEntityTypeConfiguration<Reserva>
{
    public void Configure(EntityTypeBuilder<Reserva> builder)
    {
        builder.ToTable("Reservas");
        builder.HasKey(r => r.Id);
        builder.Ignore(r => r.DomainEvents);
        builder.PertenceAoTenant();

        builder.Property(r => r.CriadaEm).IsRequired();

        builder.HasOne<Estudante>()
            .WithMany()
            .HasForeignKey(r => r.EstudanteId)
            .OnDelete(DeleteBehavior.Restrict);

        // Restrict: o command que tira a refeição do calendário apaga as reservas antes.
        builder.HasOne<CalendarioRefeicao>()
            .WithMany()
            .HasForeignKey(r => r.CalendarioRefeicaoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => new { r.EstudanteId, r.CalendarioRefeicaoId }).IsUnique();
    }
}

/// <summary>Tabela "DiasSemFuncionamento". Turno nulo = o dia inteiro.</summary>
internal sealed class DiaSemFuncionamentoEntityTypeConfiguration : IEntityTypeConfiguration<DiaSemFuncionamento>
{
    public void Configure(EntityTypeBuilder<DiaSemFuncionamento> builder)
    {
        builder.ToTable("DiasSemFuncionamento");
        builder.HasKey(d => d.Id);
        builder.Ignore(d => d.DomainEvents);
        builder.PertenceAoTenant();

        builder.Property(d => d.Data).IsRequired();
        builder.Property(d => d.Motivo).HasMaxLength(DiaSemFuncionamento.MotivoTamanhoMaximo).IsRequired();

        // Enumeration gravada pelo Id; o EF não chama o conversor para nulo (coluna opcional).
        builder.Property(d => d.Turno)
            .HasColumnName("TurnoId")
            .HasConversion(t => t!.Id, id => Enumeration.FromValue<Turno>(id));

        // Repetições com o dia inteiro (turno nulo) são barradas no command.
        builder.HasIndex(d => new { d.TenantId, d.Data, d.Turno }).IsUnique();
    }
}

/// <summary>Tabela "Avisos".</summary>
internal sealed class AvisoEntityTypeConfiguration : IEntityTypeConfiguration<Aviso>
{
    public void Configure(EntityTypeBuilder<Aviso> builder)
    {
        builder.ToTable("Avisos");
        builder.HasKey(a => a.Id);
        builder.Ignore(a => a.DomainEvents);
        builder.PertenceAoTenant();

        builder.Property(a => a.Titulo).HasMaxLength(Aviso.TituloTamanhoMaximo).IsRequired();
        builder.Property(a => a.Mensagem).HasMaxLength(Aviso.MensagemTamanhoMaximo).IsRequired();
        builder.Property(a => a.PublicadoEm).IsRequired();

        builder.HasOne<Usuario>()
            .WithMany()
            .HasForeignKey(a => a.AutorUsuarioId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
