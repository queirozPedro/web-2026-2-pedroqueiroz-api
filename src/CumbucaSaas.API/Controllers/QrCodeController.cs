using CumbucaSaas.API.Autenticacao;
using CumbucaSaas.API.Commands;
using CumbucaSaas.API.PerfilUsuario;
using CumbucaSaas.API.Queries;
using CumbucaSaas.Infrastructure;
using Dapper;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace CumbucaSaas.API.Controllers;

/// <summary>QR Code do estudante logado. ImagemUrl: link temporário (1 hora); nulo sem QR Code.</summary>
public sealed record QrCodeViewModel(string? ImagemUrl);

/// <summary>
/// "Meu QR Code" do estudante: a foto do QR Code com que ele paga no restaurante. Só para o
/// estudante com cadastro no RU (matrícula e curso informados); sem cadastro, 409.
/// </summary>
[ApiController]
[Authorize(Policy = Perfis.Estudante)]
[Route("api/qrcode")]
public sealed class QrCodeController(
    IMediator mediator,
    IFotosPerfil fotos,
    ITenantAtual tenantAtual,
    IConfiguration configuracao) : ControllerBase
{
    private const string SemCadastro = "Informe sua matrícula e seu curso em Meu perfil antes de cadastrar o QR Code.";

    [HttpGet]
    [ProducesResponseType<QrCodeViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Obter(CancellationToken cancellationToken)
    {
        if (EstudanteLogado() is not int estudanteId)
        {
            return Conflict(new ProblemDetails { Title = SemCadastro, Status = StatusCodes.Status409Conflict });
        }

        return Ok(await LerAsync(estudanteId, cancellationToken));
    }

    /// <summary>Campo do formulário (multipart/form-data).</summary>
    public sealed class AlterarQrCodeRequest
    {
        /// <summary>Foto do QR Code: JPG, PNG ou WebP de até 2 MB.</summary>
        public IFormFile? Imagem { get; set; }
    }

    /// <summary>Guarda (ou troca) a foto do QR Code. Devolve o QR Code atualizado.</summary>
    [HttpPut]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(PerfilOptions.FotoTamanhoMaximo + 512 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = PerfilOptions.FotoTamanhoMaximo + 512 * 1024)]
    [ProducesResponseType<QrCodeViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Alterar([FromForm] AlterarQrCodeRequest request, CancellationToken cancellationToken)
    {
        if (EstudanteLogado() is not int estudanteId)
        {
            return Conflict(new ProblemDetails { Title = SemCadastro, Status = StatusCodes.Status409Conflict });
        }

        if (request.Imagem is null)
        {
            ModelState.AddModelError(nameof(AlterarQrCodeRequest.Imagem), "Escolha a foto do QR Code.");
            return ValidationProblem(ModelState);
        }

        await using var conteudo = request.Imagem.OpenReadStream();
        var resultado = await mediator.Send(
            new AlterarQrCodeCommand(
                estudanteId, new FotoEnviada(conteudo, request.Imagem.ContentType, request.Imagem.Length)),
            cancellationToken);

        return resultado.IsFailed
            ? this.ParaResposta(resultado, NoContent)
            : Ok(await LerAsync(estudanteId, cancellationToken));
    }

    /// <summary>Remove a foto do QR Code.</summary>
    [HttpDelete]
    [ProducesResponseType<QrCodeViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Remover(CancellationToken cancellationToken)
    {
        if (EstudanteLogado() is not int estudanteId)
        {
            return Conflict(new ProblemDetails { Title = SemCadastro, Status = StatusCodes.Status409Conflict });
        }

        var resultado = await mediator.Send(new AlterarQrCodeCommand(estudanteId, null), cancellationToken);
        return resultado.IsFailed
            ? this.ParaResposta(resultado, NoContent)
            : Ok(await LerAsync(estudanteId, cancellationToken));
    }

    private async Task<QrCodeViewModel> LerAsync(int estudanteId, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT "QrCodeChave" FROM "Estudantes" WHERE "Id" = @estudanteId AND "TenantId" = @tenantId
            """;

        await using var conexao = new NpgsqlConnection(
            configuracao.GetConnectionString(DependencyInjection.ConnectionStringName));
        var chave = await conexao.QuerySingleOrDefaultAsync<string?>(new CommandDefinition(
            sql, new { estudanteId, tenantId = tenantAtual.Obrigatorio() }, cancellationToken: cancellationToken));

        return new QrCodeViewModel(chave is null ? null : await fotos.LinkTemporarioAsync(chave));
    }

    private int? EstudanteLogado() =>
        int.TryParse(User.FindFirst(Perfis.ClaimEstudanteId)?.Value, out var id) ? id : null;
}
