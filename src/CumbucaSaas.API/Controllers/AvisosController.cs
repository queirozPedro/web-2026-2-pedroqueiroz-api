using CumbucaSaas.API.Autenticacao;
using CumbucaSaas.API.Commands;
using CumbucaSaas.API.Queries;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CumbucaSaas.API.Controllers;

/// <summary>
/// Avisos do restaurante. Todos veem os vigentes; o funcionário vê todos, publica, edita e
/// exclui. Mudanças avisam os fronts pelo WebSocket ("avisos-atualizados").
/// </summary>
[ApiController]
[Authorize]
[Route("api/avisos")]
public sealed class AvisosController(IMediator mediator, IAvisoQueries queries) : ControllerBase
{
    /// <summary>Vigentes hoje (sem expiração ou que expiram hoje ou depois), do mais recente para o mais antigo.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AvisoViewModel>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AvisoViewModel>>> ListarVigentes(CancellationToken cancellationToken) =>
        Ok(await queries.ListarAsync(HoraLocal.Hoje, somenteVigentes: true, cancellationToken));

    /// <summary>Todos, inclusive os expirados (tela do funcionário).</summary>
    [Authorize(Policy = Perfis.Funcionario)]
    [HttpGet("todos")]
    [ProducesResponseType<IReadOnlyList<AvisoViewModel>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AvisoViewModel>>> ListarTodos(CancellationToken cancellationToken) =>
        Ok(await queries.ListarAsync(HoraLocal.Hoje, somenteVigentes: false, cancellationToken));

    [Authorize(Policy = Perfis.Funcionario)]
    [HttpGet("{id:int}")]
    [ProducesResponseType<AvisoViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AvisoViewModel>> Obter(int id, CancellationToken cancellationToken)
    {
        var aviso = await queries.ObterPorIdAsync(id, HoraLocal.Hoje, cancellationToken);
        return aviso is null ? NotFound() : Ok(aviso);
    }

    /// <param name="ExpiraEm">Último dia em que aparece ("YYYY-MM-DD"); nulo = sem prazo.</param>
    public sealed record AvisoRequest(string Titulo, string Mensagem, DateOnly? ExpiraEm);

    [Authorize(Policy = Perfis.Funcionario)]
    [HttpPost]
    [ProducesResponseType<AvisoViewModel>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Criar(AvisoRequest request, CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(
            new CriarAvisoCommand(request.Titulo, request.Mensagem, request.ExpiraEm),
            cancellationToken);

        if (resultado.IsFailed)
        {
            return this.ParaResposta(resultado, NoContent);
        }

        return CreatedAtAction(
            nameof(Obter),
            new { id = resultado.Value },
            await queries.ObterPorIdAsync(resultado.Value, HoraLocal.Hoje, cancellationToken));
    }

    [Authorize(Policy = Perfis.Funcionario)]
    [HttpPut("{id:int}")]
    [ProducesResponseType<AvisoViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Atualizar(int id, AvisoRequest request, CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(
            new AtualizarAvisoCommand(id, request.Titulo, request.Mensagem, request.ExpiraEm),
            cancellationToken);

        return resultado.IsFailed
            ? this.ParaResposta(resultado, NoContent)
            : Ok(await queries.ObterPorIdAsync(id, HoraLocal.Hoje, cancellationToken));
    }

    [Authorize(Policy = Perfis.Funcionario)]
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Remover(int id, CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(new RemoverAvisoCommand(id), cancellationToken);
        return this.ParaResposta(resultado, NoContent);
    }
}
