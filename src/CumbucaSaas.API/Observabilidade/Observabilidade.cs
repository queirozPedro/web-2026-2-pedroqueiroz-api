using System.Security.Claims;
using System.Text.Json;
using CumbucaSaas.API.Assistente;
using CumbucaSaas.API.Autenticacao;
using CumbucaSaas.API.PerfilUsuario;
using CumbucaSaas.API.TempoReal;
using CumbucaSaas.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace CumbucaSaas.API.Observabilidade;

/// <summary>Configuração dos logs, da rota de saúde e dos eventos de autenticação.</summary>
public static class ObservabilidadeExtensions
{
    /// <summary>Rota de saúde, aberta (sem token), dentro de /api para passar pelo API Gateway.</summary>
    public const string RotaSaude = "/api/saude";

    /// <summary>
    /// Formato do log:
    /// - Visual Studio (Development): uma linha legível por evento, com hora local.
    /// - Lambda (demais ambientes): um JSON por linha, com o escopo (CorrelationId, UsuarioId,
    ///   TenantId, Comando...). O CloudWatch Logs Insights lê esses campos direto.
    /// Os níveis por categoria ficam no appsettings (seção Logging).
    /// </summary>
    public static WebApplicationBuilder ConfigurarLogs(this WebApplicationBuilder builder)
    {
        builder.Logging.ClearProviders();

        if (builder.Environment.IsDevelopment())
        {
            builder.Logging.AddSimpleConsole(opcoes =>
            {
                opcoes.SingleLine = true;
                opcoes.IncludeScopes = false;
                opcoes.TimestampFormat = "HH:mm:ss ";
            });
            builder.Logging.AddDebug();
        }
        else
        {
            builder.Logging.AddJsonConsole(opcoes =>
            {
                opcoes.IncludeScopes = true;
                opcoes.UseUtcTimestamp = true;
                opcoes.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
                opcoes.JsonWriterOptions = new JsonWriterOptions { Indented = false };
            });
        }

        return builder;
    }

    /// <summary>
    /// Eventos do JWT: token recusado (assinatura, emissor, audiência), token vencido e acesso
    /// negado (403) passam a aparecer no log com o motivo. Sem isso, um 401/403 não diz por quê.
    /// </summary>
    public static JwtBearerEvents EventosJwt() => new()
    {
        OnAuthenticationFailed = contexto =>
        {
            var logger = Logger(contexto.HttpContext);
            if (contexto.Exception is SecurityTokenExpiredException expirado)
            {
                // Normal: o front renova o token e repete. Information para não virar alarme.
                logger.LogInformation(
                    EventosLog.TokenExpirado,
                    "Token vencido em {VenceuEm:o} ({Caminho}); o front deve renovar.",
                    expirado.Expires, contexto.Request.Path.Value);
            }
            else
            {
                // Emissor ou audiência errados, assinatura inválida, User Pool trocado...
                logger.LogWarning(
                    EventosLog.TokenRecusado,
                    "Token recusado em {Caminho}: {TipoErro} - {Motivo}",
                    contexto.Request.Path.Value, contexto.Exception.GetType().Name, contexto.Exception.Message);
            }

            return Task.CompletedTask;
        },
        OnForbidden = contexto =>
        {
            var usuario = contexto.Principal ?? contexto.HttpContext.User;
            Logger(contexto.HttpContext).LogWarning(
                EventosLog.AcessoNegado,
                "Acesso negado (403) a {Metodo} {Caminho}: usuário {UsuarioId}, perfil {Perfil}, cadastro completo {CadastroCompleto}, motivo sem acesso {MotivoSemAcesso}.",
                contexto.Request.Method,
                contexto.Request.Path.Value,
                usuario.FindFirst(Perfis.ClaimUsuarioId)?.Value,
                usuario.FindFirst(ClaimTypes.Role)?.Value ?? "nenhum",
                usuario.FindFirst(Perfis.ClaimCadastroCompleto)?.Value,
                usuario.FindFirst(Perfis.ClaimMotivoSemAcesso)?.Value);
            return Task.CompletedTask;
        }
    };

    /// <summary>
    /// GET /api/saude: confere se a API alcança o PostgreSQL. Responde 200 "Healthy" ou 503
    /// "Unhealthy" (com o problema no log, EventId 9010). Útil para um alarme ou para testar o
    /// deploy sem login.
    /// </summary>
    public static IServiceCollection AdicionarSaude(this IServiceCollection services)
    {
        services.AddHealthChecks().AddCheck<BancoHealthCheck>("postgres", tags: ["banco"]);
        return services;
    }

