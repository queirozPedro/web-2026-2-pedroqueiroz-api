using CumbucaSaas.API.Assistente;
using CumbucaSaas.API.Autenticacao;
using CumbucaSaas.API.Observabilidade;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CumbucaSaas.API.Controllers;

/// <summary>
/// Chat flutuante do funcionário com o assistente (Gemini), que consulta os dados do
/// restaurante. Estudante não acessa (403).
/// </summary>
[ApiController]
[Authorize(Policy = Perfis.Funcionario)]
[Route("api/chat")]
public sealed class ChatController(
    AssistenteService assistente,
    IOptions<GeminiOptions> opcoes,
    ILogger<ChatController> logger)
    : ControllerBase
{
    /// <param name="Papel">"usuario" ou "assistente".</param>
    public sealed record MensagemRequest(string Papel, string Texto);

    /// <param name="Mensagens">
    /// Histórico da conversa, do mais antigo para o mais novo, terminando na pergunta do
    /// usuário. Até 20 mensagens de até 2000 caracteres.
    /// </param>
    public sealed record ChatRequest(IReadOnlyList<MensagemRequest>? Mensagens);

    /// <summary>
    /// Responde a última pergunta do histórico. 400 se o histórico for inválido; 503 se o
    /// assistente não estiver configurado (sem Gemini:ApiKey) ou o Gemini falhar ou demorar.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<RespostaChat>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Perguntar(ChatRequest request, CancellationToken cancellationToken)
    {
        var mensagens = request.Mensagens ?? [];
        if (Invalido(mensagens) is { } erro)
        {
            ModelState.AddModelError(nameof(request.Mensagens), erro);
            return ValidationProblem(ModelState);
        }

        if (!opcoes.Value.Configurado)
        {
            logger.LogWarning(
                EventosLog.AssistenteNaoConfigurado,
                "Chat chamado sem Gemini:ApiKey configurada (User Secrets no Visual Studio, Gemini__ApiKey na Lambda).");
            return Indisponivel("O assistente ainda não foi configurado. Fale com o administrador do sistema.");
        }

        try
        {
            var resposta = await assistente.ResponderAsync(
                mensagens.Select(m => new MensagemChat(m.Papel, m.Texto.Trim())).ToList(),
                cancellationToken);
            return Ok(resposta);
        }
        catch (GeminiException falha)
        {
            // Já registrado no GeminiCliente com o status e a dica.
            return Indisponivel(falha.Status == System.Net.HttpStatusCode.TooManyRequests
                ? "O assistente atingiu o limite de uso por agora. Tente de novo em um minuto."
                : "O assistente está indisponível no momento. Tente de novo em instantes.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                EventosLog.AssistenteTempoEsgotado,
                "Assistente passou de {Segundos} s sem responder.",
                opcoes.Value.TempoLimiteSegundos);
            return Indisponivel("O assistente demorou demais. Tente uma pergunta mais específica (um dia ou um período menor).");
        }
    }

    private static string? Invalido(IReadOnlyList<MensagemRequest> mensagens)
    {
        if (mensagens.Count == 0)
        {
            return "Envie ao menos uma mensagem.";
        }

        if (mensagens.Count > AssistenteService.MensagensMaximo)
        {
            return $"Envie no máximo {AssistenteService.MensagensMaximo} mensagens do histórico.";
        }

        if (mensagens.Any(m => m.Papel is not ("usuario" or "assistente")))
        {
            return "O papel de cada mensagem deve ser \"usuario\" ou \"assistente\".";
        }

        if (mensagens.Any(m => string.IsNullOrWhiteSpace(m.Texto) || m.Texto.Length > AssistenteService.TextoTamanhoMaximo))
        {
            return $"Cada mensagem deve ter de 1 a {AssistenteService.TextoTamanhoMaximo} caracteres.";
        }

        return mensagens[^1].Papel == "usuario" ? null : "A última mensagem deve ser a pergunta do usuário.";
    }

    private ObjectResult Indisponivel(string mensagem) =>
        Problem(detail: mensagem, statusCode: StatusCodes.Status503ServiceUnavailable, title: "Assistente indisponível");
}
