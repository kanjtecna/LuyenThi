# HANDOFF.md — Bàn giao Kiến trúc & Kế hoạch Tối ưu Dự án `LuyenThi`

> **Mục tiêu:** cung cấp đủ ngữ cảnh để một AI Developer khác **tối ưu / nâng cấp / hoàn thiện ngay** mà **không cần quét lại source**. Mọi hạng mục đều kèm đường dẫn file, tên class/function và phạm vi dòng chính xác. File này chỉ mô tả — **không được sửa code khi chưa qua Confirmation Gate**.

---

## 1. Tổng quan Kiến trúc

Stack: **.NET 10 / C# 14**, `Nullable` + `ImplicitUsings` enable (`Directory.Build.props`). Kiến trúc 6 project + 1 Razor Class Library dùng chung cho 2 host:

| Project | Vai trò | File chủ chốt |
|---|---|---|
| `src/LuyenThi.Domain/` | Entity thuần, không phụ thuộc host/UI | `Models.cs` |
| `src/LuyenThi.Application/` | Quy tắc nghiệp vụ + các port (interface) | `ExamService.cs`, `CsvQuestions.cs`, `IExamRepository.cs` |
| `src/LuyenThi.Access/` | Auth, RBAC, hashing, phiên, lưu tài khoản | `AuthService.cs`, `PasswordHashing.cs`, `SqliteAccountRepository.cs`, `Accounts.cs` |
| `src/LuyenThi.Infrastructure/` | SQLite exam repo, dữ liệu mẫu, AI mock, DI | `SqliteExamRepository.cs`, `DemoQuestionGenerator.cs`, `DependencyInjection.cs` |
| `src/LuyenThi.UI/` | Razor Class Library dùng chung (trang + CSS) | `Components/Pages/*.razor`, `Components/Layout/MainLayout.razor`, `Components/Shared/MathText.razor` |
| `src/LuyenThi.Web/` | Host ASP.NET Core **Blazor Server** (`InteractiveServer`) | `Program.cs`, `Components/App.razor` |
| `src/LuyenThi.WinForms/` | Host Windows Forms + `BlazorWebView` (`net10.0-windows`) | `Program.cs`, `MainForm.cs` |

**Chuỗi phụ thuộc:** `Domain` ← `Application` ← (`Access`, `Infrastructure`) ← (`UI`, `Web`, `WinForms`). `Access` và `Infrastructure` cùng tham chiếu `Application`; cả hai host đăng ký cùng bộ dịch vụ qua `Infrastructure.DependencyInjection.AddExamServices` + `Access.DependencyInjection.AddAccessServices`.

**Đường dẫn DB (quan trọng):**
- Web mặc định: `%LOCALAPPDATA%\LuyenThi\LuyenThi.db` (override bằng biến môi trường `LUYENTHI_DATABASE_PATH`).
- WinForms mặc định: `LuyenThi.db` cạnh executable (override bằng `LUYENTHI_DATABASE_PATH`).
- Hai bảng khác nhau (`Accounts` vs exam tables) nằm **cùng một file SQLite**, do 2 repository riêng biệt mở kết nối độc lập.
- File JSON cũ để migrate: `%LOCALAPPDATA%\LuyenThi\exam-data.json`.

**Build/verify nhanh:**
```powershell
dotnet build LuyenThi.sln
dotnet run --project src/LuyenThi.Web          # http://localhost:5199
dotnet run --project src/LuyenThi.WinForms
```

---

## 2. Whitelist & Blacklist

### 2.1 Whitelist (được đọc và chỉnh sửa)
**Domain / Application**
- `src/LuyenThi.Domain/Models.cs`
- `src/LuyenThi.Application/IExamRepository.cs`
- `src/LuyenThi.Application/ExamService.cs`
- `src/LuyenThi.Application/CsvQuestions.cs`

**Access**
- `src/LuyenThi.Access/Accounts.cs`
- `src/LuyenThi.Access/AuthService.cs`
- `src/LuyenThi.Access/PasswordHashing.cs`
- `src/LuyenThi.Access/SqliteAccountRepository.cs`
- `src/LuyenThi.Access/DependencyInjection.cs`

