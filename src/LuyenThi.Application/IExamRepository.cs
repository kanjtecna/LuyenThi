using LuyenThi.Domain;

namespace LuyenThi.Application;

public interface IExamRepository
{
    Task<AppState> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AppState state, CancellationToken cancellationToken = default);
}

public interface IQuestionGenerator
{
    Task<IReadOnlyList<Question>> GenerateAsync(QuestionBank bank, int count, CancellationToken cancellationToken = default);
}

public interface IExamService
{
    Task<AppState> GetStateAsync(Guid actorId);
    Task<AppState> GetPublicCatalogAsync();
    Task<ExamPaper?> GetPaperAsync(Guid paperId);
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
    Task<Guid> StartAttemptAsync(Guid paperId, ParticipantInfo participant);
    Task<ExamAttempt?> GetAttemptAsync(Guid attemptId);
    Task SaveAnswerAsync(Guid attemptId, Guid questionId, int optionIndex);
    Task MarkSkippedAsync(Guid attemptId, Guid questionId);
    Task SubmitAsync(Guid attemptId);
    Task GenerateAiDraftsAsync(Guid actorId, Guid bankId, int count);
    Task ReviewAiDraftAsync(Guid actorId, Guid draftId, bool accept);
}

public interface IExamAccessPolicy
{
    Task EnsureAuthenticatedAsync(Guid actorId);
    Task<bool> IsAdministratorAsync(Guid actorId);
    Task EnsureCanManageAsync(Guid actorId, Guid? ownerId);
}
