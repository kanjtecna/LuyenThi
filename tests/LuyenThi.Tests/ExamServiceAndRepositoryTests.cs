using LuyenThi.Access;
using LuyenThi.Application;
using LuyenThi.Domain;
using LuyenThi.Infrastructure;
using Microsoft.Data.Sqlite;

namespace LuyenThi.Tests;

public sealed class ExamServiceAndRepositoryTests : IDisposable
{
    private readonly string dbPath = Path.Combine(Path.GetTempPath(), $"luyenthi-exam-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(dbPath)) File.Delete(dbPath);
        if (File.Exists(dbPath + "-wal")) File.Delete(dbPath + "-wal");
        if (File.Exists(dbPath + "-shm")) File.Delete(dbPath + "-shm");
    }

    private async Task<(ExamService Service, Guid AdminId, Guid TeacherId)> CreateSutAsync()
    {
        var accountRepo = new SqliteAccountRepository(dbPath);
        var auth = new AuthService(accountRepo);
        var admin = (await auth.AuthenticateAsync("admin", "123456"))!;
        await auth.ChangePasswordAsync(admin.Id, "123456", "Admin@123");
        var teacherId = await auth.CreateTeacherAsync(admin.Id, "teacher1", "Giáo viên 1", "Teacher@123");
        await auth.ChangePasswordAsync(teacherId, "Teacher@123", "TeacherNew@123");

        var examRepo = new SqliteExamRepository(dbPath);
        var service = new ExamService(examRepo, new DemoQuestionGenerator(), auth, new DataChangeNotifier());
        return (service, admin.Id, teacherId);
    }

    [Fact]
    public async Task TeacherCanViewDemoBanks_AndGranularCrudPersistsAcrossReload()
    {
        var (service, _, teacherId) = await CreateSutAsync();

        var teacherState = await service.GetStateAsync(teacherId);
        Assert.True(teacherState.Banks.Count >= 2);
        var demoBank = teacherState.Banks[0];

        // Teacher cannot modify demo bank (OwnerId == null)
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.UpdateBankAsync(teacherId, demoBank.Id, "Hack", "Topic"));

        // Teacher creates own bank, adds question, generates AI draft, deletes bank (cascade!)
        var bankId = await service.CreateBankAsync(teacherId, "Đại số 9", "Toán");
        var qId = await service.AddQuestionAsync(teacherId, bankId, new Question
        {
            Prompt = "$1 + 1 = ?$",
            Options = ["1", "2", "3", "4"],
            CorrectOptionIndex = 1,
            Explanation = "1 + 1 = 2"
        });
        await service.GenerateAiDraftsAsync(teacherId, bankId, 2);

        // Reload from fresh repository instance to verify granular SQLite persistence
        var freshRepo = new SqliteExamRepository(dbPath);
        var reloaded = await freshRepo.LoadAsync(TestContext.Current.CancellationToken);
        var savedBank = reloaded.Banks.FirstOrDefault(b => b.Id == bankId);
        Assert.NotNull(savedBank);
        Assert.Single(savedBank.Questions, q => q.Id == qId);
        Assert.Equal(2, reloaded.AiDrafts.Count(d => d.BankId == bankId));

