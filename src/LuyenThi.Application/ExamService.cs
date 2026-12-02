using System.Security.Cryptography;
using System.Text;
using LuyenThi.Domain;

namespace LuyenThi.Application;

public sealed class ExamService(IExamRepository repository, IQuestionGenerator questionGenerator, IExamAccessPolicy accessPolicy) : IExamService
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private AppState? state;

    private async Task<AppState> StateAsync()
    {
        if (state is not null) return state;
        await gate.WaitAsync();
        try { state ??= await repository.LoadAsync(); }
        finally { gate.Release(); }
        return state;
    }

    private async Task MutateAsync(Func<AppState, Task> change)
    {
        await gate.WaitAsync();
        try
        {
            state ??= await repository.LoadAsync();
            await change(state);
        }
        catch
        {
            state = null;
            throw;
        }
        finally { gate.Release(); }
    }

    public async Task<AppState> GetStateAsync(Guid actorId)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        var current = await StateAsync();
        if (await accessPolicy.IsAdministratorAsync(actorId)) return current;

        var ownedPaperIds = current.Papers.Where(paper => paper.OwnerId == actorId).Select(paper => paper.Id).ToHashSet();
        var ownedBankIds = current.Banks.Where(bank => bank.OwnerId == actorId).Select(bank => bank.Id).ToHashSet();
        var visibleBankIds = current.Banks.Where(bank => bank.OwnerId == actorId || bank.OwnerId is null).Select(bank => bank.Id).ToHashSet();
        return new AppState
        {
            Banks = current.Banks.Where(bank => visibleBankIds.Contains(bank.Id)).ToList(),
            Papers = current.Papers.Where(paper => ownedPaperIds.Contains(paper.Id)).ToList(),
            Attempts = current.Attempts.Where(attempt => ownedPaperIds.Contains(attempt.ExamPaperId)).ToList(),
            AiDrafts = current.AiDrafts.Where(draft => ownedBankIds.Contains(draft.BankId)).ToList()
        };
    }

    public async Task<AppState> GetPublicCatalogAsync()
    {
        var current = await StateAsync();
        return new AppState
        {
            Banks = current.Banks.Select(bank => new QuestionBank { Id = bank.Id, Name = bank.Name, Topic = bank.Topic, OwnerId = bank.OwnerId }).ToList(),
            Papers = current.Papers.Where(paper => !paper.IsArchived).Select(paper => new ExamPaper
            {
                Id = paper.Id,
                OwnerId = paper.OwnerId,
                Name = paper.Name,
                SourceBankIds = [.. paper.SourceBankIds],
                DurationMinutes = paper.DurationMinutes,
                PointsPerQuestion = paper.PointsPerQuestion,
                CreatedAt = paper.CreatedAt,
                Questions = paper.Questions.Select(question => new PaperQuestion { Points = question.Points }).ToList()
            }).ToList()
        };
    }

    public async Task<ExamPaper?> GetPaperAsync(Guid paperId)
    {
        var current = await StateAsync();
        return current.Papers.FirstOrDefault(paper => paper.Id == paperId);
    }

    public async Task<Guid> CreateBankAsync(Guid actorId, string name, string topic)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Vui lòng nhập tên danh sách.");
        var bank = new QuestionBank { OwnerId = actorId, Name = name.Trim(), Topic = topic.Trim() };
        await MutateAsync(async s =>
        {
            await repository.InsertBankAsync(bank);
            s.Banks.Add(bank);
        });
        return bank.Id;
    }

    public async Task UpdateBankAsync(Guid actorId, Guid bankId, string name, string topic)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Vui lòng nhập tên danh sách.");
        var existing = RequireBank(await StateAsync(), bankId);
        await accessPolicy.EnsureCanManageAsync(actorId, existing.OwnerId);
        var trimmedName = name.Trim();
        var trimmedTopic = topic.Trim();
        await MutateAsync(async s =>
        {
            var bank = RequireBank(s, bankId);
            await repository.UpdateBankAsync(bankId, trimmedName, trimmedTopic);
            bank.Name = trimmedName;
            bank.Topic = trimmedTopic;
        });
    }

    public async Task DeleteBankAsync(Guid actorId, Guid bankId)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        var existing = RequireBank(await StateAsync(), bankId);
        await accessPolicy.EnsureCanManageAsync(actorId, existing.OwnerId);
        await MutateAsync(async s =>
        {
            var bank = RequireBank(s, bankId);
            await repository.DeleteBankAsync(bankId);
            s.AiDrafts.RemoveAll(draft => draft.BankId == bankId);
            s.Banks.Remove(bank);
        });
    }

    public async Task<Guid> AddQuestionAsync(Guid actorId, Guid bankId, Question question)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        ValidateQuestion(question);
        var bankToUpdate = RequireBank(await StateAsync(), bankId);
        await accessPolicy.EnsureCanManageAsync(actorId, bankToUpdate.OwnerId);
        await MutateAsync(async s =>
        {
            var bank = RequireBank(s, bankId);
            await repository.InsertQuestionsAsync(bankId, [question]);
            bank.Questions.Add(question);
        });
        return question.Id;
    }

    public async Task UpdateQuestionAsync(Guid actorId, Guid bankId, Question question)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        ValidateQuestion(question);
        var bankToUpdate = RequireBank(await StateAsync(), bankId);
        await accessPolicy.EnsureCanManageAsync(actorId, bankToUpdate.OwnerId);
        var normalized = new Question
        {
            Id = question.Id,
            Prompt = question.Prompt.Trim(),
            Options = question.Options.Select(option => option.Trim()).ToList(),
            CorrectOptionIndex = question.CorrectOptionIndex,
            Explanation = question.Explanation.Trim()
        };
        await MutateAsync(async s =>
        {
            var bank = RequireBank(s, bankId);
            var existing = bank.Questions.FirstOrDefault(q => q.Id == question.Id) ?? throw new InvalidOperationException("Không tìm thấy câu hỏi cần sửa trong danh sách này.");
            await repository.UpdateQuestionAsync(normalized);
            existing.Prompt = normalized.Prompt;
            existing.Options = normalized.Options;
            existing.CorrectOptionIndex = normalized.CorrectOptionIndex;
            existing.Explanation = normalized.Explanation;
        });
    }

    public async Task DeleteQuestionAsync(Guid actorId, Guid bankId, Guid questionId)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        var existing = RequireBank(await StateAsync(), bankId);
        await accessPolicy.EnsureCanManageAsync(actorId, existing.OwnerId);
        await MutateAsync(async s =>
        {
            var bank = RequireBank(s, bankId);
            if (!bank.Questions.Any(q => q.Id == questionId))
                throw new InvalidOperationException("Không tìm thấy câu hỏi cần xóa trong danh sách này.");
            await repository.DeleteQuestionAsync(bankId, questionId);
            bank.Questions.RemoveAll(question => question.Id == questionId);
        });
    }

    public async Task<int> ImportQuestionsAsync(Guid actorId, Guid bankId, string csv)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        var questions = CsvQuestions.Parse(csv);
        if (questions.Count == 0) throw new InvalidOperationException("Không tìm thấy câu hỏi hợp lệ trong tệp CSV.");
        foreach (var question in questions) ValidateQuestion(question);
        var existing = RequireBank(await StateAsync(), bankId);
        await accessPolicy.EnsureCanManageAsync(actorId, existing.OwnerId);
        await MutateAsync(async s =>
        {
            var bank = RequireBank(s, bankId);
            await repository.InsertQuestionsAsync(bankId, questions);
            bank.Questions.AddRange(questions);
        });
        return questions.Count;
    }

    public async Task<Guid> CreatePaperAsync(Guid actorId, PaperSetup setup)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        if (setup.BankIds.Count == 0) throw new InvalidOperationException("Chọn ít nhất một danh sách câu hỏi.");
        if (setup.QuestionCount < 1) throw new InvalidOperationException("Số câu phải lớn hơn 0.");
        var currentState = await StateAsync();
        var sourceBanks = setup.BankIds.Distinct().Select(id => RequireBank(currentState, id)).ToList();
        foreach (var bank in sourceBanks.Where(bank => bank.OwnerId is not null)) await accessPolicy.EnsureCanManageAsync(actorId, bank.OwnerId);
        var paper = new ExamPaper
        {
            OwnerId = actorId,
            Name = string.IsNullOrWhiteSpace(setup.Name) ? "Đề luyện tập" : setup.Name.Trim(),
            SourceBankIds = setup.BankIds.Distinct().ToList(),
            DurationMinutes = Math.Max(1, setup.DurationMinutes),
            PointsPerQuestion = Math.Max(0.01m, setup.PointsPerQuestion)
        };
        await MutateAsync(async s =>
        {
            var banks = paper.SourceBankIds.Select(id => s.Banks.FirstOrDefault(b => b.Id == id) ?? throw new InvalidOperationException("Danh sách câu hỏi không còn tồn tại.")).ToList();
            var pool = banks.SelectMany(b => b.Questions).ToList();
            if (pool.Count < setup.QuestionCount) throw new InvalidOperationException($"Các danh sách đã chọn có {pool.Count} câu, ít hơn số câu yêu cầu.");
            if (setup.Shuffle) pool = pool.OrderBy(_ => Random.Shared.Next()).ToList();
            paper.Questions = pool.Take(setup.QuestionCount).Select(q => new PaperQuestion
            {
                SourceQuestionId = q.Id, Prompt = q.Prompt, Options = [.. q.Options], CorrectOptionIndex = q.CorrectOptionIndex,
                Explanation = q.Explanation, Points = paper.PointsPerQuestion
            }).ToList();
            await repository.InsertPaperAsync(paper);
            s.Papers.Add(paper);
        });
        return paper.Id;
    }

    public async Task UpdatePaperAsync(Guid actorId, Guid paperId, string name, int durationMinutes)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        var existing = (await StateAsync()).Papers.FirstOrDefault(p => p.Id == paperId) ?? throw new InvalidOperationException("Không tìm thấy đề thi.");
        await accessPolicy.EnsureCanManageAsync(actorId, existing.OwnerId);
        await MutateAsync(async s =>
        {
            if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Vui lòng nhập tên đề thi.");
            if (durationMinutes is < 1 or > 300) throw new InvalidOperationException("Thời gian làm bài phải từ 1 đến 300 phút.");
            var paper = s.Papers.FirstOrDefault(p => p.Id == paperId) ?? throw new InvalidOperationException("Không tìm thấy đề thi.");
            var now = DateTimeOffset.UtcNow;
            if (s.Attempts.Any(attempt => attempt.ExamPaperId == paperId && !attempt.IsSubmitted && now < attempt.StartedAt.AddMinutes(paper.DurationMinutes)))
                throw new InvalidOperationException("Không thể sửa đề khi đang có người làm bài.");
            foreach (var attempt in s.Attempts.Where(attempt => attempt.ExamPaperId == paperId && !attempt.IsSubmitted && now >= attempt.StartedAt.AddMinutes(paper.DurationMinutes)))
            {
                attempt.Score = CalculateScore(paper, attempt);
                attempt.SubmittedAt = attempt.StartedAt.AddMinutes(paper.DurationMinutes);
                await repository.UpdateAttemptAsync(attempt);
            }
            var trimmedName = name.Trim();
            await repository.UpdatePaperAsync(paperId, trimmedName, durationMinutes);
            paper.Name = trimmedName;
            paper.DurationMinutes = durationMinutes;
        });
    }

    public async Task DeletePaperAsync(Guid actorId, Guid paperId)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        var existing = (await StateAsync()).Papers.FirstOrDefault(p => p.Id == paperId) ?? throw new InvalidOperationException("Không tìm thấy đề thi.");
        await accessPolicy.EnsureCanManageAsync(actorId, existing.OwnerId);
        await MutateAsync(async s =>
        {
            var paper = s.Papers.FirstOrDefault(p => p.Id == paperId) ?? throw new InvalidOperationException("Không tìm thấy đề thi.");
            await repository.ArchivePaperAsync(paperId);
            paper.IsArchived = true;
        });
    }

    public async Task<StartedAttempt> StartAttemptAsync(Guid paperId, ParticipantInfo participant)
    {
        if (string.IsNullOrWhiteSpace(participant.Name)) throw new InvalidOperationException("Nhập họ tên trước khi bắt đầu.");
        var attempt = new ExamAttempt
        {
            ExamPaperId = paperId,
            ParticipantName = participant.Name.Trim(),
            ParticipantCode = participant.Code.Trim(),
            ClassName = participant.ClassName.Trim(),
            AccessToken = GenerateAccessToken()
        };
        await MutateAsync(async s =>
        {
            var paper = s.Papers.FirstOrDefault(p => p.Id == paperId) ?? throw new InvalidOperationException("Không tìm thấy đề thi.");
            if (paper.IsArchived) throw new InvalidOperationException("Đề thi này không còn trong thư viện.");
            await repository.InsertAttemptAsync(attempt);
            s.Attempts.Add(attempt);
        });
        return new StartedAttempt(attempt.Id, attempt.AccessToken);
    }

    public async Task<ExamAttempt?> GetAttemptAsync(Guid attemptId, string? accessToken = null, Guid? actorId = null)
    {
        await gate.WaitAsync();
        try
        {
            state ??= await repository.LoadAsync();
            var attempt = state.Attempts.FirstOrDefault(a => a.Id == attemptId);
            if (attempt is null) return null;
            var paper = state.Papers.FirstOrDefault(p => p.Id == attempt.ExamPaperId);
            await EnsureCanViewAttemptAsync(attempt, paper, accessToken, actorId);
            if (attempt.SubmittedAt is null && paper is not null && DateTimeOffset.UtcNow >= attempt.StartedAt.AddMinutes(paper.DurationMinutes))
            {
                attempt.Score = CalculateScore(paper, attempt);
                attempt.SubmittedAt = attempt.StartedAt.AddMinutes(paper.DurationMinutes);
                await repository.UpdateAttemptAsync(attempt);
            }
            return attempt;
        }
        finally { gate.Release(); }
    }

    public Task SaveAnswerAsync(Guid attemptId, Guid questionId, int optionIndex, string? accessToken = null, Guid? actorId = null) => MutateAsync(async s =>
    {
        var (attempt, paper) = RequireAttempt(s, attemptId);
        EnsureCanMutateAttempt(attempt, accessToken);
        if (attempt.IsSubmitted) return;
        var question = paper.Questions.FirstOrDefault(q => q.Id == questionId) ?? throw new InvalidOperationException("Câu hỏi không thuộc đề thi.");
        if (optionIndex < 0 || optionIndex >= question.Options.Count) throw new ArgumentOutOfRangeException(nameof(optionIndex));
        attempt.Answers[questionId] = optionIndex;
        attempt.SkippedQuestionIds.Remove(questionId);
        await repository.UpdateAttemptAsync(attempt);
    });

    public Task MarkSkippedAsync(Guid attemptId, Guid questionId, string? accessToken = null, Guid? actorId = null) => MutateAsync(async s =>
    {
        var (attempt, paper) = RequireAttempt(s, attemptId);
        EnsureCanMutateAttempt(attempt, accessToken);
        if (attempt.IsSubmitted) return;
        if (paper.Questions.Any(q => q.Id == questionId) && !attempt.Answers.ContainsKey(questionId))
        {
            attempt.SkippedQuestionIds.Add(questionId);
            await repository.UpdateAttemptAsync(attempt);
        }
    });

    public Task SubmitAsync(Guid attemptId, string? accessToken = null, Guid? actorId = null) => MutateAsync(async s =>
    {
        var (attempt, paper) = RequireAttempt(s, attemptId);
        EnsureCanMutateAttempt(attempt, accessToken);
        if (attempt.IsSubmitted) return;
        attempt.Score = CalculateScore(paper, attempt);
        attempt.SubmittedAt = DateTimeOffset.UtcNow;
        await repository.UpdateAttemptAsync(attempt);
    });

    public async Task DeleteAttemptAsync(Guid actorId, Guid attemptId)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        if (!await accessPolicy.IsAdministratorAsync(actorId))
            throw new UnauthorizedAccessException("Chỉ quản trị viên mới được xóa bài thi.");
        await MutateAsync(async s =>
        {
            var attempt = s.Attempts.FirstOrDefault(a => a.Id == attemptId) ?? throw new InvalidOperationException("Không tìm thấy lượt thi.");
            await repository.DeleteAttemptAsync(attemptId);
            s.Attempts.Remove(attempt);
        });
    }

    public async Task GenerateAiDraftsAsync(Guid actorId, Guid bankId, int count)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        var snapshot = await StateAsync();
        var bank = snapshot.Banks.FirstOrDefault(b => b.Id == bankId) ?? throw new InvalidOperationException("Không tìm thấy danh sách câu hỏi.");
        await accessPolicy.EnsureCanManageAsync(actorId, bank.OwnerId);
        var questions = await questionGenerator.GenerateAsync(bank, Math.Clamp(count, 1, 20));
        var drafts = questions.Select(q => new AiQuestionDraft { BankId = bankId, Question = q }).ToList();
        await MutateAsync(async s =>
        {
            _ = RequireBank(s, bankId);
            await repository.InsertAiDraftsAsync(drafts);
            s.AiDrafts.AddRange(drafts);
        });
    }

    public async Task ReviewAiDraftAsync(Guid actorId, Guid draftId, bool accept)
    {
        await accessPolicy.EnsureAuthenticatedAsync(actorId);
        var existingDraft = (await StateAsync()).AiDrafts.FirstOrDefault(d => d.Id == draftId) ?? throw new InvalidOperationException("Không tìm thấy câu hỏi gợi ý.");
        var existingBank = RequireBank(await StateAsync(), existingDraft.BankId);
        await accessPolicy.EnsureCanManageAsync(actorId, existingBank.OwnerId);
        await MutateAsync(async s =>
        {
            var draft = s.AiDrafts.FirstOrDefault(d => d.Id == draftId) ?? throw new InvalidOperationException("Không tìm thấy câu hỏi gợi ý.");
            var bank = RequireBank(s, draft.BankId);
            if (draft.ReviewState != "Pending") return;
            var nextState = accept ? "Accepted" : "Rejected";
            await repository.UpdateAiDraftStateAsync(draft.Id, nextState, accept ? draft.Question : null, accept ? bank.Id : null);
            if (accept) bank.Questions.Add(draft.Question);
            draft.ReviewState = nextState;
        });
    }

    private async Task EnsureCanViewAttemptAsync(ExamAttempt attempt, ExamPaper? paper, string? accessToken, Guid? actorId)
    {
        if (HasValidToken(attempt, accessToken)) return;
        if (actorId is Guid uid && uid != Guid.Empty)
        {
            if (await accessPolicy.IsAdministratorAsync(uid) || paper?.OwnerId == uid) return;
        }
        throw new UnauthorizedAccessException("Bạn không có quyền xem lượt thi này.");
    }

    private static void EnsureCanMutateAttempt(ExamAttempt attempt, string? accessToken)
    {
        if (!HasValidToken(attempt, accessToken))
            throw new UnauthorizedAccessException("Phiên làm bài không hợp lệ hoặc đã hết quyền truy cập.");
    }

    private static bool HasValidToken(ExamAttempt attempt, string? accessToken)
    {
        if (string.IsNullOrEmpty(attempt.AccessToken)) return true;
        if (string.IsNullOrEmpty(accessToken)) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(attempt.AccessToken),
            Encoding.UTF8.GetBytes(accessToken));
    }

    private static string GenerateAccessToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static QuestionBank RequireBank(AppState s, Guid id) => s.Banks.FirstOrDefault(b => b.Id == id) ?? throw new InvalidOperationException("Không tìm thấy danh sách câu hỏi.");
    private static (ExamAttempt attempt, ExamPaper paper) RequireAttempt(AppState s, Guid id)
    {
        var attempt = s.Attempts.FirstOrDefault(a => a.Id == id) ?? throw new InvalidOperationException("Không tìm thấy lượt thi.");
        var paper = s.Papers.FirstOrDefault(p => p.Id == attempt.ExamPaperId) ?? throw new InvalidOperationException("Không tìm thấy đề thi.");
        return (attempt, paper);
    }
    private static decimal CalculateScore(ExamPaper paper, ExamAttempt attempt)
        => paper.Questions.Where(q => attempt.Answers.TryGetValue(q.Id, out var answer) && answer == q.CorrectOptionIndex).Sum(q => q.Points);
    private static void ValidateQuestion(Question q)
    {
        if (string.IsNullOrWhiteSpace(q.Prompt)) throw new InvalidOperationException("Câu hỏi cần có nội dung.");
        if (q.Options.Count < 2) throw new InvalidOperationException("Câu hỏi cần ít nhất hai phương án.");
        if (q.Options.Any(string.IsNullOrWhiteSpace)) throw new InvalidOperationException("Mỗi phương án trả lời cần có nội dung.");
        if (q.CorrectOptionIndex < 0 || q.CorrectOptionIndex >= q.Options.Count) throw new InvalidOperationException("Đáp án đúng không hợp lệ.");
    }
}
