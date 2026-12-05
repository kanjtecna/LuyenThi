# HANDOFF.md — Bàn giao Kiến trúc & Kế hoạch Tối ưu Dự án `LuyenThi`

> **Mục tiêu:** cung cấp đủ ngữ cảnh để một AI Developer khác **tối ưu / nâng cấp / hoàn thiện ngay** mà **không cần quét lại source**. File này chỉ mô tả — **không được sửa code khi chưa qua Confirmation Gate**.
>
> **Cập nhật:** tài liệu này đã được làm mới để phản ánh trạng thái code HIỆN TẠI (sau đợt tối ưu H1–H4 + cơ chế thông báo thay đổi). Các hạng mục từng ghi là "chưa làm" trước đây nay đã xong và được đánh dấu ở mục 2.

---

## 1. Tổng quan Kiến trúc

Stack: **.NET 10 / C# 14**, `Nullable` + `ImplicitUsings` enable (`Directory.Build.props`). Kiến trúc 6 project + 1 Razor Class Library dùng chung cho 2 host + 1 project test:

| Project | Vai trò | File chủ chốt |
|---|---|---|
| `src/LuyenThi.Domain/` | Entity thuần, không phụ thuộc host/UI | `Models.cs` |
| `src/LuyenThi.Application/` | Quy tắc nghiệp vụ + các port (interface) | `ExamService.cs`, `CsvQuestions.cs`, `IExamRepository.cs`, `DataChangeNotifier.cs` |
| `src/LuyenThi.Access/` | Auth, RBAC, hashing, phiên, lưu tài khoản | `AuthService.cs`, `PasswordHashing.cs`, `SqliteAccountRepository.cs`, `Accounts.cs` |
| `src/LuyenThi.Infrastructure/` | SQLite exam repo, dữ liệu mẫu, AI mock, DI | `SqliteExamRepository.cs`, `DemoQuestionGenerator.cs`, `DependencyInjection.cs` |
| `src/LuyenThi.UI/` | Razor Class Library dùng chung (trang + CSS) | `Components/Pages/*.razor`, `Components/Layout/MainLayout.razor`, `Components/Shared/MathText.razor` |
| `src/LuyenThi.Web/` | Host ASP.NET Core **Blazor Server** (`InteractiveServer`) | `Program.cs`, `WebAuth.cs`, `Components/App.razor` |
| `src/LuyenThi.WinForms/` | Host Windows Forms + `BlazorWebView` (`net10.0-windows`) | `Program.cs`, `MainForm.cs` |
| `tests/LuyenThi.Tests/` | xUnit v3 | `ExamServiceAndRepositoryTests.cs`, `CsvQuestionsTests.cs`, `PasswordHashingAndAuthTests.cs`, `DemoQuestionGeneratorTests.cs` |

**Chuỗi phụ thuộc:** `Domain` ← `Application` ← (`Access`, `Infrastructure`) ← (`UI`, `Web`, `WinForms`). `Access` và `Infrastructure` cùng tham chiếu `Application`; hai host đăng ký cùng bộ dịch vụ qua `Infrastructure.DependencyInjection.AddExamServices` + `Access.DependencyInjection.AddAccessServices`.

**Đường dẫn DB:**
- Web mặc định: `%LOCALAPPDATA%\LuyenThi\LuyenThi.db` (override bằng biến môi trường `LUYENTHI_DATABASE_PATH`).
- WinForms mặc định: `LuyenThi.db` cạnh executable (override bằng `LUYENTHI_DATABASE_PATH`).
- Hai bảng khác nhau (`Accounts` vs exam tables) nằm **cùng một file SQLite**, do 2 repository riêng biệt mở kết nối độc lập.
- File JSON cũ để migrate: `%LOCALAPPDATA%\LuyenThi\exam-data.json`.

**Build/verify nhanh:**
```powershell
dotnet build LuyenThi.sln
dotnet run --project src/LuyenThi.Web          # http://localhost:5199
dotnet run --project src/LuyenThi.WinForms
dotnet test
```

---

## 2. Trạng thái hiện tại — các hạng mục đã hoàn thiện

