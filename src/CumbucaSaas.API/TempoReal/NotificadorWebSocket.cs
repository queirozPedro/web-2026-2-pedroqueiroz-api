using System.Diagnostics;
using System.Net.WebSockets;
using CumbucaSaas.API.Observabilidade;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace CumbucaSaas.API.TempoReal;

public sealed class TempoRealOptions
{
    public const string Secao = "TempoReal";

    /// <summary>URL do stage da WebSocket API (wss://...). Vazia desliga as notificações.</summary>
    public string? WebSocketUrl { get; set; }
}

/// <summary>Avisa todos os fronts conectados de que algo mudou.</summary>
public interface INotificadorTempoReal
{
    Task NotificarAsync(string tipo, CancellationToken cancellationToken = default);
}

/// <summary>
/// Conecta na WebSocket API como cliente e manda {"action":"broadcast"}; a Lambda
/// do WebSocket repassa a mensagem para todas as conexões abertas.
/// Falhas só vão para o log (Warning, EventId 4031): a notificação não pode desfazer o
/// command, que já foi gravado. Sucesso fica em Debug, com o tempo gasto.
/// </summary>
public sealed class NotificadorWebSocket(IOptions<TempoRealOptions> options, ILogger<NotificadorWebSocket> logger)
    : INotificadorTempoReal
{
    private static readonly TimeSpan TempoLimite = TimeSpan.FromSeconds(5);

    public async Task NotificarAsync(string tipo, CancellationToken cancellationToken = default)
    {
        var url = options.Value.WebSocketUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            logger.LogDebug(EventosLog.WebSocketDesligado, "Tempo real desligado (TempoReal:WebSocketUrl vazio); '{Tipo}' não enviado.", tipo);
            return;
        }

        var cronometro = Stopwatch.StartNew();

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(TempoLimite);

        try
        {
            using var socket = new ClientWebSocket();
            await socket.ConnectAsync(new Uri(url), limite.Token);

            var corpo = JsonSerializer.SerializeToUtf8Bytes(new
            {
                action = "broadcast",
                mensagem = new { tipo, em = DateTimeOffset.UtcNow }
            });
            await socket.SendAsync(new ArraySegment<byte>(corpo), WebSocketMessageType.Text, endOfMessage: true, limite.Token);
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "ok", limite.Token);

            logger.LogDebug(
                EventosLog.WebSocketEnviado,
                "Notificação '{Tipo}' enviada ao WebSocket em {DuracaoMs} ms.",
                tipo, cronometro.ElapsedMilliseconds);
        }
        catch (Exception erro) when (!cancellationToken.IsCancellationRequested)
        {
            // Qualquer falha (URL errada, stage removido, tempo esgotado em 5 s, rede da Lambda)
            // cai aqui: o dado já foi gravado, só os outros fronts não recarregam sozinhos.
            var motivo = erro is OperationCanceledException ? $"sem resposta em {TempoLimite.TotalSeconds:0} s" : erro.Message;
            logger.LogWarning(
                EventosLog.WebSocketFalha,
                erro,
                "Notificação em tempo real '{Tipo}' não enviada após {DuracaoMs} ms ({TipoErro}: {Motivo}). Os fronts só verão a mudança ao recarregar.",
                tipo, cronometro.ElapsedMilliseconds, erro.GetType().Name, motivo);
        }
    }
}