**Infrastructure**
- `src/LuyenThi.Infrastructure/SqliteExamRepository.cs`
- `src/LuyenThi.Infrastructure/DemoQuestionGenerator.cs`
- `src/LuyenThi.Infrastructure/DependencyInjection.cs`

**UI / Hosts**
- `src/LuyenThi.UI/Components/Layout/MainLayout.razor`
- `src/LuyenThi.UI/Components/Shared/MathText.razor`
- `src/LuyenThi.UI/Components/Pages/Login.razor`
- `src/LuyenThi.UI/Components/Pages/Home.razor`
- `src/LuyenThi.UI/Components/Pages/Accounts.razor`
- `src/LuyenThi.UI/Components/Pages/ChangePassword.razor`
- `src/LuyenThi.UI/Components/Pages/QuestionBanks.razor`
- `src/LuyenThi.UI/Components/Pages/BuildExam.razor`
- `src/LuyenThi.UI/Components/Pages/SavedExams.razor`
- `src/LuyenThi.UI/Components/Pages/TakeExam.razor`
- `src/LuyenThi.UI/Components/Pages/History.razor`
- `src/LuyenThi.UI/Components/Pages/AiReview.razor`
- `src/LuyenThi.Web/Program.cs`
- `src/LuyenThi.Web/Components/App.razor`
- `src/LuyenThi.WinForms/Program.cs`

**Tests (cần tạo mới, thêm vào `.sln`)**
- `tests/LuyenThi.Tests/` (xUnit)

### 2.2 Blacklist (TUYỆT ĐỐI không đụng)
- `bin/`, `obj/`, `publish/`, `.vs/`, `.git/`, `.github/`
- `*.log` ở gốc (`access-walk-serial.log`, `access-walk.log`, `restore-access.log`)
- `samples/questions-template.csv` (tài liệu mẫu, giữ nguyên)
- `src/LuyenThi.UI/wwwroot/site.css`, `src/LuyenThi.UI/wwwroot/font-scale.css` (chỉ thêm class mới nếu tính năng mới đã được xác nhận ở Confirmation Gate)
- `src/LuyenThi.WinForms/MainForm.cs`, `src/LuyenThi.WinForms/wwwroot/index.html` (shell host WebView2, không phải đối tượng tối ưu)
- `Directory.Build.props`, `.gitignore`, các file `*.csproj` (chỉ sửa khi thêm package/project mới và đã xác nhận)
- `src/LuyenThi.Web/Properties/launchSettings.json`

---

## 3. Core Contracts (trích sẵn, không cần mở file định nghĩa)

### 3.1 Domain Models — `src/LuyenThi.Domain/Models.cs`
```csharp
public sealed class QuestionBank {
    Guid Id = Guid.NewGuid(); Guid? OwnerId; string Name = ""; string Topic = "";
    List<Question> Questions = [];
}
public sealed class Question {
    Guid Id = Guid.NewGuid(); string Prompt = ""; List<string> Options = [];
    int CorrectOptionIndex; string Explanation = "";
}
public sealed class ExamPaper {
    Guid Id = Guid.NewGuid(); Guid? OwnerId; string Name = "Đề luyện tập";
    List<Guid> SourceBankIds = []; int DurationMinutes = 30; decimal PointsPerQuestion = 1m;
    DateTimeOffset CreatedAt = DateTimeOffset.UtcNow; bool IsArchived; List<PaperQuestion> Questions = [];
}
public sealed class PaperQuestion {
    Guid Id = Guid.NewGuid(); Guid SourceQuestionId; string Prompt = ""; List<string> Options = [];
    int CorrectOptionIndex; string Explanation = ""; decimal Points = 1m;
}
public sealed class ExamAttempt {
    Guid Id = Guid.NewGuid(); Guid ExamPaperId; string ParticipantName = ""; string ParticipantCode = "";
    string ClassName = ""; DateTimeOffset StartedAt = DateTimeOffset.UtcNow; DateTimeOffset? SubmittedAt;
    Dictionary<Guid,int> Answers = []; HashSet<Guid> SkippedQuestionIds = []; decimal Score;
    bool IsSubmitted => SubmittedAt is not null;
}
public sealed class AiQuestionDraft { Guid Id = Guid.NewGuid(); Guid BankId; Question Question = new(); string ReviewState = "Pending"; }
public sealed class AppState { List<QuestionBank> Banks = []; List<ExamPaper> Papers = []; List<ExamAttempt> Attempts = []; List<AiQuestionDraft> AiDrafts = []; }
public sealed record ParticipantInfo(string Name, string Code, string ClassName);
public sealed record PaperSetup(string Name, IReadOnlyList<Guid> BankIds, int QuestionCount, decimal PointsPerQuestion, int DurationMinutes, bool Shuffle);
```

