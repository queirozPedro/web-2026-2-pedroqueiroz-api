using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.Aggregates.EstudanteAggregate;
using CumbucaSaas.Domain.Aggregates.FeedbackAggregate;
using CumbucaSaas.Domain.Aggregates.UsuarioAggregate;
using CumbucaSaas.Domain.SeedWork;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CumbucaSaas.Infrastructure.EntityConfigurations;

/// <summary>Tabelas "Feedbacks" e "Avaliacoes" (avaliações fazem parte do agregado Feedback).</summary>
internal sealed class FeedbackEntityTypeConfiguration : IEntityTypeConfiguration<Feedback>
{
    public void Configure(EntityTypeBuilder<Feedback> builder)
    {
        builder.ToTable("Feedbacks");
        builder.HasKey(f => f.Id);
        builder.Ignore(f => f.DomainEvents);
        builder.PertenceAoTenant();

        builder.Property(f => f.EstudanteId).IsRequired();
        builder.Property(f => f.Data).IsRequired();
        builder.Property(f => f.CategoriaFeedbackId).IsRequired();
        builder.Property(f => f.Comentario).HasMaxLength(Feedback.ComentarioTamanhoMaximo).IsRequired();

        // Estudante e categoria só por chave estrangeira (sem navegação), com Restrict
        // para não apagar feedbacks em cascata.
        builder.HasOne<Estudante>()
            .WithMany()
            .HasForeignKey(f => f.EstudanteId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CategoriaFeedback>()
            .WithMany()
            .HasForeignKey(f => f.CategoriaFeedbackId)
            .OnDelete(DeleteBehavior.Restrict);

        // Refeição avaliada (nula só nos feedbacks de antes dos cardápios). Um feedback por
        // estudante em cada refeição.
        builder.HasOne<CalendarioRefeicao>()
            .WithMany()
            .HasForeignKey(f => f.CalendarioRefeicaoId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(f => new { f.EstudanteId, f.CalendarioRefeicaoId })
            .IsUnique()
            .HasFilter("\"CalendarioRefeicaoId\" IS NOT NULL");

        // Enumeration é gravada pelo Id.
        builder.Property(f => f.Status)
            .HasColumnName("StatusId")
            .HasConversion(s => s.Id, id => Enumeration.FromValue<StatusFeedback>(id))
            .IsRequired();

        builder.OwnsMany(f => f.Avaliacoes, avaliacao =>
        {
            avaliacao.ToTable("Avaliacoes");
            avaliacao.WithOwner().HasForeignKey("FeedbackId");
            avaliacao.HasKey(a => a.Id);
            avaliacao.Ignore(a => a.DomainEvents);

            avaliacao.Property(a => a.Categoria)
                .HasColumnName("CategoriaId")
                .HasConversion(c => c.Id, id => Enumeration.FromValue<CategoriaAvaliacao>(id))
                .IsRequired();
            avaliacao.Property(a => a.Nota).IsRequired();
        });

        // A coleção pública é somente leitura; o EF escreve no campo _avaliacoes.
        builder.Navigation(f => f.Avaliacoes).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Respostas da equipe: parte do agregado; o autor é um Usuario (Restrict).
        builder.OwnsMany(f => f.Respostas, resposta =>
        {
            resposta.ToTable("RespostasFeedback");
            resposta.WithOwner().HasForeignKey("FeedbackId");
            resposta.HasKey(r => r.Id);
            resposta.Ignore(r => r.DomainEvents);

            resposta.Property(r => r.Texto).HasMaxLength(RespostaFeedback.TextoTamanhoMaximo).IsRequired();
            resposta.Property(r => r.CriadaEm).IsRequired();
            resposta.HasOne<Usuario>()
                .WithMany()
                .HasForeignKey(r => r.UsuarioId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Navigation(f => f.Respostas).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
