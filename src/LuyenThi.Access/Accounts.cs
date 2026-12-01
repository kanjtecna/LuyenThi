using LuyenThi.Application;

namespace LuyenThi.Access;

public enum AccountRole
{
    Admin,
    Teacher
}

public sealed record SignedInUser(Guid Id, string Username, string DisplayName, AccountRole Role, bool MustChangePassword);
public sealed record AccountSummary(Guid Id, string Username, string DisplayName, AccountRole Role, bool IsActive, bool MustChangePassword);

public interface IUserSession
{
    SignedInUser? CurrentUser { get; }
    bool IsAdministrator { get; }
    bool CanManage(Guid? ownerId);
    void SignIn(SignedInUser user);
    void SignOut();
}

public interface IAuthService
{
    Task<SignedInUser?> AuthenticateAsync(string username, string password);
    Task<IReadOnlyList<AccountSummary>> GetAccountsAsync(Guid actorId);
    Task<Guid> CreateTeacherAsync(Guid actorId, string username, string displayName, string initialPassword);
    Task ChangePasswordAsync(Guid actorId, string currentPassword, string newPassword);
    Task ResetTeacherPasswordAsync(Guid actorId, Guid targetId, string newPassword);
}

internal interface IAccountRepository
{
    Task<StoredAccount?> FindByUsernameAsync(string username, CancellationToken cancellationToken = default);
    Task<StoredAccount?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<StoredAccount>> GetAllAsync(CancellationToken cancellationToken = default);
    Task InsertAsync(StoredAccount account, CancellationToken cancellationToken = default);
    Task UpdatePasswordAsync(Guid id, string passwordHash, bool mustChangePassword, CancellationToken cancellationToken = default);
}

internal sealed class StoredAccount
{
    public Guid Id { get; set; }
    public string Username { get; set; } = "";
    public string NormalizedUsername { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public AccountRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

internal sealed class UserSession : IUserSession
{
    public SignedInUser? CurrentUser { get; private set; }
    public bool IsAdministrator => CurrentUser?.Role == AccountRole.Admin;
    public bool CanManage(Guid? ownerId) => CurrentUser is { } user && (user.Role == AccountRole.Admin || ownerId == user.Id);
    public void SignIn(SignedInUser user) => CurrentUser = user;
    public void SignOut() => CurrentUser = null;
}
