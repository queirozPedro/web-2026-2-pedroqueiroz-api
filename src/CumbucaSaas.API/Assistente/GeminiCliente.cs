using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using CumbucaSaas.API.Observabilidade;
using Microsoft.Extensions.Options;

namespace CumbucaSaas.API.Assistente;

/// <summary>
/// Seção "Gemini" do appsettings. A chave NUNCA fica em arquivo versionado: no Visual Studio
/// vai nos User Secrets (<c>Gemini:ApiKey</c>) e na Lambda na variável <c>Gemini__ApiKey</c>.
/// </summary>
public sealed class GeminiOptions
{
    public const string Secao = "Gemini";

    /// <summary>Chave da API do Gemini (Google AI Studio). Vazia desliga o assistente (503).</summary>
    public string? ApiKey { get; set; }

    /// <summary>Modelo usado no generateContent: o "lite" responde rápido e quase não fica sobrecarregado.</summary>
    public string Modelo { get; set; } = "gemini-3.5-flash-lite";

    /// <summary>
    /// thinkingLevel dos modelos Gemini 3 ("minimal", "low", "medium", "high"): quanto o
    /// modelo "pensa" antes de responder. Menos é mais rápido; a resposta inteira (com as
    /// consultas) precisa caber em 25 s. Vazio não manda o campo (padrão do modelo, mais lento).
    /// </summary>
    public string? NivelRaciocinio { get; set; } = "low";

    /// <summary>
    /// thinkingBudget, só para modelos Gemini 2.5 (0 desliga o raciocínio). Ignorado quando
    /// <see cref="NivelRaciocinio"/> está preenchido; os modelos 3 usam o nível.
    /// </summary>
    public int? OrcamentoRaciocinio { get; set; }

    /// <summary>Tempo máximo da conversa inteira com o Gemini (todas as idas e voltas).</summary>
    public int TempoLimiteSegundos { get; set; } = 25;

    /// <summary>Quantas rodadas de consultas o modelo pode pedir antes de responder.</summary>
    public int MaximoRodadas { get; set; } = 5;

    public bool Configurado => !string.IsNullOrWhiteSpace(ApiKey);
}

/// <summary>Falha ao falar com o Gemini (rede, chave inválida, cota, modelo inexistente...).</summary>
public sealed class GeminiException(string mensagem, HttpStatusCode? status = null) : Exception(mensagem)
{
    public HttpStatusCode? Status { get; } = status;
}

/// <summary>
/// Chamada REST ao Gemini: POST v1beta/models/{modelo}:generateContent, com a chave no
/// cabeçalho <c>x-goog-api-key</c> (nunca na URL, para não ir parar em log).
/// </summary>
public sealed class GeminiCliente(
    HttpClient http,
    IOptions<GeminiOptions> opcoes,
    ILogger<GeminiCliente> logger)
{
    public const string UrlBase = "https://generativelanguage.googleapis.com/";

    public async Task<JsonObject> GerarAsync(JsonObject corpo, CancellationToken cancellationToken)
    {
        var o = opcoes.Value;
        using var requisicao = new HttpRequestMessage(
            HttpMethod.Post,
            $"v1beta/models/{Uri.EscapeDataString(o.Modelo)}:generateContent");
        requisicao.Headers.Add("x-goog-api-key", o.ApiKey);
        requisicao.Content = new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json");

        var cronometro = Stopwatch.StartNew();
        HttpResponseMessage resposta;
        try
        {
            resposta = await http.SendAsync(requisicao, cancellationToken);
        }
        catch (HttpRequestException erro)
        {
            logger.LogError(
                EventosLog.GeminiFalha,
                erro,
                "Gemini inacessível (modelo {Modelo}) após {DuracaoMs} ms: {Motivo}",
                o.Modelo, cronometro.ElapsedMilliseconds, erro.Message);
            throw new GeminiException("Não foi possível falar com o Gemini.");
        }

        using (resposta)
        {
            var texto = await resposta.Content.ReadAsStringAsync(cancellationToken);
            if (!resposta.IsSuccessStatusCode)
            {
                // O corpo de erro do Google traz error.status e error.message (sem a chave).
                var erro = TentarLer(texto)?["error"];
                logger.LogError(
                    EventosLog.GeminiFalha,
                    "Gemini respondeu HTTP {StatusHttp} ({StatusGoogle}) para o modelo {Modelo} em {DuracaoMs} ms: {Motivo}. {Dica}",
                    (int)resposta.StatusCode,
                    erro?["status"]?.GetValue<string>(),
                    o.Modelo,
                    cronometro.ElapsedMilliseconds,
                    erro?["message"]?.GetValue<string>() ?? "(sem mensagem)",
                    Dica(resposta.StatusCode));
                throw new GeminiException(
                    erro?["message"]?.GetValue<string>() ?? $"Gemini respondeu HTTP {(int)resposta.StatusCode}.",
                    resposta.StatusCode);
            }

            // Information: com o chat demorando, é aqui que se vê quanto cada ida ao Gemini levou.
            logger.LogInformation(
                EventosLog.GeminiChamada,
                "Gemini respondeu em {DuracaoMs} ms (modelo {Modelo}, raciocínio {NivelRaciocinio}).",
                cronometro.ElapsedMilliseconds, o.Modelo, string.IsNullOrWhiteSpace(o.NivelRaciocinio) ? "padrão" : o.NivelRaciocinio);

            return TentarLer(texto)?.AsObject()
                ?? throw new GeminiException("O Gemini devolveu uma resposta que não é JSON.");
        }
    }

    private static JsonNode? TentarLer(string texto)
    {
        try
        {
            return JsonNode.Parse(texto);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>O que conferir para cada status, direto no log.</summary>
    private static string Dica(HttpStatusCode status) => (int)status switch
    {
        400 => "Confira o nome do modelo (Gemini:Modelo) e o Gemini:NivelRaciocinio (\"minimal\", \"low\", \"medium\" ou \"high\"; vazio para não mandar).",
        401 or 403 => "Chave inválida, revogada ou sem a Generative Language API ativada no projeto.",
        404 => "Modelo inexistente ou descontinuado: troque o Gemini:Modelo.",
        429 => "Cota ou limite por minuto da chave esgotado: espere ou aumente o limite no Google AI Studio.",
        >= 500 => "Instabilidade do lado do Google: tente de novo.",
        _ => "Veja a mensagem acima."
    };
}
