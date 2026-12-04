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
    Task<SignedInUser?> GetUserAsync(Guid actorId);
    Task<IReadOnlyList<AccountSummary>> GetAccountsAsync(Guid actorId);
    Task<Guid> CreateTeacherAsync(Guid actorId, string username, string displayName, string initialPassword);
    Task ChangePasswordAsync(Guid actorId, string currentPassword, string newPassword);
    Task ResetTeacherPasswordAsync(Guid actorId, Guid targetId, string newPassword);
    Task SetActiveAsync(Guid actorId, Guid targetId, bool isActive);
}

public interface IAuthSessionClient
{
    Task<SignedInUser?> SignInAsync(string username, string password);
    Task RefreshAsync(SignedInUser user);
    Task SignOutAsync();
}

internal interface IAccountRepository
{
    Task<StoredAccount?> FindByUsernameAsync(string username, CancellationToken cancellationToken = default);
    Task<StoredAccount?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<StoredAccount>> GetAllAsync(CancellationToken cancellationToken = default);
    Task InsertAsync(StoredAccount account, CancellationToken cancellationToken = default);
    Task UpdatePasswordAsync(Guid id, string passwordHash, bool mustChangePassword, CancellationToken cancellationToken = default);
    Task SetActiveAsync(Guid id, bool isActive, CancellationToken cancellationToken = default);
    Task<FailedLoginState> GetFailedLoginAsync(string normalizedUsername, CancellationToken cancellationToken = default);
    Task RecordFailedLoginAsync(string normalizedUsername, DateTimeOffset at, CancellationToken cancellationToken = default);
    Task ResetFailedLoginAsync(string normalizedUsername, CancellationToken cancellationToken = default);
}

internal sealed record FailedLoginState(int Failures, DateTimeOffset LastFailure);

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

internal sealed class InMemoryAuthSessionClient(IAuthService authService, IUserSession userSession) : IAuthSessionClient
{
    public async Task<SignedInUser?> SignInAsync(string username, string password)
    {
        var user = await authService.AuthenticateAsync(username, password);
        if (user is not null) userSession.SignIn(user);
        return user;
    }

    public Task RefreshAsync(SignedInUser user)
    {
        userSession.SignIn(user);
        return Task.CompletedTask;
    }

    public Task SignOutAsync()
    {
        userSession.SignOut();
        return Task.CompletedTask;
    }
}