Những điểm dưới đây **đã được cài trong code** (đừng "sửa lại" như thể chúng còn thiếu):

- **Granular persistence** — `IExamRepository` và `SqliteExamRepository` dùng INSERT/UPDATE/DELETE từng thực thể; `SaveAsync` (wipe-and-rewrite) chỉ còn dùng khi seed/migrate lần đầu.
- **SQLite WAL** — cả 2 repo bật `PRAGMA journal_mode=WAL; synchronous=NORMAL; foreign_keys=ON; busy_timeout=30000`.
- **`ExamService` stateless** — không còn cache `AppState` in-memory; mỗi lần gọi đọc tươi từ DB. Giữ `SemaphoreSlim gate` (singleton) để tuần tự hóa read-modify-write trong process.
- **Cơ chế thông báo thay đổi** — `IDataChangeNotifier` (singleton) + 6 trang (`Home`, `QuestionBanks`, `BuildExam`, `SavedExams`, `History`, `AiReview`) tự reload khi có mutation từ circuit khác. (`TakeExam` cố ý KHÔNG đăng ký để không làm gián đoạn bài đang làm.)
- **Ẩn đáp án khi làm bài** — `GetPaperForExamAsync` trả đề đã lược `CorrectOptionIndex`/`Explanation`; đáp án chỉ có qua `GetPaperForReviewAsync` sau khi nộp + có quyền.
- **AccessToken ngoài URL** — token lượt thi lưu trong `sessionStorage` (khóa `luyenthi:token:{attemptId}`), không còn trong query string.
- **Tắt prerender** — `App.razor` dùng `InteractiveServerRenderMode(prerender: false)`.
- **Bảo vệ lượt thi** — `AccessToken` (24 bytes random) phát khi bắt đầu; bắt buộc khi trả lời/nộp/xem; chủ đề + Admin xem lại; chỉ Admin xóa.
- **Auth/RBAC** — Cookie auth (Web) + session in-memory (WinForms) qua `IAuthSessionClient`; Admin/Teacher; bắt buộc đổi mật khẩu khởi tạo; khóa/mở khóa tài khoản (`SetActiveAsync`); lockout 5 lần sai / 5 phút.
- **Teacher thấy ngân hàng mẫu** (`OwnerId == null`) ở chế độ chỉ đọc.
- **`AiQuestionDrafts.BankId` có `ON DELETE CASCADE`**.
- **DRY** — `CalculateScore`, `TextHelper.Initials`, `WeekdayGreeting` đã tách helper; render LaTeX lồng braces đã xử lý bằng parser đệ quy (`MathText.ReadGroup`).
- **Bộ test xUnit v3** phủ CSV, password hashing, auth lockout/lifecycle, exam CRUD + cascade + token + sanitize review + bảo vệ attempt cũ.
- **Bảo vệ lượt thi cũ (S1)** — `HasValidToken` không còn coi `AccessToken` rỗng là hợp lệ; attempt cũ chỉ chủ đề/Admin xem được qua `actorId`.
- **Lockout bền vững + chống dò username (S2)** — lockout lưu DB (`FailedLoginAttempts`), sống sót qua restart; unknown/inactive account chạy PBKDF2 giả để cân bằng thời gian.
- **Vệ sinh API (S4)** — bỏ tham số `actorId` thừa ở `SaveAnswerAsync`/`MarkSkippedAsync`/`SubmitAsync`.
- **Login không dùng `eval` (S5)** — `WebAuth` gọi hàm JS có tên `luyenThiAuth.login/refresh` (`wwwroot/auth.js`) thay cho `eval` + string injection.
- **Vá lỗ hổng SQLite (C8)** — thêm `SQLitePCLRaw.bundle_e_sqlite3` 2.1.14 (tham chiếu trực tiếp) để override bản 2.1.11 bị lỗi GHSA-2m69-gcr7-jv3q (CVE-2025-6965).

---

## 3. Core Contracts (trích sẵn)