### 3.2 Application Ports — `src/LuyenThi.Application/IExamRepository.cs` (dòng 5–45)
```csharp
public interface IExamRepository {
    Task<AppState> LoadAsync(CancellationToken ct = default);
    Task SaveAsync(AppState state, CancellationToken ct = default);
}
public interface IQuestionGenerator {
    Task<IReadOnlyList<Question>> GenerateAsync(QuestionBank bank, int count, CancellationToken ct = default);
}
public interface IExamService {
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
    Task DeletePaperAsync(Guid actorId, Guid paperId);   // soft-delete: IsArchived = true
    Task<Guid> StartAttemptAsync(Guid paperId, ParticipantInfo participant);
    Task<ExamAttempt?> GetAttemptAsync(Guid attemptId);
    Task SaveAnswerAsync(Guid attemptId, Guid questionId, int optionIndex);
    Task MarkSkippedAsync(Guid attemptId, Guid questionId);
    Task SubmitAsync(Guid attemptId);
    Task GenerateAiDraftsAsync(Guid actorId, Guid bankId, int count);
    Task ReviewAiDraftAsync(Guid actorId, Guid draftId, bool accept);
}
public interface IExamAccessPolicy {
    Task EnsureAuthenticatedAsync(Guid actorId);
    Task<bool> IsAdministratorAsync(Guid actorId);
    Task EnsureCanManageAsync(Guid actorId, Guid? ownerId);
}
```

### 3.3 Access Contracts — `src/LuyenThi.Access/Accounts.cs` + `AuthService.cs`
```csharp
public enum AccountRole { Admin, Teacher }
public sealed record SignedInUser(Guid Id, string Username, string DisplayName, AccountRole Role, bool MustChangePassword);
public sealed record AccountSummary(Guid Id, string Username, string DisplayName, AccountRole Role, bool IsActive, bool MustChangePassword);
public interface IUserSession {
    SignedInUser? CurrentUser { get; }
    bool IsAdministrator { get; }
    bool CanManage(Guid? ownerId);      // Admin || ownerId == user.Id
    void SignIn(SignedInUser user); void SignOut();
}
public interface IAuthService {
    Task<SignedInUser?> AuthenticateAsync(string username, string password);
    Task<IReadOnlyList<AccountSummary>> GetAccountsAsync(Guid actorId);
    Task<Guid> CreateTeacherAsync(Guid actorId, string username, string displayName, string initialPassword);
    Task ChangePasswordAsync(Guid actorId, string currentPassword, string newPassword);
    Task ResetTeacherPasswordAsync(Guid actorId, Guid targetId, string newPassword);
}
internal interface IAccountRepository {
    Task<StoredAccount?> FindByUsernameAsync(string username, CancellationToken ct = default);
    Task<StoredAccount?> FindByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<StoredAccount>> GetAllAsync(CancellationToken ct = default);
    Task InsertAsync(StoredAccount account, CancellationToken ct = default);
    Task UpdatePasswordAsync(Guid id, string passwordHash, bool mustChangePassword, CancellationToken ct = default);
}
internal sealed class StoredAccount {
    Guid Id; string Username = ""; string NormalizedUsername = ""; string DisplayName = ""; string PasswordHash = "";
    AccountRole Role; bool IsActive = true; bool MustChangePassword; DateTimeOffset CreatedAt = DateTimeOffset.UtcNow;
}
```
- `AuthService : IAuthService, IExamAccessPolicy` (`AuthService.cs:5`) — nội bộ `internal`.
- `UserSession : IUserSession` (`Accounts.cs:54-61`) — **đăng ký `AddScoped`** tại `Access/DependencyInjection.cs:14`.
- `PasswordHashing` (`PasswordHashing.cs:8`): PBKDF2-SHA256, `Iterations = 600_000`, salt 16B, hash 32B; hỗ trợ verify hash ASP.NET Identity v3 cũ (dòng 40–64).

