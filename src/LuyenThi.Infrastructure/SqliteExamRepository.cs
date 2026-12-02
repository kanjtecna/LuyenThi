using System.Globalization;
using System.Text.Json;
using LuyenThi.Application;
using LuyenThi.Domain;
using Microsoft.Data.Sqlite;

namespace LuyenThi.Infrastructure;

public sealed class SqliteExamRepository : IExamRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string databasePath;
    private readonly string legacyJsonPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LuyenThi", "exam-data.json");
    private readonly SemaphoreSlim initializationGate = new(1, 1);
    private bool initialized;

    public SqliteExamRepository(string? path = null)
    {
        var configuredPath = path
            ?? Environment.GetEnvironmentVariable("LUYENTHI_DATABASE_PATH")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LuyenThi", "LuyenThi.db");
        databasePath = Path.GetFullPath(configuredPath);
    }

    public async Task<AppState> LoadAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        return await LoadCoreAsync(connection, cancellationToken);
    }

    public async Task SaveAsync(AppState state, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await SaveCoreAsync(connection, state, cancellationToken);
    }

    public async Task InsertBankAsync(QuestionBank bank, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await ExecuteAsync(connection, null,
            "INSERT INTO QuestionBanks(Id, Name, Topic, OwnerId) VALUES ($id, $name, $topic, $owner);",
            cancellationToken,
            ("$id", Id(bank.Id)), ("$name", bank.Name), ("$topic", bank.Topic), ("$owner", bank.OwnerId is Guid owner ? Id(owner) : DBNull.Value));
    }

    public async Task UpdateBankAsync(Guid bankId, string name, string topic, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await ExecuteAsync(connection, null,
            "UPDATE QuestionBanks SET Name = $name, Topic = $topic WHERE Id = $id;",
            cancellationToken,
            ("$id", Id(bankId)), ("$name", name), ("$topic", topic));
    }

    public async Task DeleteBankAsync(Guid bankId, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await ExecuteAsync(connection, transaction, "DELETE FROM AiQuestionDrafts WHERE BankId = $id;", cancellationToken, ("$id", Id(bankId)));
        await ExecuteAsync(connection, transaction, "DELETE FROM QuestionBanks WHERE Id = $id;", cancellationToken, ("$id", Id(bankId)));
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task InsertQuestionsAsync(Guid bankId, IReadOnlyList<Question> questions, CancellationToken cancellationToken = default)
    {
        if (questions.Count == 0) return;
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        foreach (var question in questions)
            await InsertQuestionCoreAsync(connection, transaction, bankId, question, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task UpdateQuestionAsync(Question question, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await ExecuteAsync(connection, null,
            "UPDATE Questions SET Prompt = $prompt, OptionsJson = $options, CorrectOptionIndex = $answer, Explanation = $explanation WHERE Id = $id;",
            cancellationToken,
            ("$id", Id(question.Id)), ("$prompt", question.Prompt), ("$options", Serialize(question.Options)),
            ("$answer", question.CorrectOptionIndex), ("$explanation", question.Explanation));
    }

    public async Task DeleteQuestionAsync(Guid bankId, Guid questionId, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await ExecuteAsync(connection, null,
            "DELETE FROM Questions WHERE Id = $id AND BankId = $bankId;",
            cancellationToken,
            ("$id", Id(questionId)), ("$bankId", Id(bankId)));
    }

    public async Task InsertPaperAsync(ExamPaper paper, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await ExecuteAsync(connection, transaction,
            "INSERT INTO ExamPapers(Id, Name, SourceBankIdsJson, DurationMinutes, PointsPerQuestion, CreatedAt, OwnerId, IsArchived) VALUES ($id, $name, $banks, $duration, $points, $created, $owner, $archived);",
            cancellationToken,
            ("$id", Id(paper.Id)), ("$name", paper.Name), ("$banks", Serialize(paper.SourceBankIds)),
            ("$duration", paper.DurationMinutes), ("$points", Decimal(paper.PointsPerQuestion)),
            ("$created", paper.CreatedAt.ToString("O", CultureInfo.InvariantCulture)),
            ("$owner", paper.OwnerId is Guid owner ? Id(owner) : DBNull.Value), ("$archived", paper.IsArchived ? 1 : 0));
        foreach (var question in paper.Questions)
        {
            await ExecuteAsync(connection, transaction,
                "INSERT INTO PaperQuestions(Id, PaperId, SourceQuestionId, Prompt, OptionsJson, CorrectOptionIndex, Explanation, Points) VALUES ($id, $paperId, $sourceId, $prompt, $options, $answer, $explanation, $points);",
                cancellationToken,
                ("$id", Id(question.Id)), ("$paperId", Id(paper.Id)), ("$sourceId", Id(question.SourceQuestionId)),
                ("$prompt", question.Prompt), ("$options", Serialize(question.Options)), ("$answer", question.CorrectOptionIndex),
                ("$explanation", question.Explanation), ("$points", Decimal(question.Points)));
        }
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task UpdatePaperAsync(Guid paperId, string name, int durationMinutes, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await ExecuteAsync(connection, null,
            "UPDATE ExamPapers SET Name = $name, DurationMinutes = $duration WHERE Id = $id;",
            cancellationToken,
            ("$id", Id(paperId)), ("$name", name), ("$duration", durationMinutes));
    }

    public async Task ArchivePaperAsync(Guid paperId, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await ExecuteAsync(connection, null,
            "UPDATE ExamPapers SET IsArchived = 1 WHERE Id = $id;",
            cancellationToken,
            ("$id", Id(paperId)));
    }

    public async Task InsertAttemptAsync(ExamAttempt attempt, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await ExecuteAsync(connection, null,
            "INSERT INTO ExamAttempts(Id, PaperId, ParticipantName, ParticipantCode, ClassName, StartedAt, SubmittedAt, AnswersJson, SkippedQuestionIdsJson, Score, AccessToken) VALUES ($id, $paperId, $name, $code, $class, $started, $submitted, $answers, $skipped, $score, $token);",
            cancellationToken,
            ("$id", Id(attempt.Id)), ("$paperId", Id(attempt.ExamPaperId)), ("$name", attempt.ParticipantName),
            ("$code", attempt.ParticipantCode), ("$class", attempt.ClassName),
            ("$started", attempt.StartedAt.ToString("O", CultureInfo.InvariantCulture)),
            ("$submitted", attempt.SubmittedAt is null ? DBNull.Value : attempt.SubmittedAt.Value.ToString("O", CultureInfo.InvariantCulture)),
            ("$answers", Serialize(attempt.Answers)), ("$skipped", Serialize(attempt.SkippedQuestionIds)),
            ("$score", Decimal(attempt.Score)), ("$token", attempt.AccessToken));
    }

    public async Task UpdateAttemptAsync(ExamAttempt attempt, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await ExecuteAsync(connection, null,
            "UPDATE ExamAttempts SET SubmittedAt = $submitted, AnswersJson = $answers, SkippedQuestionIdsJson = $skipped, Score = $score WHERE Id = $id;",
            cancellationToken,
            ("$id", Id(attempt.Id)),
            ("$submitted", attempt.SubmittedAt is null ? DBNull.Value : attempt.SubmittedAt.Value.ToString("O", CultureInfo.InvariantCulture)),
            ("$answers", Serialize(attempt.Answers)), ("$skipped", Serialize(attempt.SkippedQuestionIds)),
            ("$score", Decimal(attempt.Score)));
    }

    public async Task DeleteAttemptAsync(Guid attemptId, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await ExecuteAsync(connection, null,
            "DELETE FROM ExamAttempts WHERE Id = $id;",
            cancellationToken,
            ("$id", Id(attemptId)));
    }

    public async Task InsertAiDraftsAsync(IReadOnlyList<AiQuestionDraft> drafts, CancellationToken cancellationToken = default)
    {
        if (drafts.Count == 0) return;
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        foreach (var draft in drafts)
        {
            await ExecuteAsync(connection, transaction,
                "INSERT INTO AiQuestionDrafts(Id, BankId, QuestionJson, ReviewState) VALUES ($id, $bankId, $question, $status);",
                cancellationToken,
                ("$id", Id(draft.Id)), ("$bankId", Id(draft.BankId)), ("$question", Serialize(draft.Question)), ("$status", draft.ReviewState));
        }
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task UpdateAiDraftStateAsync(Guid draftId, string reviewState, Question? acceptedQuestion = null, Guid? acceptedBankId = null, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await ExecuteAsync(connection, transaction,
            "UPDATE AiQuestionDrafts SET ReviewState = $status WHERE Id = $id;",
            cancellationToken,
            ("$id", Id(draftId)), ("$status", reviewState));
        if (acceptedQuestion is not null && acceptedBankId is Guid bankId)
            await InsertQuestionCoreAsync(connection, transaction, bankId, acceptedQuestion, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (initialized) return;
        await initializationGate.WaitAsync(cancellationToken);
        try
        {
            if (initialized) return;
            var directory = Path.GetDirectoryName(databasePath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            await using var connection = await OpenAsync(cancellationToken);
            await CreateSchemaAsync(connection, cancellationToken);
            var state = await LoadCoreAsync(connection, cancellationToken);
            if (state.Banks.Count == 0)
            {
                state = await TryLoadLegacyJsonAsync(cancellationToken) ?? DemoData.Create();
                await SaveCoreAsync(connection, state, cancellationToken);
            }
            initialized = true;
        }
        finally { initializationGate.Release(); }
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            DefaultTimeout = 30
        };
        var connection = new SqliteConnection(builder.ToString());
        await connection.OpenAsync(cancellationToken);
        await using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 30000; PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;";
        await pragma.ExecuteNonQueryAsync(cancellationToken);
        return connection;
    }

    private static async Task CreateSchemaAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS QuestionBanks (
                Id TEXT PRIMARY KEY NOT NULL,
                Name TEXT NOT NULL,
                Topic TEXT NOT NULL,
                OwnerId TEXT NULL
            );
            CREATE TABLE IF NOT EXISTS Questions (
                Id TEXT PRIMARY KEY NOT NULL,
                BankId TEXT NOT NULL REFERENCES QuestionBanks(Id) ON DELETE CASCADE,
                Prompt TEXT NOT NULL,
                OptionsJson TEXT NOT NULL,
                CorrectOptionIndex INTEGER NOT NULL,
                Explanation TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_Questions_BankId ON Questions(BankId);
            CREATE TABLE IF NOT EXISTS ExamPapers (
                Id TEXT PRIMARY KEY NOT NULL,
                Name TEXT NOT NULL,
                SourceBankIdsJson TEXT NOT NULL,
                DurationMinutes INTEGER NOT NULL,
                PointsPerQuestion TEXT NOT NULL,
                CreatedAt TEXT NOT NULL,
                OwnerId TEXT NULL,
                IsArchived INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS PaperQuestions (
                Id TEXT PRIMARY KEY NOT NULL,
                PaperId TEXT NOT NULL REFERENCES ExamPapers(Id) ON DELETE CASCADE,
                SourceQuestionId TEXT NOT NULL,
                Prompt TEXT NOT NULL,
                OptionsJson TEXT NOT NULL,
                CorrectOptionIndex INTEGER NOT NULL,
                Explanation TEXT NOT NULL,
                Points TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_PaperQuestions_PaperId ON PaperQuestions(PaperId);
            CREATE TABLE IF NOT EXISTS ExamAttempts (
                Id TEXT PRIMARY KEY NOT NULL,
                PaperId TEXT NOT NULL REFERENCES ExamPapers(Id),
                ParticipantName TEXT NOT NULL,
                ParticipantCode TEXT NOT NULL,
                ClassName TEXT NOT NULL,
                StartedAt TEXT NOT NULL,
                SubmittedAt TEXT NULL,
                AnswersJson TEXT NOT NULL,
                SkippedQuestionIdsJson TEXT NOT NULL,
                Score TEXT NOT NULL,
                AccessToken TEXT NOT NULL DEFAULT ''
            );
            CREATE TABLE IF NOT EXISTS AiQuestionDrafts (
                Id TEXT PRIMARY KEY NOT NULL,
                BankId TEXT NOT NULL REFERENCES QuestionBanks(Id) ON DELETE CASCADE,
                QuestionJson TEXT NOT NULL,
                ReviewState TEXT NOT NULL
            );
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
        await EnsureColumnAsync(connection, "QuestionBanks", "OwnerId", "TEXT NULL", cancellationToken);
        await EnsureColumnAsync(connection, "ExamPapers", "OwnerId", "TEXT NULL", cancellationToken);
        await EnsureColumnAsync(connection, "ExamPapers", "IsArchived", "INTEGER NOT NULL DEFAULT 0", cancellationToken);
        await EnsureColumnAsync(connection, "ExamAttempts", "AccessToken", "TEXT NOT NULL DEFAULT ''", cancellationToken);
    }

    private static async Task EnsureColumnAsync(SqliteConnection connection, string tableName, string columnName, string definition, CancellationToken cancellationToken)
    {
        var found = false;
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = $"PRAGMA table_info({tableName});";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
            }
        }
        if (found) return;
        await using var alter = connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {definition};";
        await alter.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<AppState> LoadCoreAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var state = new AppState();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Id, Name, Topic, OwnerId FROM QuestionBanks ORDER BY rowid;";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                state.Banks.Add(new QuestionBank { Id = Guid.Parse(reader.GetString(0)), Name = reader.GetString(1), Topic = reader.GetString(2), OwnerId = reader.IsDBNull(3) ? null : Guid.Parse(reader.GetString(3)) });
        }

        var banks = state.Banks.ToDictionary(b => b.Id);
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Id, BankId, Prompt, OptionsJson, CorrectOptionIndex, Explanation FROM Questions ORDER BY rowid;";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var bankId = Guid.Parse(reader.GetString(1));
                if (banks.TryGetValue(bankId, out var bank))
                    bank.Questions.Add(new Question { Id = Guid.Parse(reader.GetString(0)), Prompt = reader.GetString(2), Options = Deserialize<List<string>>(reader.GetString(3)), CorrectOptionIndex = reader.GetInt32(4), Explanation = reader.GetString(5) });
            }
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Id, Name, SourceBankIdsJson, DurationMinutes, PointsPerQuestion, CreatedAt, OwnerId, IsArchived FROM ExamPapers ORDER BY rowid;";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                state.Papers.Add(new ExamPaper { Id = Guid.Parse(reader.GetString(0)), Name = reader.GetString(1), SourceBankIds = Deserialize<List<Guid>>(reader.GetString(2)), DurationMinutes = reader.GetInt32(3), PointsPerQuestion = ParseDecimal(reader.GetString(4)), CreatedAt = DateTimeOffset.Parse(reader.GetString(5), CultureInfo.InvariantCulture), OwnerId = reader.IsDBNull(6) ? null : Guid.Parse(reader.GetString(6)), IsArchived = reader.GetInt64(7) != 0 });
        }

        var papers = state.Papers.ToDictionary(p => p.Id);
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Id, PaperId, SourceQuestionId, Prompt, OptionsJson, CorrectOptionIndex, Explanation, Points FROM PaperQuestions ORDER BY rowid;";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var paperId = Guid.Parse(reader.GetString(1));
                if (papers.TryGetValue(paperId, out var paper))
                    paper.Questions.Add(new PaperQuestion { Id = Guid.Parse(reader.GetString(0)), SourceQuestionId = Guid.Parse(reader.GetString(2)), Prompt = reader.GetString(3), Options = Deserialize<List<string>>(reader.GetString(4)), CorrectOptionIndex = reader.GetInt32(5), Explanation = reader.GetString(6), Points = ParseDecimal(reader.GetString(7)) });
            }
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Id, PaperId, ParticipantName, ParticipantCode, ClassName, StartedAt, SubmittedAt, AnswersJson, SkippedQuestionIdsJson, Score, AccessToken FROM ExamAttempts ORDER BY rowid;";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                state.Attempts.Add(new ExamAttempt { Id = Guid.Parse(reader.GetString(0)), ExamPaperId = Guid.Parse(reader.GetString(1)), ParticipantName = reader.GetString(2), ParticipantCode = reader.GetString(3), ClassName = reader.GetString(4), StartedAt = DateTimeOffset.Parse(reader.GetString(5), CultureInfo.InvariantCulture), SubmittedAt = reader.IsDBNull(6) ? null : DateTimeOffset.Parse(reader.GetString(6), CultureInfo.InvariantCulture), Answers = Deserialize<Dictionary<Guid, int>>(reader.GetString(7)), SkippedQuestionIds = Deserialize<HashSet<Guid>>(reader.GetString(8)), Score = ParseDecimal(reader.GetString(9)), AccessToken = reader.GetString(10) });
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Id, BankId, QuestionJson, ReviewState FROM AiQuestionDrafts ORDER BY rowid;";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                state.AiDrafts.Add(new AiQuestionDraft { Id = Guid.Parse(reader.GetString(0)), BankId = Guid.Parse(reader.GetString(1)), Question = Deserialize<Question>(reader.GetString(2)), ReviewState = reader.GetString(3) });
        }
        return state;
    }

    private static async Task SaveCoreAsync(SqliteConnection connection, AppState state, CancellationToken cancellationToken)
    {
        using var transaction = connection.BeginTransaction();
        await ExecuteAsync(connection, transaction, "DELETE FROM AiQuestionDrafts; DELETE FROM ExamAttempts; DELETE FROM PaperQuestions; DELETE FROM ExamPapers; DELETE FROM Questions; DELETE FROM QuestionBanks;", cancellationToken);
        foreach (var bank in state.Banks)
        {
            await ExecuteAsync(connection, transaction, "INSERT INTO QuestionBanks(Id, Name, Topic, OwnerId) VALUES ($id, $name, $topic, $owner);", cancellationToken,
                ("$id", Id(bank.Id)), ("$name", bank.Name), ("$topic", bank.Topic), ("$owner", bank.OwnerId is Guid bankOwner ? Id(bankOwner) : DBNull.Value));
            foreach (var question in bank.Questions)
                await InsertQuestionCoreAsync(connection, transaction, bank.Id, question, cancellationToken);
        }
        foreach (var paper in state.Papers)
        {
            await ExecuteAsync(connection, transaction, "INSERT INTO ExamPapers(Id, Name, SourceBankIdsJson, DurationMinutes, PointsPerQuestion, CreatedAt, OwnerId, IsArchived) VALUES ($id, $name, $banks, $duration, $points, $created, $owner, $archived);", cancellationToken,
                ("$id", Id(paper.Id)), ("$name", paper.Name), ("$banks", Serialize(paper.SourceBankIds)), ("$duration", paper.DurationMinutes), ("$points", Decimal(paper.PointsPerQuestion)), ("$created", paper.CreatedAt.ToString("O", CultureInfo.InvariantCulture)), ("$owner", paper.OwnerId is Guid paperOwner ? Id(paperOwner) : DBNull.Value), ("$archived", paper.IsArchived ? 1 : 0));
            foreach (var question in paper.Questions)
                await ExecuteAsync(connection, transaction, "INSERT INTO PaperQuestions(Id, PaperId, SourceQuestionId, Prompt, OptionsJson, CorrectOptionIndex, Explanation, Points) VALUES ($id, $paperId, $sourceId, $prompt, $options, $answer, $explanation, $points);", cancellationToken,
                    ("$id", Id(question.Id)), ("$paperId", Id(paper.Id)), ("$sourceId", Id(question.SourceQuestionId)), ("$prompt", question.Prompt), ("$options", Serialize(question.Options)), ("$answer", question.CorrectOptionIndex), ("$explanation", question.Explanation), ("$points", Decimal(question.Points)));
        }
        foreach (var attempt in state.Attempts)
            await ExecuteAsync(connection, transaction, "INSERT INTO ExamAttempts(Id, PaperId, ParticipantName, ParticipantCode, ClassName, StartedAt, SubmittedAt, AnswersJson, SkippedQuestionIdsJson, Score, AccessToken) VALUES ($id, $paperId, $name, $code, $class, $started, $submitted, $answers, $skipped, $score, $token);", cancellationToken,
                ("$id", Id(attempt.Id)), ("$paperId", Id(attempt.ExamPaperId)), ("$name", attempt.ParticipantName), ("$code", attempt.ParticipantCode), ("$class", attempt.ClassName), ("$started", attempt.StartedAt.ToString("O", CultureInfo.InvariantCulture)), ("$submitted", attempt.SubmittedAt is null ? DBNull.Value : attempt.SubmittedAt.Value.ToString("O", CultureInfo.InvariantCulture)), ("$answers", Serialize(attempt.Answers)), ("$skipped", Serialize(attempt.SkippedQuestionIds)), ("$score", Decimal(attempt.Score)), ("$token", attempt.AccessToken));
        foreach (var draft in state.AiDrafts)
            await ExecuteAsync(connection, transaction, "INSERT INTO AiQuestionDrafts(Id, BankId, QuestionJson, ReviewState) VALUES ($id, $bankId, $question, $status);", cancellationToken,
                ("$id", Id(draft.Id)), ("$bankId", Id(draft.BankId)), ("$question", Serialize(draft.Question)), ("$status", draft.ReviewState));
        transaction.Commit();
    }

    private static Task InsertQuestionCoreAsync(SqliteConnection connection, SqliteTransaction transaction, Guid bankId, Question question, CancellationToken cancellationToken)
        => ExecuteAsync(connection, transaction,
            "INSERT INTO Questions(Id, BankId, Prompt, OptionsJson, CorrectOptionIndex, Explanation) VALUES ($id, $bankId, $prompt, $options, $answer, $explanation);",
            cancellationToken,
            ("$id", Id(question.Id)), ("$bankId", Id(bankId)), ("$prompt", question.Prompt),
            ("$options", Serialize(question.Options)), ("$answer", question.CorrectOptionIndex), ("$explanation", question.Explanation));

    private async Task<AppState?> TryLoadLegacyJsonAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(legacyJsonPath)) return null;
        await using var stream = File.OpenRead(legacyJsonPath);
        var legacy = await JsonSerializer.DeserializeAsync<AppState>(stream, cancellationToken: cancellationToken);
        return legacy is { Banks.Count: > 0 } ? legacy : null;
    }

    private static async Task ExecuteAsync(SqliteConnection connection, SqliteTransaction? transaction, string sql, CancellationToken cancellationToken, params (string Name, object Value)[] values)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string Id(Guid value) => value.ToString("D");
    private static string Decimal(decimal value) => value.ToString(CultureInfo.InvariantCulture);
    private static decimal ParseDecimal(string value) => decimal.Parse(value, NumberStyles.Number, CultureInfo.InvariantCulture);
    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);
    private static T Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonOptions)!;
}

