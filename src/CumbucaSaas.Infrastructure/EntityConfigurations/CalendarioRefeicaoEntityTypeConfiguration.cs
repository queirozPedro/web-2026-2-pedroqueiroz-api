using CumbucaSaas.Domain.Aggregates.CalendarioAggregate;
using CumbucaSaas.Domain.Aggregates.CardapioAggregate;
using CumbucaSaas.Domain.SeedWork;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CumbucaSaas.Infrastructure.EntityConfigurations;

/// <summary>
/// Tabelas "CalendarioRefeicoes", "Producoes" e "FechamentosCaixa": produção e caixa fazem
/// parte do agregado (1 para 1 com o turno). O cardápio é outro agregado (CardapioId).
/// </summary>
internal sealed class CalendarioRefeicaoEntityTypeConfiguration : IEntityTypeConfiguration<CalendarioRefeicao>
{
    public void Configure(EntityTypeBuilder<CalendarioRefeicao> builder)
    {
        builder.ToTable("CalendarioRefeicoes");
        builder.HasKey(c => c.Id);
        builder.Ignore(c => c.DomainEvents);
        builder.PertenceAoTenant();

        builder.Property(c => c.Data).IsRequired();
        builder.Property(c => c.Abertura).IsRequired();
        builder.Property(c => c.Fechamento).IsRequired();
        builder.Property(c => c.Observacoes).HasMaxLength(CalendarioRefeicao.ObservacoesTamanhoMaximo);

        // Enumeration é gravada pelo Id.
        builder.Property(c => c.Turno)
            .HasColumnName("TurnoId")
            .HasConversion(t => t.Id, id => Enumeration.FromValue<Turno>(id))
            .IsRequired();

        // Um único almoço e uma única janta por data em cada tenant.
        builder.HasIndex(c => new { c.TenantId, c.Data, c.Turno }).IsUnique();

        // Cardápio atribuído ao dia (agregado próprio, ligado só pelo Id).
        builder.HasOne<Cardapio>()
            .WithMany()
            .HasForeignKey(c => c.CardapioId)
            .OnDelete(DeleteBehavior.Restrict);

        // Tabela própria, com a chave primária igual à chave estrangeira (1 para 1).
        builder.OwnsOne(c => c.Producao, producao =>
        {
            producao.ToTable("Producoes");
            producao.WithOwner().HasForeignKey("CalendarioRefeicaoId");

            producao.Property(p => p.QuantidadeProduzida).IsRequired();
            producao.Property(p => p.QuilosProduzidos).HasPrecision(8, 2);
            producao.Property(p => p.QuilosSobra).HasPrecision(8, 2);
            producao.Property(p => p.PessoasAtendidas);
            producao.Property(p => p.Observacoes).HasMaxLength(Producao.ObservacoesTamanhoMaximo);
        });

        // "Pagamentos/Caixa" da especificação.
        builder.OwnsOne(c => c.FechamentoCaixa, caixa =>
        {
            caixa.ToTable("FechamentosCaixa");
            caixa.WithOwner().HasForeignKey("CalendarioRefeicaoId");

            caixa.Property(f => f.ValorDinheiro).HasPrecision(10, 2).IsRequired();
            caixa.Property(f => f.ValorPix).HasPrecision(10, 2).IsRequired();
            caixa.Ignore(f => f.ValorTotal);
        });

        // Calculada a partir de Producao e FechamentoCaixa.
        builder.Ignore(c => c.PossuiMovimento);
    }
}
