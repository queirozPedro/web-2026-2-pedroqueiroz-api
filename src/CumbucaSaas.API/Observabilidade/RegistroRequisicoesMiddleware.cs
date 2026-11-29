using System.Diagnostics;
using System.Security.Claims;
using CumbucaSaas.API.Autenticacao;
using CumbucaSaas.Domain.SeedWork;
using CumbucaSaas.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CumbucaSaas.API.Observabilidade;

/// <summary>
/// Primeiro passo do pipeline. Para cada requisição:
/// <list type="number">
/// <item>Define o <b>id de correlação</b> (o do cabeçalho <c>X-Correlation-Id</c>, o do API
/// Gateway ou um novo), devolve no mesmo cabeçalho e o põe no escopo de todos os logs da
/// requisição. Com ele dá para juntar no CloudWatch tudo o que aconteceu num pedido.</item>
/// <item>Registra o fim com status, duração e rota: Information no sucesso, Warning nos
/// erros do cliente (4xx) e nas requisições lentas, Error nos 5xx.</item>
/// <item>Captura o que escapou dos controllers: <see cref="DomainException"/> vira 400 com a
/// mensagem da regra (Warning); qualquer outra exceção vira 500 com o id de correlação no
/// corpo (Error, com a pilha), para o usuário informar e alguém achar o log.</item>
/// </list>
/// Não registra corpo, query string nem cabeçalhos: podem ter dados pessoais ou o token.
/// </summary>
public sealed class RegistroRequisicoesMiddleware(
    RequestDelegate next,
    ILogger<RegistroRequisicoesMiddleware> logger)
{
    public const string CabecalhoCorrelacao = "X-Correlation-Id";

    /// <summary>Acima disso a requisição é registrada como lenta (Warning).</summary>
    private static readonly TimeSpan LimiteLenta = TimeSpan.FromSeconds(3);

    public async Task InvokeAsync(HttpContext contexto)
    {
        var correlacao = ObterCorrelacao(contexto);
        contexto.TraceIdentifier = correlacao;
        contexto.Response.OnStarting(() =>
        {
            contexto.Response.Headers[CabecalhoCorrelacao] = correlacao;
            return Task.CompletedTask;
        });

        using var escopo = logger.BeginScope(new Dictionary<string, object?>
        {
            ["CorrelationId"] = correlacao,
            ["Metodo"] = contexto.Request.Method,
            ["Caminho"] = contexto.Request.Path.Value
        });

        var cronometro = Stopwatch.StartNew();
        Exception? falha = null;
        try
        {
            await next(contexto);
        }
        catch (OperationCanceledException) when (contexto.RequestAborted.IsCancellationRequested)
        {
            // O cliente fechou a conexão (trocou de tela, recarregou): não é erro da API.
            logger.LogInformation(
                EventosLog.RequisicaoCancelada,
                "Requisição {Metodo} {Caminho} cancelada pelo cliente após {DuracaoMs} ms.",
                contexto.Request.Method, contexto.Request.Path.Value, cronometro.ElapsedMilliseconds);
            return;
        }
        catch (DomainException erro)
        {
            falha = erro;
            logger.LogWarning(
                EventosLog.RegraDeDominioViolada,
                "Regra de negócio barrou {Metodo} {Caminho}{Comando}: {Mensagem}",
                contexto.Request.Method, contexto.Request.Path.Value, SufixoComando(erro), erro.Message);
            await EscreverProblemaAsync(contexto, StatusCodes.Status400BadRequest, "Regra de negócio", erro.Message, correlacao);
        }
        catch (Exception erro)
        {
            falha = erro;
            logger.LogError(
                EventosLog.ErroNaoTratado,
                erro,
                "Erro não tratado em {Metodo} {Caminho}{Comando} ({TipoExcecao}). Usuário {UsuarioId}, tenant {TenantId}.",
                contexto.Request.Method, contexto.Request.Path.Value, SufixoComando(erro), erro.GetType().Name,
                UsuarioId(contexto.User), TenantId(contexto));
            await EscreverProblemaAsync(
                contexto,
                StatusCodes.Status500InternalServerError,
                "Erro inesperado",
                $"Algo deu errado do nosso lado. Se continuar, informe o código {correlacao} à equipe.",
                correlacao);
        }
        finally
        {
            cronometro.Stop();
        }

        RegistrarFim(contexto, cronometro.Elapsed, falha is not null);
    }

    /// <summary>Uma linha por requisição, com o nível de acordo com o resultado.</summary>
    private void RegistrarFim(HttpContext contexto, TimeSpan duracao, bool jaRegistrouFalha)
    {
        var status = contexto.Response.StatusCode;
        var rota = (contexto.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? contexto.Request.Path.Value;
        var usuario = UsuarioId(contexto.User);
        var perfil = contexto.User.FindFirst(ClaimTypes.Role)?.Value;
        var ms = (long)duracao.TotalMilliseconds;

        // Swagger e preflight do CORS: só em Debug.
        if (HttpMethods.IsOptions(contexto.Request.Method)
            || contexto.Request.Path.StartsWithSegments("/swagger"))
        {
            logger.LogDebug(EventosLog.RequisicaoConcluida, "{Metodo} {Rota} → {Status} em {DuracaoMs} ms.",
                contexto.Request.Method, rota, status, ms);
            return;
        }

        const string Mensagem = "{Metodo} {Rota} → {Status} em {DuracaoMs} ms (usuário {UsuarioId}, perfil {Perfil}).";

        if (status >= 500)
        {
            // A exceção (com a pilha) já foi registrada acima; aqui fica a linha do resumo.
            if (!jaRegistrouFalha)
            {
                logger.LogError(EventosLog.ErroNaoTratado, Mensagem, contexto.Request.Method, rota, status, ms, usuario, perfil);
            }
            return;
        }

        if (status >= 400 && status != StatusCodes.Status401Unauthorized && status != StatusCodes.Status404NotFound)
        {
            // 400, 403, 409...: o front mandou algo que a API recusou. O motivo do command
            // recusado aparece no log do comando (EventId 2001) com o mesmo CorrelationId.
            logger.LogWarning(EventosLog.RequisicaoComErroDoCliente, Mensagem, contexto.Request.Method, rota, status, ms, usuario, perfil);
            return;
        }

        if (duracao > LimiteLenta)
        {
            logger.LogWarning(EventosLog.RequisicaoLenta,
                "Requisição lenta: " + Mensagem, contexto.Request.Method, rota, status, ms, usuario, perfil);
            return;
        }

        // 2xx, 3xx, 401 (token ausente ou vencido, o front renova) e 404.
        logger.LogInformation(EventosLog.RequisicaoConcluida, Mensagem, contexto.Request.Method, rota, status, ms, usuario, perfil);
    }

    /// <summary>
    /// Reaproveita o id que veio do front ou do API Gateway; sem nenhum, usa o do ASP.NET.
    /// Limitado a 100 caracteres para ninguém encher o log com um cabeçalho gigante.
    /// </summary>
    private static string ObterCorrelacao(HttpContext contexto)
    {
        var recebido = contexto.Request.Headers[CabecalhoCorrelacao].FirstOrDefault()
            ?? contexto.Request.Headers["X-Amzn-Trace-Id"].FirstOrDefault()
            ?? contexto.Request.Headers["apigw-requestid"].FirstOrDefault();

        return string.IsNullOrWhiteSpace(recebido)
            ? Activity.Current?.TraceId.ToString() ?? contexto.TraceIdentifier
            : recebido.Length > 100 ? recebido[..100] : recebido;
    }

    private static string? UsuarioId(ClaimsPrincipal usuario) => usuario.FindFirst(Perfis.ClaimUsuarioId)?.Value;

    private static int? TenantId(HttpContext contexto) =>
        contexto.RequestServices.GetService<ITenantAtual>()?.TenantId;

    /// <summary>O LogBehavior anota na exceção qual command estava rodando.</summary>
    private static string SufixoComando(Exception erro) =>
        erro.Data[LogBehaviorChaves.Comando] is string comando ? $" (comando {comando})" : string.Empty;

    private static async Task EscreverProblemaAsync(
        HttpContext contexto,
        int status,
        string titulo,
        string detalhe,
        string correlacao)
    {
        // Resposta já começou a ser enviada: não dá para trocar o status, só registrar.
        if (contexto.Response.HasStarted)
        {
            return;
        }

        // Sem Response.Clear(): ele apagaria os cabeçalhos do CORS e o front não leria o erro.
        contexto.Response.StatusCode = status;
        var problema = new ProblemDetails
        {
            Status = status,
            Title = titulo,
            Detail = detalhe,
            Instance = contexto.Request.Path
        };
        problema.Extensions["correlationId"] = correlacao;

        await contexto.Response.WriteAsJsonAsync(problema, options: null, contentType: "application/problem+json");
    }
}

/// <summary>Chaves que o LogBehavior grava em <see cref="Exception.Data"/>.</summary>
public static class LogBehaviorChaves
{
    public const string Comando = "Cumbuca.Comando";
}

/// <summary>
/// Logo depois da autenticação (que registra o acesso e define o tenant): acrescenta ao
/// escopo dos logs quem fez a requisição. Assim todo log de command, query ou integração
/// sai com UsuarioId, Perfil e TenantId, sem cada classe precisar repetir.
/// Só Ids e perfil: nada de e-mail ou nome no log.
/// </summary>
public sealed class EscopoUsuarioMiddleware(RequestDelegate next, ILogger<EscopoUsuarioMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext contexto, ITenantAtual tenantAtual)
    {
        if (contexto.User.Identity?.IsAuthenticated != true)
        {
            await next(contexto);
            return;
        }

        using var escopo = logger.BeginScope(new Dictionary<string, object?>
        {
            ["UsuarioId"] = contexto.User.FindFirst(Perfis.ClaimUsuarioId)?.Value,
            ["Perfil"] = contexto.User.FindFirst(ClaimTypes.Role)?.Value,
            ["TenantId"] = tenantAtual.TenantId
        });

        await next(contexto);
    }
}
