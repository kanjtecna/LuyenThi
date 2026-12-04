using LuyenThi.Application;

namespace LuyenThi.Access;

internal sealed class AuthService(IAccountRepository repository) : IAuthService, IExamAccessPolicy
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutWindow = TimeSpan.FromMinutes(5);

    // Hash "giả" dùng để đốt cùng một lượng thời gian PBKDF2 khi tài khoản không tồn tại
    // hoặc đã bị khóa, nhằm tránh lộ username qua thời gian phản hồi (timing side-channel).
    private static readonly string DummyPasswordHash = PasswordHashing.Hash("luyenthi-timing-equalizer-password");

    public async Task<SignedInUser?> AuthenticateAsync(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password)) return null;
        var key = username.Trim().ToUpperInvariant();
        var now = DateTimeOffset.UtcNow;

        var failed = await repository.GetFailedLoginAsync(key);
        if (failed.Failures >= MaxFailedAttempts && now - failed.LastFailure < LockoutWindow)
            throw new InvalidOperationException("Quá nhiều lần đăng nhập sai. Vui lòng thử lại sau vài phút.");

        var account = await repository.FindByUsernameAsync(key);
        var verified = false;
        var needsRehash = false;
        if (account is null || !account.IsActive)
        {
            PasswordHashing.Verify(DummyPasswordHash, password, out _);
        }
        else
        {
            verified = PasswordHashing.Verify(account.PasswordHash, password, out needsRehash);
        }

        if (!verified || account is null)
        {
            await repository.RecordFailedLoginAsync(key, now);
            return null;
        }

        await repository.ResetFailedLoginAsync(key);
        if (needsRehash)
            await repository.UpdatePasswordAsync(account.Id, PasswordHashing.Hash(password), account.MustChangePassword);
        return ToSignedInUser(account);
    }

    public async Task<SignedInUser?> GetUserAsync(Guid actorId)
    {
        if (actorId == Guid.Empty) return null;
        var account = await repository.FindByIdAsync(actorId);
        return account is { IsActive: true } ? ToSignedInUser(account) : null;
    }

    public async Task<IReadOnlyList<AccountSummary>> GetAccountsAsync(Guid actorId)
    {
        await EnsureAdministratorAsync(actorId);
        return (await repository.GetAllAsync()).Select(ToSummary).ToList();
    }

    public async Task<Guid> CreateTeacherAsync(Guid actorId, string username, string displayName, string initialPassword)
    {
        await EnsureAdministratorAsync(actorId);
        ValidatePassword(initialPassword);
        if (string.IsNullOrWhiteSpace(username)) throw new InvalidOperationException("Vui lòng nhập tên đăng nhập.");
        if (string.IsNullOrWhiteSpace(displayName)) throw new InvalidOperationException("Vui lòng nhập họ tên giáo viên.");
        var account = new StoredAccount
        {
            Id = Guid.NewGuid(),
            Username = username.Trim(),
            NormalizedUsername = username.Trim().ToUpperInvariant(),
            DisplayName = displayName.Trim(),
            Role = AccountRole.Teacher,
            IsActive = true,
            MustChangePassword = true
        };
        account.PasswordHash = PasswordHashing.Hash(initialPassword);
        await repository.InsertAsync(account);
        return account.Id;
    }

    public async Task ChangePasswordAsync(Guid actorId, string currentPassword, string newPassword)
    {
        var account = await GetActiveAccountAsync(actorId);
        ValidatePassword(newPassword);
        if (!PasswordHashing.Verify(account.PasswordHash, currentPassword, out _))
            throw new InvalidOperationException("Mật khẩu hiện tại chưa đúng.");
        account.PasswordHash = PasswordHashing.Hash(newPassword);
        account.MustChangePassword = false;
        await repository.UpdatePasswordAsync(account.Id, account.PasswordHash, mustChangePassword: false);
    }

    public async Task ResetTeacherPasswordAsync(Guid actorId, Guid targetId, string newPassword)
    {
        await EnsureAdministratorAsync(actorId);
        ValidatePassword(newPassword);
        var target = await repository.FindByIdAsync(targetId) ?? throw new InvalidOperationException("Không tìm thấy tài khoản giáo viên.");
        if (target.Role != AccountRole.Teacher) throw new InvalidOperationException("Mật khẩu quản trị viên chỉ được đổi từ trang tài khoản của chính mình.");
        var passwordHash = PasswordHashing.Hash(newPassword);
        await repository.UpdatePasswordAsync(target.Id, passwordHash, mustChangePassword: true);
    }

    public async Task SetActiveAsync(Guid actorId, Guid targetId, bool isActive)
    {
        await EnsureAdministratorAsync(actorId);
        var target = await repository.FindByIdAsync(targetId) ?? throw new InvalidOperationException("Không tìm thấy tài khoản giáo viên.");
        if (target.Role != AccountRole.Teacher) throw new InvalidOperationException("Không thể khóa/mở khóa tài khoản quản trị viên.");
        await repository.SetActiveAsync(targetId, isActive);
    }

    public async Task EnsureAuthenticatedAsync(Guid actorId)
    {
        var account = await GetActiveAccountAsync(actorId);
        if (account.MustChangePassword) throw new UnauthorizedAccessException("Hãy đổi mật khẩu trước khi tiếp tục.");
    }

    public async Task<bool> IsAdministratorAsync(Guid actorId) => (await GetActiveAccountAsync(actorId)).Role == AccountRole.Admin;

    public async Task EnsureCanManageAsync(Guid actorId, Guid? ownerId)
    {
        var actor = await GetActiveAccountAsync(actorId);
        if (actor.Role != AccountRole.Admin && ownerId != actor.Id)
            throw new UnauthorizedAccessException("Bạn chỉ được sửa hoặc xóa dữ liệu do chính mình tạo.");
    }

    private async Task EnsureAdministratorAsync(Guid actorId)
    {
        var actor = await GetActiveAccountAsync(actorId);
        if (actor.Role != AccountRole.Admin) throw new UnauthorizedAccessException("Chỉ quản trị viên mới được quản lý tài khoản.");
        if (actor.MustChangePassword) throw new UnauthorizedAccessException("Hãy đổi mật khẩu trước khi tiếp tục.");
    }

    private async Task<StoredAccount> GetActiveAccountAsync(Guid actorId)
    {
        if (actorId == Guid.Empty) throw new UnauthorizedAccessException("Vui lòng đăng nhập để tiếp tục.");
        var account = await repository.FindByIdAsync(actorId);
        if (account is null || !account.IsActive) throw new UnauthorizedAccessException("Tài khoản không tồn tại hoặc đã bị khóa.");
        return account;
    }

    private static void ValidatePassword(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < 6) throw new InvalidOperationException("Mật khẩu cần có ít nhất 6 ký tự.");
    }

    private static SignedInUser ToSignedInUser(StoredAccount account) => new(account.Id, account.Username, account.DisplayName, account.Role, account.MustChangePassword);
    private static AccountSummary ToSummary(StoredAccount account) => new(account.Id, account.Username, account.DisplayName, account.Role, account.IsActive, account.MustChangePassword);
}