### 3.1 Domain Models — `src/LuyenThi.Domain/Models.cs`
```csharp
public sealed class QuestionBank { Guid Id; Guid? OwnerId; string Name; string Topic; List<Question> Questions; }
public sealed class Question { Guid Id; string Prompt; List<string> Options; int CorrectOptionIndex; string Explanation; }
public sealed class ExamPaper { Guid Id; Guid? OwnerId; string Name; List<Guid> SourceBankIds; int DurationMinutes; decimal PointsPerQuestion; DateTimeOffset CreatedAt; bool IsArchived; List<PaperQuestion> Questions; }
public sealed class PaperQuestion { Guid Id; Guid SourceQuestionId; string Prompt; List<string> Options; int CorrectOptionIndex; string Explanation; decimal Points; }
public sealed class ExamAttempt { Guid Id; Guid ExamPaperId; string ParticipantName; string ParticipantCode; string ClassName; DateTimeOffset StartedAt; DateTimeOffset? SubmittedAt; Dictionary<Guid,int> Answers; HashSet<Guid> SkippedQuestionIds; decimal Score; string AccessToken; bool IsSubmitted; }
public sealed class AiQuestionDraft { Guid Id; Guid BankId; Question Question; string ReviewState; }
public sealed class AppState { List<QuestionBank> Banks; List<ExamPaper> Papers; List<ExamAttempt> Attempts; List<AiQuestionDraft> AiDrafts; }
public sealed record ParticipantInfo(string Name, string Code, string ClassName);
public sealed record PaperSource(Guid BankId, int QuestionCount, decimal PointsPerQuestion);
public sealed record PaperSetup(string Name, IReadOnlyList<PaperSource> Sources, int DurationMinutes, bool Shuffle);
public sealed record StartedAttempt(Guid AttemptId, string AccessToken);
```

### 3.2 Application Ports — `src/LuyenThi.Application/IExamRepository.cs`
```csharp
public interface IExamRepository {
    Task<AppState> LoadAsync(CancellationToken ct = default);
    Task SaveAsync(AppState state, CancellationToken ct = default);            // chỉ dùng khi seed/migrate
    Task InsertBankAsync(QuestionBank bank, CancellationToken ct = default);
    Task UpdateBankAsync(Guid bankId, string name, string topic, CancellationToken ct = default);
    Task DeleteBankAsync(Guid bankId, CancellationToken ct = default);
    Task InsertQuestionsAsync(Guid bankId, IReadOnlyList<Question> questions, CancellationToken ct = default);
    Task UpdateQuestionAsync(Question question, CancellationToken ct = default);
    Task DeleteQuestionAsync(Guid bankId, Guid questionId, CancellationToken ct = default);
    Task InsertPaperAsync(ExamPaper paper, CancellationToken ct = default);
    Task UpdatePaperAsync(Guid paperId, string name, int durationMinutes, CancellationToken ct = default);
    Task ArchivePaperAsync(Guid paperId, CancellationToken ct = default);
    Task InsertAttemptAsync(ExamAttempt attempt, CancellationToken ct = default);
    Task UpdateAttemptAsync(ExamAttempt attempt, CancellationToken ct = default);
    Task DeleteAttemptAsync(Guid attemptId, CancellationToken ct = default);
    Task InsertAiDraftsAsync(IReadOnlyList<AiQuestionDraft> drafts, CancellationToken ct = default);
    Task UpdateAiDraftStateAsync(Guid draftId, string reviewState, Question? acceptedQuestion = null, Guid? acceptedBankId = null, CancellationToken ct = default);
}
public interface IQuestionGenerator { Task<IReadOnlyList<Question>> GenerateAsync(QuestionBank bank, int count, CancellationToken ct = default); }

public interface IExamService {
    Task<AppState> GetStateAsync(Guid actorId);
    Task<AppState> GetPublicCatalogAsync();
    Task<ExamPaper?> GetPaperForExamAsync(Guid paperId);                              // lược đáp án + giải thích
    Task<ExamPaper?> GetPaperForReviewAsync(Guid attemptId, string? accessToken = null, Guid? actorId = null); // đủ đáp án, yêu cầu đã nộp + có quyền
    Task<Guid> CreateBankAsync(Guid actorId, string name, string topic);
    Task UpdateBankAsync(Guid actorId, Guid bankId, string name, string topic);
    Task DeleteBankAsync(Guid actorId, Guid bankId);
    Task<Guid> AddQuestionAsync(Guid actorId, Guid bankId, Question question);
    Task UpdateQuestionAsync(Guid actorId, Guid bankId, Question question);
    Task DeleteQuestionAsync(Guid actorId, Guid bankId, Guid questionId);
    Task<int> ImportQuestionsAsync(Guid actorId, Guid bankId, string csv);
    Task<Guid> CreatePaperAsync(Guid actorId, PaperSetup setup);
    Task UpdatePaperAsync(Guid actorId, Guid paperId, string name, int durationMinutes);
    Task DeletePaperAsync(Guid actorId, Guid paperId);                                // soft-delete: IsArchived = true
    Task<StartedAttempt> StartAttemptAsync(Guid paperId, ParticipantInfo participant);
    Task<ExamAttempt?> GetAttemptAsync(Guid attemptId, string? accessToken = null, Guid? actorId = null);
    Task SaveAnswerAsync(Guid attemptId, Guid questionId, int optionIndex, string? accessToken = null, Guid? actorId = null);
    Task MarkSkippedAsync(Guid attemptId, Guid questionId, string? accessToken = null, Guid? actorId = null);
    Task SubmitAsync(Guid attemptId, string? accessToken = null, Guid? actorId = null);
    Task DeleteAttemptAsync(Guid actorId, Guid attemptId);
    Task GenerateAiDraftsAsync(Guid actorId, Guid bankId, int count);
    Task ReviewAiDraftAsync(Guid actorId, Guid draftId, bool accept);
}
public interface IExamAccessPolicy {
    Task EnsureAuthenticatedAsync(Guid actorId);
    Task<bool> IsAdministratorAsync(Guid actorId);
    Task EnsureCanManageAsync(Guid actorId, Guid? ownerId);
}
```