        // Delete bank should cascade-delete AI drafts without FK error
        await service.DeleteBankAsync(teacherId, bankId);
        var afterDelete = await freshRepo.LoadAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(afterDelete.Banks, b => b.Id == bankId);
        Assert.DoesNotContain(afterDelete.AiDrafts, d => d.BankId == bankId);
    }

    [Fact]
    public async Task AttemptToken_ProtectsAnswersAndSubmission_WhileOwnerCanReview()
    {
        var (service, adminId, teacherId) = await CreateSutAsync();
        var teacherState = await service.GetStateAsync(teacherId);
        var demoBank = teacherState.Banks[0];

        var paperId = await service.CreatePaperAsync(teacherId, new PaperSetup("Đề kiểm tra", [new PaperSource(demoBank.Id, 2, 2.5m)], 15, Shuffle: false));

        // H1: the exam-facing paper must not expose correct answers/explanations.
        var examPaper = (await service.GetPaperForExamAsync(paperId))!;
        Assert.Equal(2, examPaper.Questions.Count);
        Assert.All(examPaper.Questions, q => Assert.Equal(-1, q.CorrectOptionIndex));
        Assert.All(examPaper.Questions, q => Assert.Equal("", q.Explanation));

        // The full answer key is still available from the repository (used to script the correct answer).
        var fullPaper = (await new SqliteExamRepository(dbPath).LoadAsync(TestContext.Current.CancellationToken)).Papers.First(p => p.Id == paperId);
        var correctIndex = fullPaper.Questions[0].CorrectOptionIndex;

        var started = await service.StartAttemptAsync(paperId, new ParticipantInfo("Nguyễn Văn A", "HS01", "9A1"));
        Assert.False(string.IsNullOrWhiteSpace(started.AccessToken));

        // Without token or wrong token -> UnauthorizedAccessException
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAttemptAsync(started.AttemptId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SaveAnswerAsync(started.AttemptId, fullPaper.Questions[0].Id, 0, "wrong-token"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SubmitAsync(started.AttemptId, "wrong-token"));

        // H1: answers are not exposed for review until the attempt is submitted.
        Assert.Null(await service.GetPaperForReviewAsync(started.AttemptId, started.AccessToken));

        // With valid token -> can answer, skip, and submit
        await service.SaveAnswerAsync(started.AttemptId, fullPaper.Questions[0].Id, correctIndex, started.AccessToken);
        await service.MarkSkippedAsync(started.AttemptId, fullPaper.Questions[1].Id, started.AccessToken);
        await service.SubmitAsync(started.AttemptId, started.AccessToken);

        var submitted = await service.GetAttemptAsync(started.AttemptId, started.AccessToken);
        Assert.NotNull(submitted);
        Assert.True(submitted.IsSubmitted);
        Assert.Equal(2.5m, submitted.Score);

        // H1: after submission, the token holder can see the full answer key.
        var reviewPaper = await service.GetPaperForReviewAsync(started.AttemptId, started.AccessToken);
        Assert.NotNull(reviewPaper);
        Assert.Equal(fullPaper.Questions[0].CorrectOptionIndex, reviewPaper.Questions[0].CorrectOptionIndex);
        Assert.Equal(fullPaper.Questions[0].Explanation, reviewPaper.Questions[0].Explanation);

        // Paper owner (teacherId) and Admin can view attempt without student token
        var ownerView = await service.GetAttemptAsync(started.AttemptId, actorId: teacherId);
        var adminView = await service.GetAttemptAsync(started.AttemptId, actorId: adminId);
        Assert.NotNull(ownerView);
        Assert.NotNull(adminView);

        // Only Admin can delete an attempt
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.DeleteAttemptAsync(teacherId, started.AttemptId));
        await service.DeleteAttemptAsync(adminId, started.AttemptId);
        var afterDelete = await new SqliteExamRepository(dbPath).LoadAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(afterDelete.Attempts, a => a.Id == started.AttemptId);
    }

    [Fact]
    public async Task LegacyAttemptWithoutToken_IsProtectedFromAnonymousAccess()
    {
        var (service, _, teacherId) = await CreateSutAsync();
        var teacherState = await service.GetStateAsync(teacherId);
        var demoBank = teacherState.Banks[0];

        var paperId = await service.CreatePaperAsync(teacherId, new PaperSetup("Đề cũ", [new PaperSource(demoBank.Id, 1, 1m)], 15, Shuffle: false));

        // Mô phỏng lượt thi cũ được tạo trước khi có cơ chế AccessToken.
        var legacy = new ExamAttempt
        {
            ExamPaperId = paperId,
            ParticipantName = "Học sinh cũ",
            AccessToken = ""
        };
        await new SqliteExamRepository(dbPath).InsertAttemptAsync(legacy, TestContext.Current.CancellationToken);

        // Người ẩn danh (không token) KHÔNG được xem hoặc sửa lượt thi cũ.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAttemptAsync(legacy.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SubmitAsync(legacy.Id));

        // Chủ đề vẫn xem lại được thông qua actorId.
        var ownerView = await service.GetAttemptAsync(legacy.Id, actorId: teacherId);
        Assert.NotNull(ownerView);
        Assert.Equal(legacy.Id, ownerView.Id);
    }

    [Fact]
    public async Task CreatePaper_RespectsPerSourceCountAndPoints()
    {
        var (service, _, teacherId) = await CreateSutAsync();
        var teacherState = await service.GetStateAsync(teacherId);
        var bank1 = teacherState.Banks[0];
        var bank2 = teacherState.Banks[1];

        // Lấy 1 câu từ bank1 (2 điểm) và 2 câu từ bank2 (3 điểm).
        var paperId = await service.CreatePaperAsync(teacherId, new PaperSetup(
            "Đề phối hợp nhiều nguồn",
            [new PaperSource(bank1.Id, 1, 2m), new PaperSource(bank2.Id, 2, 3m)],
            20,
            Shuffle: false));

        var paper = (await new SqliteExamRepository(dbPath).LoadAsync(TestContext.Current.CancellationToken)).Papers.First(p => p.Id == paperId);
        Assert.Equal(3, paper.Questions.Count);

        var fromBank1 = paper.Questions.Where(q => bank1.Questions.Any(bq => bq.Id == q.SourceQuestionId)).ToList();
        var fromBank2 = paper.Questions.Where(q => bank2.Questions.Any(bq => bq.Id == q.SourceQuestionId)).ToList();
        Assert.Single(fromBank1);
        Assert.Equal(2, fromBank2.Count);
        Assert.Equal(2m, fromBank1[0].Points);
        Assert.All(fromBank2, q => Assert.Equal(3m, q.Points));
        Assert.Equal(8m, paper.Questions.Sum(q => q.Points));
    }
}
