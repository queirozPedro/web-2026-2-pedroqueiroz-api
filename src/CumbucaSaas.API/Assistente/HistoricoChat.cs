using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using CumbucaSaas.API.Observabilidade;
using Microsoft.Extensions.Options;

namespace CumbucaSaas.API.Assistente;

/// <summary>
/// Seção "Chat" do appsettings (ou Chat__Tabela na Lambda): onde fica a conversa de cada
/// funcionário com o assistente.
/// </summary>
public sealed class ChatOptions
{
    public const string Secao = "Chat";

    /// <summary>
    /// Tabela do DynamoDB: chave de partição <c>usuario</c> (String), de classificação
    /// <c>sk</c> (String) e TTL no atributo <c>expiraEm</c>. Vazia: o chat funciona, mas não
    /// guarda a conversa.
    /// </summary>
    public string Tabela { get; set; } = "";

    /// <summary>Mensagens mais antigas que isso somem (TTL do DynamoDB) e não são lidas.</summary>
    public int DiasRetencao { get; set; } = 30;

    /// <summary>Quantas mensagens anteriores vão para o Gemini como contexto da pergunta.</summary>
    public int MensagensNoContexto { get; set; } = 20;

    /// <summary>Quantas mensagens o front recebe ao abrir o chat.</summary>
    public int MensagensNaTela { get; set; } = 100;

    public bool Configurado => !string.IsNullOrWhiteSpace(Tabela);
}

/// <summary>Mensagem guardada. Papel: "usuario" ou "assistente". CriadaEm em UTC.</summary>
public sealed record MensagemSalva(string Papel, string Texto, IReadOnlyList<string> Consultas, DateTime CriadaEm);

/// <summary>Conversa de cada funcionário com o assistente (uma por funcionário).</summary>
public interface IHistoricoChat
{
    /// <summary>As <paramref name="limite"/> mensagens mais recentes dos últimos dias de retenção, da mais antiga para a mais nova.</summary>
    Task<IReadOnlyList<MensagemSalva>> ListarAsync(string usuario, int tenantId, int limite, CancellationToken cancellationToken = default);

    Task SalvarAsync(string usuario, int tenantId, IReadOnlyList<MensagemSalva> mensagens, CancellationToken cancellationToken = default);

    /// <summary>Apaga a conversa inteira do funcionário. Devolve quantas mensagens saíram.</summary>
    Task<int> LimparAsync(string usuario, CancellationToken cancellationToken = default);
}

