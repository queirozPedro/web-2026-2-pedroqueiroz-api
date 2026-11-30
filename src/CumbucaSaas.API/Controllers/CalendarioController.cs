using CumbucaSaas.API.Commands;
using CumbucaSaas.API.Queries;
using MediatR;
using CumbucaSaas.API.Autenticacao;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CumbucaSaas.API.Controllers;

/// <summary>
/// Calendário do restaurante: em cada dia, o almoço e a janta com o cardápio atribuído, mais
/// produção, caixa e reservas. Todos leem; o funcionário altera e o estudante reserva.
/// </summary>
[ApiController]
[Authorize]
[Route("api/calendario")]
public sealed class CalendarioController(IMediator mediator, ICalendarioQueries queries) : ControllerBase
{
    /// <summary>Turnos do período, em ordem cronológica. Sem período, todos.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CalendarioRefeicaoViewModel>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CalendarioRefeicaoViewModel>>> Listar(
        [FromQuery] DateOnly? inicio,
        [FromQuery] DateOnly? fim,
        CancellationToken cancellationToken) =>
        Ok(await queries.ListarAsync(inicio, fim, EstudanteLogado(), cancellationToken));

    /// <summary>
    /// Turnos de um dia (ex.: /api/calendario/dia/2026-11-16), para o cardápio do dia.
    /// A data vem do front para valer o dia local, e não o UTC do servidor.
    /// </summary>
    [HttpGet("dia/{data}")]
    [ProducesResponseType<IReadOnlyList<CalendarioRefeicaoViewModel>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CalendarioRefeicaoViewModel>>> ListarDoDia(
        DateOnly data,
        CancellationToken cancellationToken) =>
        Ok(await queries.ListarAsync(data, data, EstudanteLogado(), cancellationToken));

    [HttpGet("{id:int}")]
    [ProducesResponseType<CalendarioRefeicaoViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CalendarioRefeicaoViewModel>> Obter(int id, CancellationToken cancellationToken)
    {
        var calendario = await queries.ObterPorIdAsync(id, EstudanteLogado(), cancellationToken);
        return calendario is null ? NotFound() : Ok(calendario);
    }

    /// <param name="Turno">"almoco" ou "janta".</param>
    /// <param name="Abertura">Formato "HH:mm:ss", ex.: "11:00:00".</param>
    public sealed record CalendarioRefeicaoRequest(
        DateOnly Data,
        string Turno,
        TimeOnly Abertura,
        TimeOnly Fechamento,
        string? Observacoes);

    /// <summary>Ajusta data, turno, horário ou observações de uma refeição (só pelo Swagger).</summary>
    [Authorize(Policy = Perfis.Funcionario)]
    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Atualizar(
        int id,
        CalendarioRefeicaoRequest request,
        CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(
            new AtualizarCalendarioRefeicaoCommand(
                id, request.Data, request.Turno, request.Abertura, request.Fechamento, request.Observacoes),
            cancellationToken);

        return this.ParaResposta(resultado, NoContent);
    }

    /// <param name="CardapioId">Cardápio do mesmo turno (GET /api/cardapios?turno=...).</param>
    public sealed record AtribuirCardapioRequest(int CardapioId);

    /// <summary>
    /// Atribui o cardápio ao dia (ex.: PUT /api/calendario/2026-11-25/almoco). Sem refeição
    /// nesse dia e turno, ela é criada com o horário do restaurante; com, o cardápio é trocado
    /// (409 se ela já tiver consumo ou feedback). Devolve a refeição.
    /// </summary>
    [Authorize(Policy = Perfis.Funcionario)]
    [HttpPut("{data}/{turno}")]
    [ProducesResponseType<CalendarioRefeicaoViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AtribuirCardapio(
        DateOnly data,
        string turno,
        AtribuirCardapioRequest request,
        CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(new AtribuirCardapioCommand(data, turno, request.CardapioId), cancellationToken);

        return resultado.IsFailed
            ? this.ParaResposta(resultado, NoContent)
            : Ok(await queries.ObterPorIdAsync(resultado.Value, estudanteId: null, cancellationToken));
    }

    /// <param name="Turno">"almoco" ou "janta".</param>
    /// <param name="DiasDaSemana">0 = domingo ... 6 = sábado. Ex.: [1,2,3,4,5] para os dias úteis.</param>
    /// <param name="Substituir">Troca o cardápio dos dias que já têm outro (menos os que têm consumo ou feedback).</param>
    public sealed record AtribuirCardapioPeriodoRequest(
        DateOnly Inicio,
        DateOnly Fim,
        string Turno,
        int CardapioId,
        IReadOnlyList<int>? DiasDaSemana,
        bool Substituir);

    /// <summary>
    /// Atribui o cardápio a todos os dias do período (até 120 dias) nos dias da semana
    /// escolhidos. Dias fechados ficam de fora e dias com outro cardápio só mudam com
    /// <c>substituir</c>. Devolve quantos foram atribuídos e os dias que ficaram de fora.
    /// </summary>
    [Authorize(Policy = Perfis.Funcionario)]
    [HttpPost("periodo")]
    [ProducesResponseType<ResultadoPeriodo>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AtribuirCardapioPeriodo(
        AtribuirCardapioPeriodoRequest request,
        CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(
            new AtribuirCardapioPeriodoCommand(
                request.Inicio, request.Fim, request.Turno, request.CardapioId,
                request.DiasDaSemana ?? [], request.Substituir),
            cancellationToken);

        return resultado.IsFailed ? this.ParaResposta(resultado, NoContent) : Ok(resultado.Value);
    }

    /// <summary>
    /// Tira o cardápio do dia (a refeição sai do calendário). 409 se já houver produção,
    /// caixa, consumo ou feedback.
    /// </summary>
    [Authorize(Policy = Perfis.Funcionario)]
    [HttpDelete("{data}/{turno}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> TirarCardapio(DateOnly data, string turno, CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(new TirarCardapioCommand(data, turno), cancellationToken);
        return this.ParaResposta(resultado, NoContent);
    }

    /// <param name="QuantidadeProduzida">Refeições produzidas (obrigatório, 0 ou mais).</param>
    /// <param name="QuilosProduzidos">Opcional: quilos de comida feitos (até 2 casas).</param>
    /// <param name="QuilosSobra">Opcional: quilos que sobraram (não passa do produzido).</param>
    /// <param name="PessoasAtendidas">Opcional: pessoas que comeram, contadas pela equipe.</param>
    public sealed record ProducaoRequest(
        int QuantidadeProduzida,
        string? Observacoes,
        decimal? QuilosProduzidos = null,
        decimal? QuilosSobra = null,
        int? PessoasAtendidas = null);

    /// <summary>Cria ou corrige a produção do turno (tela "Registro diário").</summary>
    [Authorize(Policy = Perfis.Funcionario)]
    [HttpPut("{id:int}/producao")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RegistrarProducao(
        int id,
        ProducaoRequest request,
        CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(
            new RegistrarProducaoCommand(
                id, request.QuantidadeProduzida, request.Observacoes,
                request.QuilosProduzidos, request.QuilosSobra, request.PessoasAtendidas),
            cancellationToken);

        return this.ParaResposta(resultado, NoContent);
    }

    public sealed record CaixaRequest(decimal ValorDinheiro, decimal ValorPix);

    /// <summary>Fecha (ou corrige) o caixa do turno. Exige cardápio atribuído (senão 409).</summary>
    [Authorize(Policy = Perfis.Funcionario)]
    [HttpPut("{id:int}/caixa")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> FecharCaixa(
        int id,
        CaixaRequest request,
        CancellationToken cancellationToken)
    {
        var resultado = await mediator.Send(
            new FecharCaixaCommand(id, request.ValorDinheiro, request.ValorPix),
            cancellationToken);

        return this.ParaResposta(resultado, NoContent);
    }

    /// <summary>
    /// O estudante logado avisa que vai comer nesta refeição (até a abertura do turno).
    /// Repetir não dá erro. Devolve a refeição atualizada.
    /// </summary>
    [Authorize(Policy = Perfis.Estudante)]
    [HttpPut("{id:int}/reserva")]
    [ProducesResponseType<CalendarioRefeicaoViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reservar(int id, CancellationToken cancellationToken)
    {
        if (EstudanteLogado() is not { } estudanteId)
        {
            return SemCadastroNoRu();
        }

        var resultado = await mediator.Send(new ReservarRefeicaoCommand(estudanteId, id), cancellationToken);
        return resultado.IsFailed
            ? this.ParaResposta(resultado, NoContent)
            : Ok(await queries.ObterPorIdAsync(id, estudanteId, cancellationToken));
    }

    /// <summary>O estudante logado cancela a reserva (até a abertura do turno). Devolve a refeição atualizada.</summary>
    [Authorize(Policy = Perfis.Estudante)]
    [HttpDelete("{id:int}/reserva")]
    [ProducesResponseType<CalendarioRefeicaoViewModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelarReserva(int id, CancellationToken cancellationToken)
    {
        if (EstudanteLogado() is not { } estudanteId)
        {
            return SemCadastroNoRu();
        }

        var resultado = await mediator.Send(new CancelarReservaCommand(estudanteId, id), cancellationToken);
        return resultado.IsFailed
            ? this.ParaResposta(resultado, NoContent)
            : Ok(await queries.ObterPorIdAsync(id, estudanteId, cancellationToken));
    }

    /// <summary>Id do Estudante ligado ao usuário logado (só estudantes com cadastro no RU).</summary>
    private int? EstudanteLogado() =>
        int.TryParse(User.FindFirst(Perfis.ClaimEstudanteId)?.Value, out var id) ? id : null;

    private ObjectResult SemCadastroNoRu() =>
        Problem(
            detail: "Informe sua matrícula e seu curso em Meu perfil para usar esta função.",
            statusCode: StatusCodes.Status409Conflict,
            title: "Conflito");
}
