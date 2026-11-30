namespace CumbucaSaas.API.Observabilidade;

/// <summary>
/// Ids fixos dos eventos de log da API, para filtrar no CloudWatch sem depender do texto
/// (ex.: <c>filter EventId.Id = 1003</c>). Faixas:
/// <list type="bullet">
/// <item>1xxx: requisições HTTP (início do pipeline, erros não tratados).</item>
/// <item>2xxx: commands do MediatR.</item>
/// <item>3xxx: autenticação, acesso e perfis.</item>
/// <item>4xxx: integrações com a AWS (Cognito, S3, DynamoDB, WebSocket).</item>
/// <item>5xxx: regras de negócio que vale acompanhar (cadastros, períodos...).</item>
/// <item>6xxx: assistente (chat com o Gemini).</item>
/// <item>9xxx: inicialização e configuração.</item>
/// </list>
/// Ao criar um evento novo, use o próximo número livre da faixa e documente em docs/LOGS.md.
/// </summary>
public static class EventosLog
{
    // 1xxx: requisições
    public static readonly EventId RequisicaoConcluida = new(1000, nameof(RequisicaoConcluida));
    public static readonly EventId RequisicaoComErroDoCliente = new(1001, nameof(RequisicaoComErroDoCliente));
    public static readonly EventId RequisicaoLenta = new(1002, nameof(RequisicaoLenta));
    public static readonly EventId ErroNaoTratado = new(1003, nameof(ErroNaoTratado));
    public static readonly EventId RegraDeDominioViolada = new(1004, nameof(RegraDeDominioViolada));
    public static readonly EventId RequisicaoCancelada = new(1005, nameof(RequisicaoCancelada));

    // 2xxx: commands
    public static readonly EventId ComandoConcluido = new(2000, nameof(ComandoConcluido));
    public static readonly EventId ComandoRecusado = new(2001, nameof(ComandoRecusado));
    public static readonly EventId ComandoLento = new(2002, nameof(ComandoLento));

    // 3xxx: autenticação e acesso
    public static readonly EventId TokenRecusado = new(3000, nameof(TokenRecusado));
    public static readonly EventId TokenExpirado = new(3001, nameof(TokenExpirado));
    public static readonly EventId AcessoNegado = new(3002, nameof(AcessoNegado));
    public static readonly EventId PrimeiroAcesso = new(3003, nameof(PrimeiroAcesso));
    public static readonly EventId LoginSemPerfil = new(3004, nameof(LoginSemPerfil));
    public static readonly EventId EstudanteVinculado = new(3005, nameof(EstudanteVinculado));
    public static readonly EventId FalhaAoRegistrarAcesso = new(3006, nameof(FalhaAoRegistrarAcesso));
    public static readonly EventId PerfilEscolhido = new(3007, nameof(PerfilEscolhido));

    // 4xxx: integrações
    public static readonly EventId CognitoContaCriada = new(4000, nameof(CognitoContaCriada));
    public static readonly EventId CognitoFalha = new(4001, nameof(CognitoFalha));
    public static readonly EventId CognitoContaOrfa = new(4002, nameof(CognitoContaOrfa));
    public static readonly EventId S3FotoEnviada = new(4010, nameof(S3FotoEnviada));
    public static readonly EventId S3Falha = new(4011, nameof(S3Falha));
    public static readonly EventId S3FotoNaoApagada = new(4012, nameof(S3FotoNaoApagada));
    public static readonly EventId DynamoFalha = new(4020, nameof(DynamoFalha));
    public static readonly EventId DynamoPerfilInvalido = new(4021, nameof(DynamoPerfilInvalido));
    public static readonly EventId WebSocketEnviado = new(4030, nameof(WebSocketEnviado));
    public static readonly EventId WebSocketFalha = new(4031, nameof(WebSocketFalha));
    public static readonly EventId WebSocketDesligado = new(4032, nameof(WebSocketDesligado));

    // 5xxx: negócio
    public static readonly EventId EstudanteCadastradoPeloPerfil = new(5000, nameof(EstudanteCadastradoPeloPerfil));
    public static readonly EventId EstudanteAtualizadoPeloPerfil = new(5001, nameof(EstudanteAtualizadoPeloPerfil));
    public static readonly EventId CardapioAtribuidoNoPeriodo = new(5010, nameof(CardapioAtribuidoNoPeriodo));
    public static readonly EventId FuncionarioCadastrado = new(5020, nameof(FuncionarioCadastrado));

    // 6xxx: assistente
    public static readonly EventId AssistenteResposta = new(6000, nameof(AssistenteResposta));
    public static readonly EventId AssistenteConsulta = new(6001, nameof(AssistenteConsulta));
    public static readonly EventId GeminiFalha = new(6002, nameof(GeminiFalha));
    public static readonly EventId GeminiChamada = new(6003, nameof(GeminiChamada));
    public static readonly EventId AssistenteNaoConfigurado = new(6004, nameof(AssistenteNaoConfigurado));
    public static readonly EventId AssistenteTempoEsgotado = new(6005, nameof(AssistenteTempoEsgotado));
    public static readonly EventId AssistenteLimiteRodadas = new(6006, nameof(AssistenteLimiteRodadas));
    public static readonly EventId AssistenteSemResposta = new(6007, nameof(AssistenteSemResposta));
    public static readonly EventId HistoricoChatFalha = new(6010, nameof(HistoricoChatFalha));
    public static readonly EventId HistoricoChatLimpo = new(6011, nameof(HistoricoChatLimpo));

    // 9xxx: inicialização
    public static readonly EventId ApiIniciada = new(9000, nameof(ApiIniciada));
    public static readonly EventId ConfiguracaoIncompleta = new(9001, nameof(ConfiguracaoIncompleta));
    public static readonly EventId SaudeComProblema = new(9010, nameof(SaudeComProblema));
}

/// <summary>
/// Marca commands que rodam em toda requisição (como o registro de acesso): o sucesso deles
/// vai para o log só em Debug, para não encher o CloudWatch. Falhas continuam aparecendo.
/// </summary>
public interface ISemLogDeSucesso
{
}