/// <summary>
/// Um item por mensagem:
/// <list type="bullet">
/// <item><c>usuario</c> (partição): o <c>sub</c> do Cognito do funcionário.</item>
/// <item><c>sk</c> (classificação): data e hora UTC em ISO + um id curto, para ordenar.</item>
/// <item><c>papel</c>, <c>texto</c>, <c>consultas</c> (lista), <c>criadaEm</c>, <c>tenantId</c>.</item>
/// <item><c>expiraEm</c>: epoch em segundos (criação + DiasRetencao). Com o TTL da tabela
/// ligado nesse atributo, o DynamoDB apaga sozinho (pode levar até uns dois dias; por isso a
/// leitura também ignora o que já venceu).</item>
/// </list>
/// </summary>
internal sealed class DynamoHistoricoChat(
    IAmazonDynamoDB dynamo,
    IOptions<ChatOptions> opcoes,
    ILogger<DynamoHistoricoChat> logger)
    : IHistoricoChat
{
    private const int LoteMaximo = 25;

    private ChatOptions Opcoes => opcoes.Value;

    public async Task<IReadOnlyList<MensagemSalva>> ListarAsync(
        string usuario,
        int tenantId,
        int limite,
        CancellationToken cancellationToken = default)
    {
        if (!Opcoes.Configurado)
        {
            return [];
        }

        var agora = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var mensagens = new List<MensagemSalva>();
        Dictionary<string, AttributeValue>? inicio = null;

        try
        {
            // Da mais nova para a mais antiga; o filtro tira as vencidas e as de outro tenant.
            do
            {
                var resposta = await dynamo.QueryAsync(
                    new QueryRequest
                    {
                        TableName = Opcoes.Tabela,
                        KeyConditionExpression = "#u = :u",
                        FilterExpression = "#e > :agora AND #t = :t",
                        ExpressionAttributeNames = new() { ["#u"] = "usuario", ["#e"] = "expiraEm", ["#t"] = "tenantId" },
                        ExpressionAttributeValues = new()
                        {
                            [":u"] = new() { S = usuario },
                            [":agora"] = new() { N = agora.ToString(CultureInfo.InvariantCulture) },
                            [":t"] = new() { N = tenantId.ToString(CultureInfo.InvariantCulture) }
                        },
                        ScanIndexForward = false,
                        Limit = limite,
                        ExclusiveStartKey = inicio
                    },
                    cancellationToken);

                mensagens.AddRange((resposta.Items ?? []).Select(Ler));
                inicio = resposta.LastEvaluatedKey is { Count: > 0 } chave ? chave : null;
            }
            while (inicio is not null && mensagens.Count < limite);
        }
        catch (AmazonDynamoDBException erro)
        {
            Falha(erro, "ler", usuario);
            throw;
        }

        mensagens = mensagens.Take(limite).ToList();
        mensagens.Reverse();
        return mensagens;
    }

    public async Task SalvarAsync(
        string usuario,
        int tenantId,
        IReadOnlyList<MensagemSalva> mensagens,
        CancellationToken cancellationToken = default)
    {
        if (!Opcoes.Configurado || mensagens.Count == 0)
        {
            return;
        }

        var pedidos = mensagens.Select(m => new WriteRequest
        {
            PutRequest = new PutRequest { Item = Item(usuario, tenantId, m) }
        });

        try
        {
            await GravarEmLotesAsync(pedidos, cancellationToken);
        }
        catch (AmazonDynamoDBException erro)
        {
            Falha(erro, "gravar", usuario);
            throw;
        }
    }

    public async Task<int> LimparAsync(string usuario, CancellationToken cancellationToken = default)
    {
        if (!Opcoes.Configurado)
        {
            return 0;
        }

        try
        {
            // Só as chaves de todas as mensagens (vencidas também) e apaga em lotes de 25.
            var chaves = new List<Dictionary<string, AttributeValue>>();
            Dictionary<string, AttributeValue>? inicio = null;
            do
            {
                var resposta = await dynamo.QueryAsync(
                    new QueryRequest
                    {
                        TableName = Opcoes.Tabela,
                        KeyConditionExpression = "#u = :u",
                        ProjectionExpression = "#u, sk",
                        ExpressionAttributeNames = new() { ["#u"] = "usuario" },
                        ExpressionAttributeValues = new() { [":u"] = new() { S = usuario } },
                        ExclusiveStartKey = inicio
                    },
                    cancellationToken);

                chaves.AddRange(resposta.Items ?? []);
                inicio = resposta.LastEvaluatedKey is { Count: > 0 } chave ? chave : null;
            }
            while (inicio is not null);

            await GravarEmLotesAsync(
                chaves.Select(chave => new WriteRequest { DeleteRequest = new DeleteRequest { Key = chave } }),
                cancellationToken);
            return chaves.Count;
        }
        catch (AmazonDynamoDBException erro)
        {
            Falha(erro, "apagar", usuario);
            throw;
        }
    }

    /// <summary>BatchWriteItem aceita 25 por vez; o que voltar como não processado é reenviado.</summary>
    private async Task GravarEmLotesAsync(IEnumerable<WriteRequest> pedidos, CancellationToken cancellationToken)
    {
        foreach (var lote in pedidos.Chunk(LoteMaximo))
        {
            var pendentes = new Dictionary<string, List<WriteRequest>> { [Opcoes.Tabela] = lote.ToList() };
            for (var tentativa = 0; pendentes is { Count: > 0 } && tentativa < 4; tentativa++)
            {
                if (tentativa > 0)
                {
                    await Task.Delay(100 * (1 << tentativa), cancellationToken);
                }

                var resposta = await dynamo.BatchWriteItemAsync(
                    new BatchWriteItemRequest { RequestItems = pendentes },
                    cancellationToken);
                pendentes = resposta.UnprocessedItems;
            }

            if (pendentes is { Count: > 0 })
            {
                throw new AmazonDynamoDBException(
                    $"{pendentes.Values.Sum(l => l.Count)} itens do chat não foram gravados depois de 4 tentativas (limite de vazão).");
            }
        }
    }

    private Dictionary<string, AttributeValue> Item(string usuario, int tenantId, MensagemSalva m)
    {
        var criadaEm = DateTime.SpecifyKind(m.CriadaEm, DateTimeKind.Utc);
        var expiraEm = new DateTimeOffset(criadaEm).AddDays(Opcoes.DiasRetencao).ToUnixTimeSeconds();
        return new()
        {
            ["usuario"] = new() { S = usuario },
            ["sk"] = new() { S = $"{criadaEm:yyyy-MM-ddTHH:mm:ss.fffffffZ}#{Guid.NewGuid().ToString("N")[..8]}" },
            ["tenantId"] = new() { N = tenantId.ToString(CultureInfo.InvariantCulture) },
            ["papel"] = new() { S = m.Papel },
            ["texto"] = new() { S = m.Texto },
            ["consultas"] = new() { L = m.Consultas.Select(c => new AttributeValue { S = c }).ToList() },
            ["criadaEm"] = new() { S = criadaEm.ToString("O", CultureInfo.InvariantCulture) },
            ["expiraEm"] = new() { N = expiraEm.ToString(CultureInfo.InvariantCulture) }
        };
    }

    private static MensagemSalva Ler(Dictionary<string, AttributeValue> item) => new(
        item.TryGetValue("papel", out var papel) ? papel.S : "assistente",
        item.TryGetValue("texto", out var texto) ? texto.S : "",
        item.TryGetValue("consultas", out var consultas) && consultas.L is { } lista
            ? lista.Select(c => c.S).Where(c => c is not null).ToList()
            : [],
        item.TryGetValue("criadaEm", out var criadaEm)
            ? DateTime.Parse(criadaEm.S, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            : DateTime.UtcNow);

    private void Falha(AmazonDynamoDBException erro, string acao, string usuario) =>
        logger.LogError(
            EventosLog.HistoricoChatFalha,
            erro,
            "DynamoDB falhou ao {Acao} a conversa do chat (sub {Sub}) na tabela {Tabela}: {CodigoErro} (HTTP {StatusHttp}). {Dica}",
            acao, usuario, Opcoes.Tabela, erro.ErrorCode, (int)erro.StatusCode,
            erro.ErrorCode == "ResourceNotFoundException"
                ? "A tabela não existe nessa região: crie conforme aws/DEPLOY.md ou corrija Chat:Tabela."
                : erro.ErrorCode == "ValidationException"
                    ? "Confira as chaves da tabela: partição usuario (String) e classificação sk (String)."
                    : "Confira as credenciais (LabRole na Lambda, credenciais do lab no Visual Studio).");
}
