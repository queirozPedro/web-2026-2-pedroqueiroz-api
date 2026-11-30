using CumbucaSaas.API.Autenticacao;
using CumbucaSaas.API.Commands;
using CumbucaSaas.API.Queries;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CumbucaSaas.API.Controllers;

/// <summary>
/// Pratos do restaurante, com os alergênicos. Os cardápios são montados com eles
/// (PratoIds em /api/cardapios).
/// </summary>
[ApiController]
[Authorize(Policy = Perfis.Funcionario)]
[Route("api/pratos")]
public sealed class PratosController(IMediator mediator, IPratoQueries queries) : ControllerBase
{
    /// <summary>Por tipo (na ordem da refeição, proteína primeiro) e nome.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<PratoViewModel>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PratoViewModel>>> Listar(CancellationToken cancellationToken) =>
        Ok(await queries.ListarAsync(cancellationToken));

    [HttpGet("{id:int}")]
    [ProducesResponseType<PratoViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PratoViewModel>> Obter(int id, CancellationToken cancellationToken)
    {
        var prato = await queries.ObterPorIdAsync(id, cancellationToken);
        return prato is null ? NotFound() : Ok(prato);
    }

    /// <summary>Alergênicos possíveis (Ids usados no prato).</summary>
    [HttpGet("/api/alergenos")]
    [ProducesResponseType<IReadOnlyList<AlergenoViewModel>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AlergenoViewModel>>> ListarAlergenos(CancellationToken cancellationToken) =>
        Ok(await queries.ListarAlergenosAsync(cancellationToken));

    /// <param name="Tipo">"proteina", "proteina_vegetariana", "guarnicao", "salada", "sobremesa", "bebida" ou "outros".</param>
    /// <param name="AlergenoIds">Ids de GET /api/alergenos (lista vazia se não tiver).</param>
    public sealed record PratoRequest(string Nome, string Tipo, string? Descricao, IReadOnlyList<int> AlergenoIds);

    [HttpPost]
    [ProducesResponseType<PratoViewModel>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Criar(PratoRequest request, CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(
            new CriarPratoCommand(request.Nome, request.Tipo, request.Descricao, request.AlergenoIds),
            cancellationToken);

        if (resultado.IsFailed)
        {
            return this.ParaResposta(resultado, NoContent);
        }

        return CreatedAtAction(
            nameof(Obter),
            new { id = resultado.Value },
            await queries.ObterPorIdAsync(resultado.Value, cancellationToken));
    }

    /// <summary>Altera o prato (vale para todos os cardápios em que ele está).</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType<PratoViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Atualizar(int id, PratoRequest request, CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(
            new AtualizarPratoCommand(id, request.Nome, request.Tipo, request.Descricao, request.AlergenoIds),
            cancellationToken);

        return resultado.IsFailed
            ? this.ParaResposta(resultado, NoContent)
            : Ok(await queries.ObterPorIdAsync(id, cancellationToken));
    }

    /// <summary>Exclui o prato. Se ele estiver em algum cardápio, devolve 409.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Remover(int id, CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(new RemoverPratoCommand(id), cancellationToken);
        return this.ParaResposta(resultado, NoContent);
    }
}