    /// <summary>
    /// Uma linha na inicialização com o que está ligado e avisos do que falta configurar. No
    /// Lambda aparece a cada cold start, o que também ajuda a contar quantos acontecem.
    /// </summary>
    public static void RegistrarInicio(this WebApplication app)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("CumbucaSaas.Inicio");
        var config = app.Configuration;
        var funcaoLambda = Environment.GetEnvironmentVariable("AWS_LAMBDA_FUNCTION_NAME");
        var webSocket = app.Services.GetRequiredService<IOptions<TempoRealOptions>>().Value.WebSocketUrl;
        var perfil = app.Services.GetRequiredService<IOptions<PerfilOptions>>().Value;
        var origens = config.GetSection("Cors:Origens").Get<string[]>() ?? [];

        var gemini = app.Services.GetRequiredService<IOptions<GeminiOptions>>().Value;

        logger.LogInformation(
            EventosLog.ApiIniciada,
            "API iniciada: ambiente {Ambiente}, Lambda {FuncaoLambda}, WebSocket {WebSocket}, assistente {Assistente}, origens do CORS {OrigensCors}.",
            app.Environment.EnvironmentName,
            funcaoLambda ?? "não (local)",
            string.IsNullOrWhiteSpace(webSocket) ? "desligado" : "ligado",
            gemini.Configurado ? $"ligado ({gemini.Modelo})" : "desligado",
            origens.Length == 0 ? "nenhuma" : string.Join(", ", origens));

        void Faltando(string chave, string efeito) =>
            logger.LogWarning(EventosLog.ConfiguracaoIncompleta, "Configuração {Chave} vazia: {Efeito}", chave, efeito);

        if (string.IsNullOrWhiteSpace(config.GetConnectionString(DependencyInjection.ConnectionStringName)))
        {
            Faltando($"ConnectionStrings:{DependencyInjection.ConnectionStringName}", "nenhuma rota com banco vai funcionar.");
        }

        if (origens.Length == 0)
        {
            Faltando("Cors:Origens", "o navegador vai bloquear as chamadas do front.");
        }

        if (string.IsNullOrWhiteSpace(webSocket) && !app.Environment.IsDevelopment())
        {
            Faltando("TempoReal:WebSocketUrl", "os fronts não recebem as atualizações em tempo real.");
        }

        if (gemini.Configurado && !app.Services.GetRequiredService<IOptions<ChatOptions>>().Value.Configurado)
        {
            Faltando("Chat:Tabela", "o chat funciona, mas a conversa não é guardada (some ao recarregar a página).");
        }

        if (!gemini.Configurado)
        {
            Faltando("Gemini:ApiKey", "o chat do funcionário responde que o assistente não está configurado.");
        }

        if (string.IsNullOrWhiteSpace(perfil.Bucket) || string.IsNullOrWhiteSpace(perfil.Tabela))
        {
            Faltando("Perfil:Bucket/Perfil:Tabela", "Meu perfil e as fotos vão falhar.");
        }
    }

    private static ILogger Logger(HttpContext contexto) =>
        contexto.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("CumbucaSaas.Autenticacao");
}

/// <summary>Abre uma conexão e roda SELECT 1 (até 5 s). Falha vira 503 na rota de saúde.</summary>
internal sealed class BancoHealthCheck(IConfiguration configuracao, ILogger<BancoHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limite.CancelAfter(TimeSpan.FromSeconds(5));

            await using var conexao = new NpgsqlConnection(
                configuracao.GetConnectionString(DependencyInjection.ConnectionStringName));
            await conexao.OpenAsync(limite.Token);
            await using var comando = new NpgsqlCommand("SELECT 1", conexao);
            await comando.ExecuteScalarAsync(limite.Token);
            return HealthCheckResult.Healthy("PostgreSQL respondendo.");
        }
        catch (Exception erro)
        {
            logger.LogWarning(
                EventosLog.SaudeComProblema,
                erro,
                "Rota de saúde: o PostgreSQL não respondeu ({TipoErro}). Confira o RDS, a rede da Lambda e a connection string.",
                erro.GetType().Name);
            return HealthCheckResult.Unhealthy("PostgreSQL indisponível.");
        }
    }
}