### 3.3 Notifier thay đổi — `src/LuyenThi.Application/DataChangeNotifier.cs`
```csharp
public interface IDataChangeNotifier { event Action? Changed; void NotifyChanged(); }
public sealed class DataChangeNotifier : IDataChangeNotifier { public event Action? Changed; public void NotifyChanged() => Changed?.Invoke(); }
```
- Đăng ký `AddSingleton` trong `AddExamServices`.
- `ExamService.MutateAsync(change, notify: true)` gọi `NotifyChanged()` SAU khi nhả `gate` và chỉ khi thành công. `SaveAnswerAsync`/`MarkSkippedAsync` truyền `notify: false` để tránh làm mới hàng loạt theo từng nhịp trả lời.
- Các trang đăng ký `DataChange.Changed += OnDataChanged` trong `OnInitializedAsync`, hủy trong `Dispose`; handler dùng `_ = InvokeAsync(async () => { await Reload(); StateHasChanged(); })`.

### 3.4 Access Contracts — `src/LuyenThi.Access/Accounts.cs` + `AuthService.cs`
```csharp
public enum AccountRole { Admin, Teacher }
public sealed record SignedInUser(Guid Id, string Username, string DisplayName, AccountRole Role, bool MustChangePassword);
public sealed record AccountSummary(Guid Id, string Username, string DisplayName, AccountRole Role, bool IsActive, bool MustChangePassword);
public interface IUserSession { SignedInUser? CurrentUser { get; } bool IsAdministrator { get; } bool CanManage(Guid? ownerId); void SignIn(SignedInUser user); void SignOut(); }
public interface IAuthService {
    Task<SignedInUser?> AuthenticateAsync(string username, string password);
    Task<SignedInUser?> GetUserAsync(Guid actorId);
    Task<IReadOnlyList<AccountSummary>> GetAccountsAsync(Guid actorId);
    Task<Guid> CreateTeacherAsync(Guid actorId, string username, string displayName, string initialPassword);
    Task ChangePasswordAsync(Guid actorId, string currentPassword, string newPassword);
    Task ResetTeacherPasswordAsync(Guid actorId, Guid targetId, string newPassword);
    Task SetActiveAsync(Guid actorId, Guid targetId, bool isActive);
}
public interface IAuthSessionClient { Task<SignedInUser?> SignInAsync(string username, string password); Task RefreshAsync(SignedInUser user); Task SignOutAsync(); }
```
- `AuthService : IAuthService, IExamAccessPolicy` (internal).
- `UserSession : IUserSession` — Web thay bằng `WebUserSession` (Scoped), WinForms dùng `UserSession` (Scoped).
- `PasswordHashing`: PBKDF2-SHA256, `Iterations = 600_000`, salt 16B, hash 32B; verify cả hash ASP.NET Identity v3 cũ.
- Lockout: `MaxFailedAttempts = 5`, `LockoutWindow = 5 phút`, lưu DB trong bảng `FailedLoginAttempts`; unknown/inactive account chạy PBKDF2 giả để chống timing side-channel.

