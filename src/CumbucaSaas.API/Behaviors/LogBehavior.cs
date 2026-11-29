using System.Diagnostics;
using CumbucaSaas.API.Commands;
using CumbucaSaas.API.Observabilidade;
using FluentResults;
using MediatR;

namespace CumbucaSaas.API.Behaviors;

/// <summary>
/// Primeiro behavior do MediatR (roda por fora da validação): registra cada command com o
/// nome e a duração.
/// <list type="bullet">
/// <item>Sucesso: Information "Comando X concluído" (Debug nos marcados com
/// <see cref="ISemLogDeSucesso"/>, que rodam em toda requisição).</item>
/// <item>Result com erro: Warning "Comando X recusado", com o tipo (validação, conflito, não
/// encontrado) e as mensagens que o usuário recebeu. É o que explica um 400/404/409.</item>
/// <item>Lento (acima de 2 s): Warning, para achar gargalo no banco ou na AWS.</item>
/// <item>Exceção: não registra aqui (o RegistroRequisicoesMiddleware registra uma vez só, com a
/// pilha); só anota o nome do command na exceção para aparecer naquele log.</item>
/// </list>
/// O conteúdo do command não vai para o log: pode ter nome, e-mail, comentário, senha.
/// </summary>
public sealed class LogBehavior<TRequest, TResponse>(ILogger<LogBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : ResultBase, new()
{
    private static readonly string NomeComando = typeof(TRequest).Name.Replace("Command", string.Empty);
    private static readonly TimeSpan LimiteLento = TimeSpan.FromSeconds(2);

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        using var escopo = logger.BeginScope(new Dictionary<string, object?> { ["Comando"] = NomeComando });
        var cronometro = Stopwatch.StartNew();

        TResponse resposta;
        try
        {
            resposta = await next();
        }
        catch (Exception erro)
        {
            erro.Data[LogBehaviorChaves.Comando] = NomeComando;
            throw;
        }

        cronometro.Stop();
        var ms = cronometro.ElapsedMilliseconds;

        if (resposta.IsFailed)
        {
            logger.LogWarning(
                EventosLog.ComandoRecusado,
                "Comando {Comando} recusado ({TipoErro}) em {DuracaoMs} ms: {Motivos}",
                NomeComando, TipoDoErro(resposta), ms, string.Join(" | ", resposta.Errors.Select(Descrever)));
            return resposta;
        }

        if (cronometro.Elapsed > LimiteLento)
        {
            logger.LogWarning(EventosLog.ComandoLento, "Comando {Comando} lento: {DuracaoMs} ms.", NomeComando, ms);
        }
        else if (request is ISemLogDeSucesso)
        {
            logger.LogDebug(EventosLog.ComandoConcluido, "Comando {Comando} concluído em {DuracaoMs} ms.", NomeComando, ms);
        }
        else
        {
            logger.LogInformation(EventosLog.ComandoConcluido, "Comando {Comando} concluído em {DuracaoMs} ms.", NomeComando, ms);
        }

        return resposta;
    }

    /// <summary>"validacao", "conflito", "nao_encontrado" ou o nome da classe do erro.</summary>
    private static string TipoDoErro(ResultBase resultado) => resultado.Errors.FirstOrDefault() switch
    {
        ValidacaoError => "validacao",
        ConflitoError => "conflito",
        NaoEncontradoError => "nao_encontrado",
        null => "desconhecido",
        var outro => outro.GetType().Name
    };

    /// <summary>Na validação, o campo vem junto ("Comentario: não pode ser vazio").</summary>
    private static string Descrever(IError erro) =>
        erro is ValidacaoError validacao && !string.IsNullOrEmpty(validacao.Propriedade)
            ? $"{validacao.Propriedade}: {erro.Message}"
            : erro.Message;
}
