namespace CumbucaSaas.API.Queries;

/*
 * Formato de leitura consumido pelo front (dashboard.models.ts). Datas saem como
 * "YYYY-MM-DD" e turno/status/notas usam os Names das Enumerations do domínio.
 */

/// <summary>Um turno de um dia: junta Produção, Registros de Consumo e Pagamentos/Caixa.</summary>
public sealed record RegistroTurnoViewModel(
    DateOnly Data,
    string Turno,
    int Produzido,
    int Servido,
    int Excedente,
    int Estudantes,
    int Externos,
    double Dinheiro,
    double Pix,
    double Estimado,
    double Real,
    IReadOnlyList<int> FluxoPorHora);

/// <summary>
/// Data: dia em que o feedback foi enviado. Refeicao: a refeição avaliada (nula nos
/// feedbacks de antes dos cardápios). Respostas: da equipe, da mais antiga para a mais nova.
/// </summary>
public sealed record FeedbackViewModel(
    int Id,
    DateOnly Data,
    string Status,
    string Categoria,
    string Comentario,
    IReadOnlyDictionary<string, int> Notas,
    RefeicaoAvaliadaViewModel? Refeicao,
    IReadOnlyList<RespostaFeedbackViewModel> Respostas);

/// <summary>Resposta da equipe a um feedback. CriadaEm em UTC; Autor: nome do funcionário (ou e-mail).</summary>
public sealed record RespostaFeedbackViewModel(int Id, string Texto, DateTime CriadaEm, string Autor);

/// <summary>Refeição do calendário avaliada no feedback. Turno: "almoco" ou "janta".</summary>
public sealed record RefeicaoAvaliadaViewModel(int Id, DateOnly Data, string Turno, string? Cardapio);

public sealed record DashboardViewModel(
    IReadOnlyList<RegistroTurnoViewModel> Registros,
    IReadOnlyList<FeedbackViewModel> Feedbacks);
