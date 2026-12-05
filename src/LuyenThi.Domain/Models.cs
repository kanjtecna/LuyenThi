namespace LuyenThi.Domain;

public sealed class QuestionBank
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? OwnerId { get; set; }
    public string Name { get; set; } = "";
    public string Topic { get; set; } = "";
    public List<Question> Questions { get; set; } = [];
}

public sealed class Question
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Prompt { get; set; } = "";
    public List<string> Options { get; set; } = [];
    public int CorrectOptionIndex { get; set; }
    public string Explanation { get; set; } = "";
}

public sealed class ExamPaper
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? OwnerId { get; set; }
    public string Name { get; set; } = "Đề luyện tập";
    public List<Guid> SourceBankIds { get; set; } = [];
    public int DurationMinutes { get; set; } = 30;
    public decimal PointsPerQuestion { get; set; } = 1m;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsArchived { get; set; }
    public List<PaperQuestion> Questions { get; set; } = [];
}

public sealed class PaperQuestion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SourceQuestionId { get; set; }
    public string Prompt { get; set; } = "";
    public List<string> Options { get; set; } = [];
    public int CorrectOptionIndex { get; set; }
    public string Explanation { get; set; } = "";
    public decimal Points { get; set; } = 1m;
}

public sealed class ExamAttempt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ExamPaperId { get; set; }
    public string ParticipantName { get; set; } = "";
    public string ParticipantCode { get; set; } = "";
    public string ClassName { get; set; } = "";
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SubmittedAt { get; set; }
    public Dictionary<Guid, int> Answers { get; set; } = [];
    public HashSet<Guid> SkippedQuestionIds { get; set; } = [];
    public decimal Score { get; set; }
    public string AccessToken { get; set; } = "";
    public bool IsSubmitted => SubmittedAt is not null;
}

public sealed class AiQuestionDraft
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BankId { get; set; }
    public Question Question { get; set; } = new();
    public string ReviewState { get; set; } = "Pending";
}

public sealed class AppState
{
    public List<QuestionBank> Banks { get; set; } = [];
    public List<ExamPaper> Papers { get; set; } = [];
    public List<ExamAttempt> Attempts { get; set; } = [];
    public List<AiQuestionDraft> AiDrafts { get; set; } = [];
}

public sealed record ParticipantInfo(string Name, string Code, string ClassName);
public sealed record PaperSource(Guid BankId, int QuestionCount, decimal PointsPerQuestion);
public sealed record PaperSetup(string Name, IReadOnlyList<PaperSource> Sources, int DurationMinutes, bool Shuffle);
public sealed record StartedAttempt(Guid AttemptId, string AccessToken);