### 3.5 SQLite Schema (DDL hiện tại, từ `SqliteExamRepository.cs` + `SqliteAccountRepository.cs`)
```sql
QuestionBanks(Id TEXT PK, Name TEXT NOT NULL, Topic TEXT NOT NULL, OwnerId TEXT NULL)
Questions(Id TEXT PK, BankId TEXT NOT NULL REFERENCES QuestionBanks(Id) ON DELETE CASCADE,
          Prompt TEXT NOT NULL, OptionsJson TEXT NOT NULL, CorrectOptionIndex INTEGER NOT NULL, Explanation TEXT NOT NULL)
  + INDEX IX_Questions_BankId(BankId)
ExamPapers(Id TEXT PK, Name TEXT NOT NULL, SourceBankIdsJson TEXT NOT NULL, DurationMinutes INTEGER NOT NULL,
           PointsPerQuestion TEXT NOT NULL, CreatedAt TEXT NOT NULL, OwnerId TEXT NULL, IsArchived INTEGER NOT NULL DEFAULT 0)
PaperQuestions(Id TEXT PK, PaperId TEXT NOT NULL REFERENCES ExamPapers(Id) ON DELETE CASCADE, SourceQuestionId TEXT NOT NULL,
               Prompt TEXT NOT NULL, OptionsJson TEXT NOT NULL, CorrectOptionIndex INTEGER NOT NULL, Explanation TEXT NOT NULL, Points TEXT NOT NULL)
  + INDEX IX_PaperQuestions_PaperId(PaperId)
ExamAttempts(Id TEXT PK, PaperId TEXT NOT NULL REFERENCES ExamPapers(Id), ParticipantName TEXT NOT NULL,
             ParticipantCode TEXT NOT NULL, ClassName TEXT NOT NULL, StartedAt TEXT NOT NULL, SubmittedAt TEXT NULL,
             AnswersJson TEXT NOT NULL, SkippedQuestionIdsJson TEXT NOT NULL, Score TEXT NOT NULL, AccessToken TEXT NOT NULL DEFAULT '')
AiQuestionDrafts(Id TEXT PK, BankId TEXT NOT NULL REFERENCES QuestionBanks(Id) ON DELETE CASCADE,
                 QuestionJson TEXT NOT NULL, ReviewState TEXT NOT NULL)

Accounts(Id TEXT PK, Username TEXT NOT NULL, NormalizedUsername TEXT NOT NULL UNIQUE, DisplayName TEXT NOT NULL,
         PasswordHash TEXT NOT NULL, Role TEXT NOT NULL, IsActive INTEGER NOT NULL DEFAULT 1,
         MustChangePassword INTEGER NOT NULL DEFAULT 0, CreatedAt TEXT NOT NULL)
FailedLoginAttempts(Username TEXT PK, Failures INTEGER NOT NULL, LastFailure TEXT NOT NULL)
```
- Chuỗi JSON dùng `System.Text.Json` với `JsonSerializerDefaults.Web`.
- Seed admin mặc định: `admin` / `123456`, `MustChangePassword = true`, `Id = a1d74558-b78d-4e1d-b527-8b626af5dd88`, `Role = Admin`.
- Migration cột thủ công qua `EnsureColumnAsync` (đã áp dụng cho `QuestionBanks.OwnerId`, `ExamPapers.OwnerId`, `ExamPapers.IsArchived`, `ExamAttempts.AccessToken`).

---

## 4. Điểm còn lại cần tối ưu / hoàn thiện

