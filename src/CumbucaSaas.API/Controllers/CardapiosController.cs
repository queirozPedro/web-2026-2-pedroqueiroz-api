using CumbucaSaas.API.Autenticacao;
using CumbucaSaas.API.Commands;
using CumbucaSaas.API.Queries;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CumbucaSaas.API.Controllers;

/// <summary>
/// Cardápios do restaurante (almoço ou janta), criados à parte e atribuídos aos dias no
/// calendário (PUT /api/calendario/{data}/{turno}).
/// </summary>
[ApiController]
[Authorize(Policy = Perfis.Funcionario)]
[Route("api/cardapios")]
public sealed class CardapiosController(IMediator mediator, ICardapioQueries queries) : ControllerBase
{
    /// <summary>Em ordem alfabética; ?turno=almoco (ou janta) filtra.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CardapioViewModel>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CardapioViewModel>>> Listar(
        [FromQuery] string? turno,
        CancellationToken cancellationToken) =>
        Ok(await queries.ListarAsync(turno, cancellationToken));

    [HttpGet("{id:int}")]
    [ProducesResponseType<CardapioViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CardapioViewModel>> Obter(int id, CancellationToken cancellationToken)
    {
        var cardapio = await queries.ObterPorIdAsync(id, cancellationToken);
        return cardapio is null ? NotFound() : Ok(cardapio);
    }

    /// <param name="Turno">"almoco" ou "janta" (não muda depois).</param>
    /// <param name="PratoIds">Pratos de GET /api/pratos, na ordem em que aparecem.</param>
    public sealed record CriarCardapioRequest(
        string Nome,
        string Turno,
        IReadOnlyList<int> PratoIds,
        string CategoriaNutricional);

    [HttpPost]
    [ProducesResponseType<CardapioViewModel>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Criar(CriarCardapioRequest request, CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(
            new CriarCardapioCommand(request.Nome, request.Turno, request.PratoIds, request.CategoriaNutricional),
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

    /// <param name="PratoIds">Pratos de GET /api/pratos, na ordem em que aparecem.</param>
    public sealed record AtualizarCardapioRequest(string Nome, IReadOnlyList<int> PratoIds, string CategoriaNutricional);

    /// <summary>Altera nome, pratos e categoria (vale para todos os dias em que o cardápio está).</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType<CardapioViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Atualizar(
        int id,
        AtualizarCardapioRequest request,
        CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(
            new AtualizarCardapioCommand(id, request.Nome, request.PratoIds, request.CategoriaNutricional),
            cancellationToken);

        return resultado.IsFailed
            ? this.ParaResposta(resultado, NoContent)
            : Ok(await queries.ObterPorIdAsync(id, cancellationToken));
    }

    /// <summary>Exclui o cardápio. Se ele estiver em algum dia do calendário, devolve 409.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Remover(int id, CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(new RemoverCardapioCommand(id), cancellationToken);
        return this.ParaResposta(resultado, NoContent);
    }
}
