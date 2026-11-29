using Amazon.S3;
using Amazon.S3.Model;
using CumbucaSaas.API.Observabilidade;
using Microsoft.Extensions.Options;

namespace CumbucaSaas.API.PerfilUsuario;

/// <summary>
/// Fotos num bucket privado (de perfil, em "perfis/{sub}", e do restaurante, em
/// "tenants/{id}"); a tela recebe um link temporário para exibir.
/// </summary>
public interface IFotosPerfil
{
    /// <summary>Grava uma foto nova na <paramref name="pasta"/> e devolve a chave (caminho) no bucket.</summary>
    Task<string> SalvarAsync(string pasta, Stream conteudo, string contentType, CancellationToken cancellationToken = default);

    /// <summary>Apaga sem lançar erro (a foto antiga ou a que sobrou de uma gravação que falhou).</summary>
    Task RemoverAsync(string chave);

    /// <summary>Link de leitura válido por uma hora.</summary>
    Task<string> LinkTemporarioAsync(string chave);
}

internal sealed class S3FotosPerfil(
    IAmazonS3 s3,
    IOptions<PerfilOptions> opcoes,
    ILogger<S3FotosPerfil> logger)
    : IFotosPerfil
{
    private string Bucket => opcoes.Value.Bucket;

    public async Task<string> SalvarAsync(
        string pasta,
        Stream conteudo,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        // Nome novo a cada troca: o link antigo (em cache no navegador) não mostra a foto nova errada.
        var extensao = PerfilOptions.TiposFoto[contentType];
        var chave = $"{pasta}/foto-{DateTime.UtcNow:yyyyMMddHHmmss}.{extensao}";

        try
        {
            await s3.PutObjectAsync(
                new PutObjectRequest
                {
                    BucketName = Bucket,
                    Key = chave,
                    InputStream = conteudo,
                    ContentType = contentType
                },
                cancellationToken);
        }
        catch (AmazonS3Exception ex)
        {
            // Bucket inexistente, sem permissão (LabRole), credencial vencida no Visual Studio...
            logger.LogError(
                EventosLog.S3Falha,
                ex,
                "S3 recusou o envio da foto para {Bucket}/{Chave}: {CodigoErro} (HTTP {StatusHttp}).",
                Bucket, chave, ex.ErrorCode, (int)ex.StatusCode);
            throw;
        }

        logger.LogInformation(
            EventosLog.S3FotoEnviada,
            "Foto enviada ao S3: {Bucket}/{Chave} ({ContentType}).",
            Bucket, chave, contentType);
        return chave;
    }

    public async Task RemoverAsync(string chave)
    {
        try
        {
            await s3.DeleteObjectAsync(new DeleteObjectRequest { BucketName = Bucket, Key = chave });
        }
        catch (Exception ex)
        {
            // Não quebra a requisição: a foto antiga só ocupa espaço. Dá para apagar pelo console.
            logger.LogWarning(
                EventosLog.S3FotoNaoApagada,
                ex,
                "Foto antiga {Chave} não foi apagada do bucket {Bucket} (sobra no S3, sem efeito para o usuário).",
                chave, Bucket);
        }
    }

    public Task<string> LinkTemporarioAsync(string chave) =>
        s3.GetPreSignedURLAsync(new GetPreSignedUrlRequest
        {
            BucketName = Bucket,
            Key = chave,
            Verb = HttpVerb.GET,
            Expires = DateTime.UtcNow.AddHours(1)
        });
}
