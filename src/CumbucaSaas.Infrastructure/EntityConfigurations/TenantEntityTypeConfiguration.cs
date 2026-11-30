using CumbucaSaas.Domain.Aggregates.TenantAggregate;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CumbucaSaas.Infrastructure.EntityConfigurations;

/// <summary>
/// Tabela "Tenants", com o horário e os preços do almoço e da janta em colunas próprias
/// (AlmocoAbertura, JantaPrecoAluno...) e o primeiro tenant gravado pela migration (HasData).
/// </summary>
internal sealed class TenantEntityTypeConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("Tenants");
        builder.HasKey(t => t.Id);
        builder.Ignore(t => t.DomainEvents);

        builder.Property(t => t.Nome).HasMaxLength(Tenant.NomeTamanhoMaximo).IsRequired();
        builder.Property(t => t.NomeResponsavel).HasMaxLength(Tenant.NomeResponsavelTamanhoMaximo).IsRequired();
        builder.Property(t => t.Endereco).HasMaxLength(Tenant.EnderecoTamanhoMaximo);
        builder.Property(t => t.Cidade).HasMaxLength(Tenant.CidadeTamanhoMaximo).IsRequired();
        builder.Property(t => t.Uf).HasMaxLength(2).IsFixedLength().IsRequired();
        builder.Property(t => t.CorPrincipal).HasMaxLength(7).IsFixedLength().IsRequired();
        builder.Property(t => t.CorSecundaria).HasMaxLength(7).IsFixedLength().IsRequired();
        // Padrão branco: o texto que o app usava antes desta opção (e o que a migration grava).
        builder.Property(t => t.CorTexto).HasMaxLength(7).IsFixedLength().IsRequired()
            .HasDefaultValue(Tenant.CorTextoPadrao);
        builder.Property(t => t.FotoChave).HasMaxLength(Tenant.FotoChaveTamanhoMaximo);

        // O responsável é provisório (o dado real ainda não está disponível). As cores são
        // as do tema original do app.
        builder.HasData(new
        {
            Id = Tenant.PadraoId,
            Nome = "Restaurante Universitário: Ufersa - Campus Pau dos Ferros",
            NomeResponsavel = "Pedro Andrade",
            Cidade = "Pau dos Ferros",
            Uf = "RN",
            CorPrincipal = "#1b4535",
            CorSecundaria = "#c2571e",
            CorTexto = Tenant.CorTextoPadrao
        });

        // Horário e preços do almoço e da janta, em colunas da própria tabela Tenants.
        // Horário provisório (corrigir pela tela Restaurante); preços nulos até serem configurados.
        ConfigurarTurno(builder, t => t.Almoco, "Almoco", new TimeOnly(11, 0), new TimeOnly(13, 30));
        ConfigurarTurno(builder, t => t.Janta, "Janta", new TimeOnly(17, 0), new TimeOnly(19, 0));
    }

    private static void ConfigurarTurno(
        EntityTypeBuilder<Tenant> builder,
        System.Linq.Expressions.Expression<Func<Tenant, TurnoRestaurante?>> navegacao,
        string prefixo,
        TimeOnly abertura,
        TimeOnly fechamento)
    {
        builder.OwnsOne(navegacao, turno =>
        {
            turno.Property(t => t.Abertura).HasColumnName($"{prefixo}Abertura").IsRequired();
            turno.Property(t => t.Fechamento).HasColumnName($"{prefixo}Fechamento").IsRequired();
            turno.Property(t => t.PrecoAluno).HasColumnName($"{prefixo}PrecoAluno").HasPrecision(10, 2);
            turno.Property(t => t.PrecoVisitante).HasColumnName($"{prefixo}PrecoVisitante").HasPrecision(10, 2);

            turno.HasData(new
            {
                TenantId = Tenant.PadraoId,
                Abertura = abertura,
                Fechamento = fechamento
            });
        });
        builder.Navigation(navegacao).IsRequired();
    }
}