internal static class DemoData
{
    public static AppState Create()
    {
        var math = new QuestionBank { Name = "Toán học cơ bản", Topic = "Toán" };
        math.Questions.AddRange([
            Q("Rút gọn phân số $\\frac{6}{8}$ được kết quả nào?", "3/4", "2/3", "4/5", "6/4", 0),
            Q("Tính $\\frac{1}{4} + \\frac{2}{4}$.", "1/2", "3/4", "3/8", "1", 1),
            Q("Giải phương trình $2x + 3 = 11$.", "x = 3", "x = 4", "x = 5", "x = 7", 1),
            Q("Giá trị của $3^2 + 4$ là bao nhiêu?", "13", "15", "18", "36", 0),
            Q("Tính $\\frac{2}{3} \\times \\frac{3}{5}$.", "2/5", "5/8", "6/8", "1/3", 0),
            Q("Một hình chữ nhật dài 8 cm, rộng 5 cm. Chu vi là?", "13 cm", "26 cm", "40 cm", "80 cm", 1),
            Q("Tìm 25% của 80.", "15", "20", "25", "32", 1),
            Q("Kết quả của $(-3)^2$ là?", "-9", "-6", "6", "9", 3)
        ]);
        var science = new QuestionBank { Name = "Khoa học tự nhiên", Topic = "Vật lý" };
        science.Questions.AddRange([
            Q("Đơn vị đo lực trong hệ SI là gì?", "Joule", "Newton", "Watt", "Pascal", 1),
            Q("Công thức tính vận tốc trung bình là?", "v = s/t", "v = t/s", "v = s × t", "v = m × a", 0),
            Q("Dòng điện được đo bằng đơn vị nào?", "Volt", "Ohm", "Ampere", "Watt", 2),
            Q("Ánh sáng truyền nhanh nhất trong môi trường nào?", "Nước", "Thủy tinh", "Không khí", "Chân không", 3),
            Q("Lực hấp dẫn của Trái Đất tác dụng lên vật gọi là gì?", "Khối lượng", "Trọng lực", "Áp suất", "Lực đàn hồi", 1),
            Q("Thiết bị nào đo cường độ dòng điện?", "Ampe kế", "Vôn kế", "Nhiệt kế", "Lực kế", 0),
            Q("Năng lượng không tự sinh ra hoặc mất đi là nội dung của?", "Định luật Ôm", "Định luật bảo toàn năng lượng", "Định luật Hooke", "Định luật phản xạ", 1),
            Q("Đơn vị của công suất là?", "Newton", "Joule", "Watt", "Coulomb", 2)
        ]);
        return new AppState { Banks = [math, science] };
    }

    private static Question Q(string prompt, string a, string b, string c, string d, int answer) => new() { Prompt = prompt, Options = [a, b, c, d], CorrectOptionIndex = answer };
}