### 4.1 Bảo mật — đã xử lý & rủi ro còn chấp nhận

Đã xử lý (xem mục 2): **S1** (chặn attempt cũ không token), **S2** (lockout DB + chống dò username), **S4** (bỏ tham số `actorId` thừa), **S5** (bỏ `eval`).

Còn chấp nhận / ghi nhận:
- **S3 — mật khẩu admin mặc định `admin/123456`.** Đã có `MustChangePassword` bắt buộc đổi. Người dùng chốt: tự đổi mật khẩu thủ công trước khi public, không cần sinh ngẫu nhiên.
- **Rate-limit theo IP (tùy chọn).** Lockout hiện theo username (đủ cho local/LAN). Nếu deploy công khai sau reverse-proxy, cân nhắc thêm khóa theo IP — cần `IHttpContextAccessor` ở Web (WinForms không có khái niệm IP).

### 4.2 Chức năng — ưu tiên cao

**F1. AI generator vẫn là mock.**
- `DemoQuestionGenerator` chỉ sinh câu minh họa. `IQuestionGenerator` đã là ranh giới tích hợp; cần adapter gọi LLM thật (Gemini/OpenAI-compatible) + key từ cấu hình bảo mật, giữ nguyên luồng duyệt.

**F2. Không có `appsettings.json` / secret management cho Web.**
- Mọi cấu hình qua env var (`Program.cs`). Khi tích hợp AI cần nơi chứa API key an toàn (User Secrets / appsettings / env).

**F3. Lượt thi bị bỏ dở không tự đóng.**
- Nếu thí sinh đóng trình duyệt giữa chừng, attempt "in-progress" tồn tại mãi; điểm chỉ được tính khi có người mở lại (`GetAttemptAsync` lazy-finalize). Nên finalize khi đọc `GetStateAsync` hoặc thêm job nền.

### 4.3 Tính nhất quán & vệ sinh — trung bình

- **C1.** `CreatePaperAsync` không chặn `DurationMinutes` max 300 (chỉ `Math.Max(1,...)`) trong khi `UpdatePaperAsync` chặn 1..300. Thống nhất validate.
- **C2.** `Home.razor` stat "Lượt làm bài" đếm cả attempt đang làm (`Attempts.Count`), không nhất quán với History (chỉ tính đã nộp).
- **C3.** Import CSV fail-toàn-bộ khi một hàng có `CorrectIndex` ngoài phạm vi (throw qua `ValidateQuestion`); nên bỏ qua hàng lỗi và báo cáo.
- **C4.** `DemoQuestionGenerator` while-loop sinh option không có giới hạn lặp (thực tế luôn thoát, nhưng nên thêm `maxIterations` phòng thủ).
- **C5.** Renderer LaTeX (`MathText`) chỉ hỗ trợ `\frac`, `\sqrt` và vài ký hiệu; nếu cần LaTeX đầy đủ, chuyển KaTeX/MathJax.
- **C6.** Ba file log rác ở gốc repo (`access-walk*.log`, `restore-access.log`) + thư mục `.github/` rỗng (chưa có CI). Thêm `.gitignore` + workflow build/test.
- **C7.** Không có phân trang; toàn bộ ngân hàng/đề/lượt thi nạp vào RAM. Chấp nhận được cho local demo, cần đánh giá khi deploy.

---

## 5. Confirmation Gate — Hỏi User trước khi code các hạng mục mở

1. **Tích hợp AI thật (F1):** có thay `DemoQuestionGenerator` bằng nhà cung cấp thật (Gemini/OpenAI, key từ env/appsettings) không, hay giữ mock và chỉ tối ưu lõi + bảo mật?
2. **Mô hình triển khai:** mục tiêu là **local đơn người dùng** hay **nhiều giáo viên dùng chung qua Web**? Ảnh hưởng tới rate-limit theo IP (tùy chọn), F3 (job đóng lượt bỏ dở) và C7 (phân trang).
3. **Bảo vệ bài thi của học sinh chưa đăng nhập:** hiện token nằm trong `sessionStorage` của trình duyệt. Có cần chuyển sang tài khoản học sinh / `ProtectedSessionStorage` (mã hóa server-side) không?
