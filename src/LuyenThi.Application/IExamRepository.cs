using LuyenThi.Domain;

namespace LuyenThi.Application;

public interface IExamRepository
{
    Task<AppState> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AppState state, CancellationToken cancellationToken = default);
    Task InsertBankAsync(QuestionBank bank, CancellationToken cancellationToken = default);
    Task UpdateBankAsync(Guid bankId, string name, string topic, CancellationToken cancellationToken = default);
    Task DeleteBankAsync(Guid bankId, CancellationToken cancellationToken = default);
    Task InsertQuestionsAsync(Guid bankId, IReadOnlyList<Question> questions, CancellationToken cancellationToken = default);
    Task UpdateQuestionAsync(Question question, CancellationToken cancellationToken = default);
    Task DeleteQuestionAsync(Guid bankId, Guid questionId, CancellationToken cancellationToken = default);
    Task InsertPaperAsync(ExamPaper paper, CancellationToken cancellationToken = default);
    Task UpdatePaperAsync(Guid paperId, string name, int durationMinutes, CancellationToken cancellationToken = default);
    Task ArchivePaperAsync(Guid paperId, CancellationToken cancellationToken = default);
    Task InsertAttemptAsync(ExamAttempt attempt, CancellationToken cancellationToken = default);
    Task UpdateAttemptAsync(ExamAttempt attempt, CancellationToken cancellationToken = default);
    Task DeleteAttemptAsync(Guid attemptId, CancellationToken cancellationToken = default);
    Task InsertAiDraftsAsync(IReadOnlyList<AiQuestionDraft> drafts, CancellationToken cancellationToken = default);
    Task UpdateAiDraftStateAsync(Guid draftId, string reviewState, Question? acceptedQuestion = null, Guid? acceptedBankId = null, CancellationToken cancellationToken = default);
}

public interface IQuestionGenerator
{
    Task<IReadOnlyList<Question>> GenerateAsync(QuestionBank bank, int count, CancellationToken cancellationToken = default);
}

public interface IExamService
{
    Task<AppState> GetStateAsync(Guid actorId);
    Task<AppState> GetPublicCatalogAsync();
    Task<ExamPaper?> GetPaperForExamAsync(Guid paperId);
    Task<ExamPaper?> GetPaperForReviewAsync(Guid attemptId, string? accessToken = null, Guid? actorId = null);
    Task<Guid> CreateBankAsync(Guid actorId, string name, string topic);
    Task UpdateBankAsync(Guid actorId, Guid bankId, string name, string topic);
    Task DeleteBankAsync(Guid actorId, Guid bankId);
    Task<Guid> AddQuestionAsync(Guid actorId, Guid bankId, Question question);
    Task UpdateQuestionAsync(Guid actorId, Guid bankId, Question question);
    Task DeleteQuestionAsync(Guid actorId, Guid bankId, Guid questionId);
    Task<int> ImportQuestionsAsync(Guid actorId, Guid bankId, string csv);
    Task<Guid> CreatePaperAsync(Guid actorId, PaperSetup setup);
    Task UpdatePaperAsync(Guid actorId, Guid paperId, string name, int durationMinutes);
    Task DeletePaperAsync(Guid actorId, Guid paperId);
    Task<StartedAttempt> StartAttemptAsync(Guid paperId, ParticipantInfo participant);
    Task<ExamAttempt?> GetAttemptAsync(Guid attemptId, string? accessToken = null, Guid? actorId = null);
    Task SaveAnswerAsync(Guid attemptId, Guid questionId, int optionIndex, string? accessToken = null);
    Task MarkSkippedAsync(Guid attemptId, Guid questionId, string? accessToken = null);
    Task SubmitAsync(Guid attemptId, string? accessToken = null);
    Task DeleteAttemptAsync(Guid actorId, Guid attemptId);
    Task GenerateAiDraftsAsync(Guid actorId, Guid bankId, int count);
    Task ReviewAiDraftAsync(Guid actorId, Guid draftId, bool accept);
}

public interface IExamAccessPolicy
{
    Task EnsureAuthenticatedAsync(Guid actorId);
    Task<bool> IsAdministratorAsync(Guid actorId);
    Task EnsureCanManageAsync(Guid actorId, Guid? ownerId);
}
