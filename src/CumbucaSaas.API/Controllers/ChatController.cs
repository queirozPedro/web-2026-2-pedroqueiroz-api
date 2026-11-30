using CumbucaSaas.API.Assistente;
using CumbucaSaas.API.Autenticacao;
using CumbucaSaas.API.Observabilidade;
using CumbucaSaas.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CumbucaSaas.API.Controllers;

/// <summary>
/// Chat flutuante do funcionário com o assistente (Gemini), que consulta os dados do
/// restaurante. Cada funcionário tem uma conversa, guardada no DynamoDB por
/// <c>Chat:DiasRetencao</c> dias (30). Estudante não acessa (403).
/// </summary>
[ApiController]
[Authorize(Policy = Perfis.Funcionario)]
[Route("api/chat")]
public sealed class ChatController(
    AssistenteService assistente,
    IHistoricoChat historico,
    ITenantAtual tenantAtual,
    IOptions<GeminiOptions> opcoesGemini,
    IOptions<ChatOptions> opcoesChat,
    ILogger<ChatController> logger)
    : ControllerBase
{
    /// <summary>Mensagem da conversa. CriadaEm em UTC.</summary>
    public sealed record MensagemViewModel(string Papel, string Texto, IReadOnlyList<string> Consultas, DateTime CriadaEm);

    /// <param name="Mensagens">Da mais antiga para a mais nova (as últimas 100 dos últimos 30 dias).</param>
    /// <param name="DiasRetencao">Depois disso as mensagens são apagadas.</param>
    /// <param name="Guardada">false: a tabela do chat não está configurada e nada é guardado.</param>
    public sealed record ConversaViewModel(IReadOnlyList<MensagemViewModel> Mensagens, int DiasRetencao, bool Guardada);

    /// <summary>A conversa do funcionário logado.</summary>
    [HttpGet]
    [ProducesResponseType<ConversaViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Obter(CancellationToken cancellationToken)
    {
        var chat = opcoesChat.Value;
        try
        {
            var mensagens = await historico.ListarAsync(Usuario(), Tenant(), chat.MensagensNaTela, cancellationToken);
            return Ok(new ConversaViewModel(
                mensagens.Select(Exibir).ToList(), chat.DiasRetencao, chat.Configurado));
        }
        catch (Amazon.DynamoDBv2.AmazonDynamoDBException)
        {
            // Já registrado no DynamoHistoricoChat com a dica.
            return Indisponivel("Não foi possível carregar a conversa agora. Tente de novo em instantes.");
        }
    }

    /// <param name="Pergunta">De 1 a 2000 caracteres.</param>
    public sealed record PerguntaRequest(string? Pergunta);

    /// <summary>Resposta do assistente. Guardada: false se a conversa não pôde ser gravada.</summary>
    public sealed record RespostaViewModel(string Resposta, IReadOnlyList<string> Consultas, DateTime CriadaEm, bool Guardada);

    /// <summary>
    /// Faz a pergunta com as últimas mensagens da conversa como contexto e grava a pergunta e a
    /// resposta. 400 se a pergunta for inválida; 503 sem Gemini:ApiKey, ou se o Gemini falhar
    /// ou demorar (nesse caso nada é gravado).
    /// </summary>
    [HttpPost]
    [ProducesResponseType<RespostaViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Perguntar(PerguntaRequest request, CancellationToken cancellationToken)
    {
        var pergunta = request.Pergunta?.Trim() ?? "";
        if (pergunta.Length is 0 or > AssistenteService.TextoTamanhoMaximo)
        {
            ModelState.AddModelError(nameof(request.Pergunta), $"A pergunta deve ter de 1 a {AssistenteService.TextoTamanhoMaximo} caracteres.");
            return ValidationProblem(ModelState);
        }

        if (!opcoesGemini.Value.Configurado)
        {
            logger.LogWarning(
                EventosLog.AssistenteNaoConfigurado,
                "Chat chamado sem Gemini:ApiKey configurada (User Secrets no Visual Studio, Gemini__ApiKey na Lambda).");
            return Indisponivel("O assistente ainda não foi configurado. Fale com o administrador do sistema.");
        }

        var usuario = Usuario();
        var tenant = Tenant();
        var perguntadaEm = DateTime.UtcNow;

        // Contexto: as últimas mensagens guardadas. Sem o DynamoDB, segue sem contexto.
        IReadOnlyList<MensagemSalva> anteriores;
        try
        {
            anteriores = await historico.ListarAsync(usuario, tenant, opcoesChat.Value.MensagensNoContexto, cancellationToken);
        }
        catch (Amazon.DynamoDBv2.AmazonDynamoDBException)
        {
            anteriores = [];
        }

        var mensagens = anteriores
            .Select(m => new MensagemChat(m.Papel, m.Texto))
            .SkipWhile(m => m.Papel != "usuario") // o Gemini espera começar pelo usuário
            .Append(new MensagemChat("usuario", pergunta))
            .ToList();

        RespostaChat resposta;
        try
        {
            resposta = await assistente.ResponderAsync(mensagens, cancellationToken);
        }
        catch (GeminiException falha)
        {
            // Já registrado no GeminiCliente com o status e a dica.
            return Indisponivel(falha.Status switch
            {
                // 503 do Google: o modelo está sobrecarregado (pico de uso), não é erro nosso.
                System.Net.HttpStatusCode.ServiceUnavailable =>
                    "O assistente está com alta demanda no momento. Tente de novo em alguns minutos.",
                System.Net.HttpStatusCode.TooManyRequests =>
                    "O assistente atingiu o limite de uso por agora. Tente de novo em um minuto.",
                _ => "O assistente está indisponível no momento. Tente de novo em instantes."
            });
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                EventosLog.AssistenteTempoEsgotado,
                "Assistente passou de {Segundos} s sem responder.",
                opcoesGemini.Value.TempoLimiteSegundos);
            return Indisponivel("O assistente demorou demais. Tente uma pergunta mais específica (um dia ou um período menor).");
        }

        var respondidaEm = DateTime.UtcNow;
        var guardada = opcoesChat.Value.Configurado;
        try
        {
            await historico.SalvarAsync(
                usuario,
                tenant,
                [
                    new MensagemSalva("usuario", pergunta, [], perguntadaEm),
                    new MensagemSalva("assistente", resposta.Resposta, resposta.Consultas, respondidaEm)
                ],
                CancellationToken.None);
        }
        catch (Amazon.DynamoDBv2.AmazonDynamoDBException)
        {
            // A resposta chega ao funcionário mesmo assim; só não fica na conversa.
            guardada = false;
        }

        return Ok(new RespostaViewModel(resposta.Resposta, resposta.Consultas, respondidaEm, guardada));
    }

    /// <summary>Apaga a conversa do funcionário logado.</summary>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Limpar(CancellationToken cancellationToken)
    {
        try
        {
            var apagadas = await historico.LimparAsync(Usuario(), cancellationToken);
            logger.LogInformation(
                EventosLog.HistoricoChatLimpo,
                "Funcionário apagou a própria conversa do chat ({Quantidade} mensagens).",
                apagadas);
            return NoContent();
        }
        catch (Amazon.DynamoDBv2.AmazonDynamoDBException)
        {
            return Indisponivel("Não foi possível apagar a conversa agora. Tente de novo em instantes.");
        }
    }

    /// <summary>O sub do Cognito: a mesma chave do perfil no DynamoDB.</summary>
    private string Usuario() => User.FindFirst("sub")?.Value ?? "";

    private int Tenant() => tenantAtual.TenantId ?? 0;

    private static MensagemViewModel Exibir(MensagemSalva m) => new(m.Papel, m.Texto, m.Consultas, m.CriadaEm);

    private ObjectResult Indisponivel(string mensagem) =>
        Problem(detail: mensagem, statusCode: StatusCodes.Status503ServiceUnavailable, title: "Assistente indisponível");
}
