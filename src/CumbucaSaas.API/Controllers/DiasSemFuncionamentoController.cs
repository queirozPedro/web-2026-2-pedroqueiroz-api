using CumbucaSaas.API.Autenticacao;
using CumbucaSaas.API.Commands;
using CumbucaSaas.API.Queries;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CumbucaSaas.API.Controllers;

/// <summary>
/// Dias (ou turnos) em que o restaurante não abre. Todos leem (o calendário mostra o motivo);
/// só o funcionário fecha e reabre.
/// </summary>
[ApiController]
[Authorize]
[Route("api/dias-sem-funcionamento")]
public sealed class DiasSemFuncionamentoController(IMediator mediator, IDiaSemFuncionamentoQueries queries)
    : ControllerBase
{
    /// <summary>Em ordem de data; ?inicio=&amp;fim= filtram.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DiaSemFuncionamentoViewModel>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DiaSemFuncionamentoViewModel>>> Listar(
        [FromQuery] DateOnly? inicio,
        [FromQuery] DateOnly? fim,
        CancellationToken cancellationToken) =>
        Ok(await queries.ListarAsync(inicio, fim, cancellationToken));

    /// <param name="Turno">"almoco", "janta" ou nulo/vazio para o dia inteiro.</param>
    public sealed record FecharDiaRequest(DateOnly Data, string? Turno, string Motivo);

    /// <summary>Fecha o dia ou um turno. 409 se já tiver cardápio no calendário ou já estiver fechado.</summary>
    [Authorize(Policy = Perfis.Funcionario)]
    [HttpPost]
    [ProducesResponseType<CriadoResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Fechar(FecharDiaRequest request, CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(
            new FecharDiaCommand(request.Data, request.Turno, request.Motivo),
            cancellationToken);

        return this.ParaResposta(resultado, () =>
            Created($"/api/dias-sem-funcionamento/{resultado.Value}", new CriadoResponse(resultado.Value)));
    }

    /// <summary>Reabre (exclui o fechamento).</summary>
    [Authorize(Policy = Perfis.Funcionario)]
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Reabrir(int id, CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(new ReabrirDiaCommand(id), cancellationToken);
        return this.ParaResposta(resultado, NoContent);
    }
}
