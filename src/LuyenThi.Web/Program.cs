using System.Security.Claims;
using LuyenThi.Access;
using LuyenThi.Infrastructure;
using LuyenThi.UI.Components;
using LuyenThi.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddExamServices(Environment.GetEnvironmentVariable("LUYENTHI_DATABASE_PATH"));
if (Environment.GetEnvironmentVariable("LUYENTHI_KEYRING_PATH") is { Length: > 0 } keyRingPath)
{
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keyRingPath)).SetApplicationName("LuyenThi");
}
builder.Services.AddHttpContextAccessor();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "LuyenThi.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.LoginPath = "/login";
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<IUserSession, WebUserSession>();
builder.Services.AddScoped<IAuthSessionClient, WebAuthSessionClient>();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapPost("/auth/login", async (LoginRequest request, IAuthService authService, HttpContext httpContext) =>
{
    try
    {
        var user = await authService.AuthenticateAsync(request.Username, request.Password);
        if (user is null) return Results.Unauthorized();
        await httpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            WebAuth.BuildPrincipal(user),
            new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.AddDays(7) });
        return Results.Ok(user);
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

app.MapPost("/auth/refresh", async (IAuthService authService, HttpContext httpContext) =>
{
    if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        return Results.Unauthorized();
    var user = await authService.GetUserAsync(userId);
    if (user is null)
    {
        await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Results.Unauthorized();
    }
    await httpContext.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        WebAuth.BuildPrincipal(user),
        new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.AddDays(7) });
    return Results.Ok(user);
});

app.MapGet("/auth/logout", async (HttpContext httpContext) =>
{
    await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
});

app.MapRazorComponents<LuyenThi.Web.Components.App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(ExamApp).Assembly);
app.Run();

internal sealed record LoginRequest(string Username, string Password);
