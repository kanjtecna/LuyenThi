using LuyenThi.Infrastructure;
using LuyenThi.UI.Components;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddExamServices(Environment.GetEnvironmentVariable("LUYENTHI_DATABASE_PATH"));
if (Environment.GetEnvironmentVariable("LUYENTHI_KEYRING_PATH") is { Length: > 0 } keyRingPath)
{
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keyRingPath)).SetApplicationName("LuyenThi");
}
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
app.UseAntiforgery();
app.MapRazorComponents<LuyenThi.Web.Components.App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(ExamApp).Assembly);
app.Run();
