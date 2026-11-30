using CumbucaSaas.Domain.Events;
using CumbucaSaas.Domain.SeedWork;

namespace CumbucaSaas.Domain.Aggregates.FeedbackAggregate;

/// <summary>
/// Feedback de um estudante: sobre uma refeição servida (dia + turno do calendário, e por ela
/// o cardápio), com uma avaliação (1 a 5) para cada categoria, ou **geral** sobre o RU (sem
/// refeição e sem notas, só o assunto e o comentário).
/// </summary>
public class Feedback : AggregateRoot, IPertenceAoTenant
{
    public const int ComentarioTamanhoMaximo = 2000;

    private readonly List<Avaliacao> _avaliacoes = [];
    private readonly List<RespostaFeedback> _respostas = [];

    // Usado pelo EF Core.
    private Feedback()
    {
        Comentario = null!;
        Status = null!;
    }

    private Feedback(int estudanteId, int? calendarioRefeicaoId, DateOnly data, int categoriaFeedbackId, string comentario)
    {
        EstudanteId = estudanteId;
        CalendarioRefeicaoId = calendarioRefeicaoId;
        Data = data;
        CategoriaFeedbackId = categoriaFeedbackId;
        Comentario = comentario;
        Status = StatusFeedback.Novo;
    }

    /// <summary>Restaurante dono do registro (preenchido pelo DbContext ao gravar).</summary>
    public int TenantId { get; private set; }

    public int EstudanteId { get; private set; }

    /// <summary>Refeição avaliada. Nula no feedback geral (e nos de antes dos cardápios).</summary>
    public int? CalendarioRefeicaoId { get; private set; }

    /// <summary>Dia em que o feedback foi enviado (a data da refeição é a do calendário).</summary>
    public DateOnly Data { get; private set; }

    /// <summary>Assunto do feedback (tabela CategoriasFeedback).</summary>
    public int CategoriaFeedbackId { get; private set; }

    public string Comentario { get; private set; }

    public StatusFeedback Status { get; private set; }

    /// <summary>Feedback geral sobre o RU, sem refeição.</summary>
    public bool Geral => CalendarioRefeicaoId is null;

    public IReadOnlyCollection<Avaliacao> Avaliacoes => _avaliacoes.AsReadOnly();

    /// <summary>Respostas da equipe, da mais antiga para a mais nova.</summary>
    public IReadOnlyCollection<RespostaFeedback> Respostas => _respostas.AsReadOnly();

    /// <summary>
    /// Estudante avalia uma refeição com nota para cada critério do assunto
    /// (<see cref="CategoriaAvaliacao.DoAssunto"/>), nem mais nem menos: o dashboard calcula a
    /// média de cada critério sobre os feedbacks que o avaliaram.
    /// </summary>
    public static Feedback Enviar(
        int estudanteId,
        int calendarioRefeicaoId,
        DateOnly data,
        int categoriaFeedbackId,
        string comentario,
        IReadOnlyDictionary<CategoriaAvaliacao, int> notas)
    {
        if (string.IsNullOrWhiteSpace(comentario))
        {
            throw new DomainException("Escreva o comentário do feedback.");
        }

        var criterios = CategoriaAvaliacao.DoAssunto(categoriaFeedbackId);
        var faltando = criterios.Where(c => !notas.ContainsKey(c)).ToList();
        if (faltando.Count > 0)
        {
            throw new DomainException($"Faltam notas para: {string.Join(", ", faltando)}.");
        }

        var sobrando = notas.Keys.Where(c => !criterios.Contains(c)).ToList();
        if (sobrando.Count > 0)
        {
            throw new DomainException(
                $"Este assunto não avalia: {string.Join(", ", sobrando)}. Critérios dele: {string.Join(", ", criterios)}.");
        }

        var feedback = new Feedback(estudanteId, calendarioRefeicaoId, data, categoriaFeedbackId, comentario.Trim());
        foreach (var (categoria, nota) in notas)
        {
            feedback.Avaliar(categoria, nota);
        }

        return feedback;
    }

    /// <summary>
    /// Feedback geral sobre o RU (estrutura, atendimento, sugestões...): sem refeição e sem
    /// notas, então não entra nas médias de avaliação do dashboard.
    /// </summary>
    public static Feedback EnviarGeral(int estudanteId, DateOnly data, int categoriaFeedbackId, string comentario)
    {
        if (string.IsNullOrWhiteSpace(comentario))
        {
            throw new DomainException("Escreva o comentário do feedback.");
        }

        return new Feedback(estudanteId, calendarioRefeicaoId: null, data, categoriaFeedbackId, comentario.Trim());
    }

    private void Avaliar(CategoriaAvaliacao categoria, int nota)
    {
        if (_avaliacoes.Any(a => a.Categoria == categoria))
        {
            throw new DomainException($"A categoria '{categoria}' já foi avaliada neste feedback.");
        }

        _avaliacoes.Add(new Avaliacao(categoria, nota));
    }

    /// <summary>
    /// Um funcionário responde ao estudante. Feedback ainda "novo" passa a "em_analise"
    /// (alguém da equipe já olhou); os outros status ficam como estão.
    /// </summary>
    public RespostaFeedback Responder(int usuarioId, string texto, DateTime agoraUtc)
    {
        var resposta = new RespostaFeedback(usuarioId, texto, agoraUtc);
        _respostas.Add(resposta);

        if (Status == StatusFeedback.Novo)
        {
            AlterarStatus(StatusFeedback.EmAnalise);
        }

        return resposta;
    }

    public void AlterarStatus(StatusFeedback novoStatus)
    {
        if (Status == novoStatus)
        {
            return;
        }

        var anterior = Status;
        Status = novoStatus;
        AddDomainEvent(new StatusFeedbackAlteradoDomainEvent(Id, anterior, novoStatus));
    }
}
