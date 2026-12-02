using System.Net;
using System.Security.Claims;
using System.Text.Json;
using LuyenThi.Access;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace LuyenThi.Web;

internal static class WebAuth
{
    private const string DisplayNameClaim = "display_name";
    private const string MustChangePasswordClaim = "must_change_password";

    public static ClaimsPrincipal BuildPrincipal(SignedInUser user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString("D")),
            new(ClaimTypes.Name, user.Username),
            new(DisplayNameClaim, user.DisplayName),
            new(ClaimTypes.Role, user.Role.ToString()),
            new(MustChangePasswordClaim, user.MustChangePassword ? "true" : "false")
        };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public static SignedInUser? ReadUser(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true) return null;
        var idText = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var username = principal.FindFirstValue(ClaimTypes.Name);
        var roleText = principal.FindFirstValue(ClaimTypes.Role);
        if (!Guid.TryParse(idText, out var id) || string.IsNullOrWhiteSpace(username) || !Enum.TryParse<AccountRole>(roleText, ignoreCase: true, out var role))
            return null;
        var displayName = principal.FindFirstValue(DisplayNameClaim) ?? username;
        var mustChange = string.Equals(principal.FindFirstValue(MustChangePasswordClaim), "true", StringComparison.OrdinalIgnoreCase);
        return new SignedInUser(id, username, displayName, role, mustChange);
    }
}

internal sealed class WebUserSession(IHttpContextAccessor httpContextAccessor, AuthenticationStateProvider authStateProvider) : IUserSession
{
    private SignedInUser? currentUser;
    private bool initialized;

    public SignedInUser? CurrentUser
    {
        get
        {
            if (!initialized)
            {
                initialized = true;
                currentUser = WebAuth.ReadUser(httpContextAccessor.HttpContext?.User);
                if (currentUser is null && authStateProvider.GetAuthenticationStateAsync() is { IsCompletedSuccessfully: true } task)
                    currentUser = WebAuth.ReadUser(task.Result.User);
            }
            return currentUser;
        }
    }

    public bool IsAdministrator => CurrentUser?.Role == AccountRole.Admin;
    public bool CanManage(Guid? ownerId) => CurrentUser is { } user && (user.Role == AccountRole.Admin || ownerId == user.Id);

    public void SignIn(SignedInUser user)
    {
        currentUser = user;
        initialized = true;
    }

    public void SignOut()
    {
        currentUser = null;
        initialized = true;
    }
}

internal sealed class WebAuthSessionClient(IJSRuntime js, IUserSession userSession, NavigationManager navigation) : IAuthSessionClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<SignedInUser?> SignInAsync(string username, string password)
    {
        var result = await js.InvokeAsync<AuthFetchResult>("eval", $$"""
            (async () => {
                const res = await fetch('/auth/login', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    credentials: 'same-origin',
                    body: JSON.stringify({ username: {{JsonSerializer.Serialize(username)}}, password: {{JsonSerializer.Serialize(password)}} })
                });
                const text = await res.text();
                return { status: res.status, body: text };
            })()
            """);

        if (result.Status == (int)HttpStatusCode.Unauthorized) return null;
        if (result.Status >= 400)
        {
            var err = string.IsNullOrWhiteSpace(result.Body) ? null : JsonSerializer.Deserialize<AuthErrorPayload>(result.Body, JsonOptions);
            throw new InvalidOperationException(err?.Error ?? "Không thể đăng nhập.");
        }

        var user = JsonSerializer.Deserialize<SignedInUser>(result.Body, JsonOptions);
        if (user is not null) userSession.SignIn(user);
        return user;
    }

    public async Task RefreshAsync(SignedInUser user)
    {
        userSession.SignIn(user);
        await js.InvokeVoidAsync("eval", "fetch('/auth/refresh', { method: 'POST', credentials: 'same-origin' })");
    }

    public Task SignOutAsync()
    {
        userSession.SignOut();
        navigation.NavigateTo("/auth/logout", forceLoad: true);
        return Task.CompletedTask;
    }

    private sealed record AuthFetchResult(int Status, string Body);
    private sealed record AuthErrorPayload(string? Error);
}