### 3.4 SQLite Schema (đã trích đầy đủ từ DDL)

**Exam tables — `src/LuyenThi.Infrastructure/SqliteExamRepository.cs:82-137`:**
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
             AnswersJson TEXT NOT NULL, SkippedQuestionIdsJson TEXT NOT NULL, Score TEXT NOT NULL)
AiQuestionDrafts(Id TEXT PK, BankId TEXT NOT NULL REFERENCES QuestionBanks(Id),   -- KHÔNG có ON DELETE CASCADE
                 QuestionJson TEXT NOT NULL, ReviewState TEXT NOT NULL)
```

**Account table — `src/LuyenThi.Access/SqliteAccountRepository.cs:89-99`:**
```sql
Accounts(Id TEXT PK, Username TEXT NOT NULL, NormalizedUsername TEXT NOT NULL UNIQUE, DisplayName TEXT NOT NULL,
         PasswordHash TEXT NOT NULL, Role TEXT NOT NULL, IsActive INTEGER NOT NULL DEFAULT 1,
         MustChangePassword INTEGER NOT NULL DEFAULT 0, CreatedAt TEXT NOT NULL)
```
- Seed mặc định khi bảng rỗng (`SqliteAccountRepository.cs:109-122`): `admin` / `123456`, `MustChangePassword = true`, `Id = a1d74558-b78d-4e1d-b527-8b626af5dd88`, `Role = Admin`.

> Chuỗi JSON trong cột `*Json` dùng `System.Text.Json` với `JsonSerializerDefaults.Web` (`SqliteExamRepository.cs:12`).

---

## 4. Điểm nghẽn & Phương án Tối ưu (kèm file + dòng cụ thể)

### 4.1 Hiệu năng & Đồng bộ dữ liệu — Critical

**A1. Wipe-and-rewrite toàn bộ DB ở mỗi lần ghi.**
- *Hiện trạng:* `ExamService.MutateAsync` (`ExamService.cs:19-29`) gọi `repository.SaveAsync(state)` sau **mọi** thay đổi, kể cả mỗi lần chọn đáp án (`SaveAnswerAsync` `ExamService.cs:270-278`) và bỏ qua câu (`MarkSkippedAsync` `ExamService.cs:280-285`). `SqliteExamRepository.SaveCoreAsync` (`SqliteExamRepository.cs:230-257`) thực thi `DELETE FROM` cả 6 bảng rồi `INSERT` lại toàn bộ.
- *Hậu quả:* chi phí $O(N)$ theo tổng dữ liệu; giữ write-lock lâu; nghẽn khi nhiều thí sinh thi đồng thời trên `LuyenThi.Web`.
- *Phương án:* mở rộng `IExamRepository` (`IExamRepository.cs:5-9`) sang **granular persistence**: `InsertBankAsync/UpdateBankAsync/DeleteBankAsync`, `InsertQuestionAsync/UpdateQuestionAsync/DeleteQuestionAsync/InsertQuestionsAsync`, `InsertPaperAsync/UpdatePaperAsync/ArchivePaperAsync`, `InsertAttemptAsync/UpdateAttemptProgressAsync/SubmitAttemptAsync`, `InsertAiDraftsAsync/UpdateAiDraftReviewAsync`. Giữ `LoadAsync` cho lần đọc đầu; trong `ExamService` chỉ mutate item tương ứng trong RAM rồi gọi câu lệnh SQL đơn lẻ.

**A2. `ExamService` là singleton + cache in-memory chia sẻ trên mọi circuit Web.**
- *Hiện trạng:* `Infrastructure/DependencyInjection.cs:16` đăng ký `AddSingleton<IExamService, ExamService>()`. `ExamService` giữ `private AppState? state` (`ExamService.cs:8`) nạp 1 lần và không bao giờ invalidate.
- *Hậu quả:* trên Blazor Server, **tất cả người dùng dùng chung một instance**; nếu DB bị đổi ngoài process (hoặc giữa Web/WinForms trỏ cùng file) thì cache lỗi thời; mọi mutation serialize qua 1 `SemaphoreSlim` (`ExamService.cs:7`).
- *Phương án:* đánh giá đổi sang `Scoped` cho Web (mỗi circuit một instance, tải lại từ DB khi bắt đầu) **hoặc** chuyển hẳn sang đọc/ghi theo yêu cầu không giữ cache. Cần chốt ở Confirmation Gate Q1/Q3 vì ảnh hưởng đến mô hình auth và quyền.

**A3. Thiếu SQLite WAL mode.**
- *Hiện trạng:* `SqliteExamRepository.OpenAsync` (`SqliteExamRepository.cs:62-77`) và `SqliteAccountRepository.OpenAsync` (`SqliteAccountRepository.cs:130-139`) chỉ bật `PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 30000;`.
- *Phương án:* bật thêm `PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;` khi khởi tạo; tách helper `SqliteConnectionFactory` dùng chung cho 2 repo (tránh 2 bộ pragma lệch nhau).

**A4. `AiQuestionDrafts.BankId` thiếu `ON DELETE CASCADE`.**
- *Hiện trạng:* `SqliteExamRepository.cs:131-136` — `BankId REFERENCES QuestionBanks(Id)` không cascade. Hiện `DeleteBankAsync` xóa draft thủ công trước (`ExamService.cs:105`), nhưng khi chuyển sang granular `DELETE FROM QuestionBanks WHERE Id=$id` sẽ vướng FK.
- *Phương án:* thêm `ON DELETE CASCADE` cho `AiQuestionDrafts.BankId` (kèm migration cho DB cũ) hoặc giữ xóa thủ công có chủ đích trong transaction.

### 4.2 Bảo mật & Phân quyền — Critical

**B1. Mất phiên khi F5 / mất SignalR trên Web.**
- *Hiện trạng:* `IUserSession` đăng ký `AddScoped` (`Access/DependencyInjection.cs:14`) → mỗi circuit Blazor Server là 1 scope → F5 là mất đăng nhập. `LuyenThi.Web/Program.cs:7-10` đã cấu hình `DataProtection().PersistKeysToFileSystem(...)` nhưng chưa dùng Cookie Authentication hay `ProtectedSessionStorage`.
- *Phương án:* triển khai Cookie Authentication (hoặc `ProtectedSessionStorage` + `AuthenticationStateProvider`) cho Web; giữ `UserSession` in-memory cho WinForms.

**B2. Không kiểm tra quyền sở hữu khi sửa / nộp bài thi (integrity hole).**
- *Hiện trạng:* `SaveAnswerAsync`, `MarkSkippedAsync`, `SubmitAsync`, `GetAttemptAsync` (`ExamService.cs:251-293`) **không nhận `actorId` và không kiểm tra quyền** — chỉ cần biết `attemptId` (nằm ngay trong URL `/take/{PaperId}?attempt={AttemptId}`) là có thể xem, sửa đáp án, nộp bài của người khác. `GetPaperAsync` (`ExamService.cs:68-72`) cũng trả về nguyên `ExamPaper` (gồm `CorrectOptionIndex`/`Explanation`) mà không kiểm tra gì.
- *Phương án:* (1) thêm `actorId`/owner-check cho các thao tác attempt; (2) đối với lượt thi ẩn danh (học sinh chưa đăng nhập), phát **token/secret** khi `StartAttemptAsync` và yêu cầu token đó ở các lần `SaveAnswer/Submit/GetAttempt`; (3) chỉ cho Giáo viên sở hữu đề + Admin xem lại từ `/history`. Cần chốt ở Confirmation Gate Q3.

**B3. SSR prerender gây `NullReferenceException` trên trang yêu cầu đăng nhập.**
- *Hiện trạng:* `App.razor:12` dùng `<ExamApp @rendermode="InteractiveServer" />` (mặc định `prerender: true`). Khi truy cập trực tiếp `/`, `/banks`, `/build`, `/ai-review`, `/history`, `UserSession.CurrentUser` = `null` trong khi các trang dùng `UserSession.CurrentUser!.Id`: `Home.razor:15`, `QuestionBanks.razor:222`, `BuildExam.razor:30`, `AiReview.razor:19`, `History.razor:19`. `MainLayout.razor:91-96` gọi `NavigateTo("/login")` trong `OnInitialized()` nhưng có thể không chặn kịp `OnInitializedAsync()` của trang con.
- *Phương án:* null-check + return sớm ở các trang con; hoặc `<ExamApp @rendermode="new InteractiveServerRenderMode(prerender: false)" />`; hoặc chuyển sang `AuthorizeRouteView` chuẩn Blazor.

**B4. Lộ mật khẩu mặc định + không rate-limit.**
- *Hiện trạng:* `Login.razor:17` hiển thị công khai `admin / 123456`. `AuthService.AuthenticateAsync` (`AuthService.cs:7-16`) không giới hạn số lần thử sai → brute-force + CPU DoS (PBKDF2 600k vòng `PasswordHashing.cs:8`).
- *Phương án:* chỉ hiện mật khẩu mặc định khi tài khoản admin còn `MustChangePassword == true` và ở môi trường Development/WinForms; thêm rate-limit / temporary lockout theo username+IP.

**B5. Teacher không thấy ngân hàng mẫu (`OwnerId == null`).**
- *Hiện trạng:* `ExamService.GetStateAsync` (`ExamService.cs:37-45`) lọc `bank.OwnerId == actorId` cho Teacher → Teacher không thấy các bank mẫu (`OwnerId == null`), dù `QuestionBanks.razor:58-66,158-161` đã có UI badge `"Chỉ xem"`.
- *Phương án:* cho Teacher thấy bank `OwnerId == null` ở chế độ chỉ đọc (giữ `CanManage` trả `false`). Cần chốt ở Confirmation Gate Q2.

**B6. Thiếu Khóa/Mở khóa tài khoản.**
- *Hiện trạng:* `StoredAccount.IsActive` (`Accounts.cs:49`) và cột `IsActive` (`SqliteAccountRepository.cs:96`) đã có, nhưng `IAuthService` chưa có `SetActiveAsync` và `Accounts.razor` chưa có nút Khóa/Mở khóa. `GetAccountsAsync`/`Accounts.razor` chỉ hiện trạng thái `IsActive` gián tiếp qua `MustChangePassword` (`Accounts.razor:29`).

### 4.3 Lỗi logic, code lặp, tính năng chưa hoàn thiện

**C1. `TakeExam.razor` — cập nhật UI từ background thread.**
- *Hiện trạng:* `TakeExam.razor:89` gọi `await Submit()` trực tiếp trong `RunClockAsync` (loop `PeriodicTimer`) → khi hết giờ, `Submit()` → `ReloadAttempt()` cập nhật UI từ luồng timer, có thể văng `InvalidOperationException` trên Blazor Server.
- *Cách sửa:* `await InvokeAsync(async () => { await Submit(); StateHasChanged(); });`

**C2. `TakeExam.razor` — back-link sai route + thiếu guard chỉ số.**
- `TakeExam.razor:10` trỏ `<a href="/build">` → thí sinh chưa đăng nhập bấm vào sẽ bị đá sang `/login`. Đổi thành `href="/exams"`.
- `TakeExam.razor:19` truy cập `q.Options[q.CorrectOptionIndex]` và `q.Options[selected]` không kiểm tra biên; `Next()`/`Skip()`/`GoTo()` (`TakeExam.razor:98-102`) tăng `currentIndex` không clamp giới hạn. Nên thêm guard và clamp.

**C3. Giải thích không render LaTeX.**
- `TakeExam.razor:19` và `AiReview.razor:12` render `Explanation` bằng text thường thay vì `<MathText>`.

**C4. `MathText.razor` không xử lý lồng braces.**
- `MathText.razor:9-10` dùng regex `\\frac\{([^{}]*)\}\{([^{}]*)\}` và `\\sqrt\{([^{}]*)\}` → không render được `\frac{\sqrt{x}}{2}` (nested braces). Cần parser đệ quy hoặc regex cân bằng dấu ngoặc.

**C5. Code lặp (DRY).**
- Công thức tính điểm lặp 3 lần: `ExamService.cs:218`, `:261`, `:291` → tách `private static decimal CalculateScore(ExamPaper paper, ExamAttempt attempt)`.
- `Initials(string name)` lặp ở `MainLayout.razor:114` và `History.razor:20` → đưa vào shared helper.
- `Home.razor:6` hardcode `"THỨ HAI, BẮT ĐẦU NHẸ NHÀNG"` → tính thứ tiếng Việt từ `DateTime.Now.DayOfWeek`.
- `QuestionBanks.razor:124-127, 309` có `AddOption` nhưng **không có nút xóa phương án**; các nút chèn ký hiệu toán (`InsertFraction`… `QuestionBanks.razor:217-221`) chỉ `draftPrompt +=` vào cuối chuỗi (không chèn tại vị trí con trỏ).

**C6. Thiếu Automated Tests.**
- Chưa có project test nào trong `.sln`. Cần `tests/LuyenThi.Tests` (xUnit) phủ: `ExamService` (điểm, trộn đề, hết giờ, quyền), `CsvQuestions` (quote, `\r\n`, cột thiếu), `PasswordHashing` (round-trip, verify hash cũ), `AuthService`, `SqliteExamRepository` (load/save round-trip, cascade).

**C7. AI generator vẫn là mock.**
- `DemoQuestionGenerator` (`DemoQuestionGenerator.cs:6-45`) chỉ sinh câu minh họa; nhánh toán (`:11-29`) có thể sinh phân số không tối giản/improper và các option có thể trùng khi `correct±k` vượt quá `denominator`. Cần adapter gọi LLM thật qua `HttpClient` + key từ config nếu dùng thực tế.

**C8. Không có `appsettings.json` cho Web.**
- `LuyenThi.Web` không có file cấu hình; mọi cấu hình qua biến môi trường (`Program.cs:6-10`). Khi tích hợp AI, cần thêm `appsettings.json` + `builder.Configuration` hoặc giữ env var; cần chốt ở Confirmation Gate Q4.

---

## 5. Confirmation Gate — Hỏi User 1 lần trước khi code

1. **Cơ chế phiên đăng nhập trên `LuyenThi.Web`:** dùng **Cookie Authentication chuẩn ASP.NET Core** (giữ phiên qua reload/tắt tab, tận dụng `DataProtection` đã có ở `Program.cs:7-10`) hay giữ phiên ngắn hạn bằng `ProtectedSessionStorage` + `AuthenticationStateProvider`?
2. **Quyền xem ngân hàng mẫu (`OwnerId == null`):** Giáo viên (`Teacher`) được **xem ngân hàng chung/mẫu ở chế độ chỉ đọc** (đúng badge `"Chỉ xem"` ở `QuestionBanks.razor:65,160`) để tạo đề, hay vẫn ẩn hoàn toàn và chỉ Admin thấy?
3. **Bảo vệ kết quả & thao tác bài thi:** hiện `attemptId` trong URL đủ để xem/sửa/nộp bài người khác (`ExamService.cs:251-293`). Bạn muốn **giữ link công khai** để học sinh xem lại ngay sau khi nộp, hay **yêu cầu token bí mật phát khi bắt đầu thi** + chỉ Giáo viên sở hữu đề + Admin xem lại từ Lịch sử?
4. **Tích hợp AI thật:** trong đợt này có thay `DemoQuestionGenerator` bằng **nhà cung cấp thật** (Gemini/OpenAI-compatible, key từ env/`appsettings`) không, hay giữ mock và chỉ tối ưu lõi + SQLite + bảo mật?
5. **Phạm vi nâng cấp tính năng phụ:** có cần ngay **Khóa/Mở khóa tài khoản** (`IsActive`), **xóa phương án trả lời** trong soạn câu hỏi, và **bổ sung bộ test xUnit** hay không?
