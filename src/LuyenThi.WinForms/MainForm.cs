using LuyenThi.UI.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebView.WindowsForms;

namespace LuyenThi.WinForms;

internal sealed class MainForm : Form
{
    public MainForm(IServiceProvider services)
    {
        Text = "Luyện Thi · Study Space";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1120, 740);
        Size = new Size(1440, 920);

        var userDataFolder = ResolveUserDataFolder();

        var blazor = new BlazorWebView
        {
            Dock = DockStyle.Fill,
            HostPage = Path.Combine("wwwroot", "index.html"),
            Services = services
        };
        blazor.BlazorWebViewInitializing += (_, e) => e.UserDataFolder = userDataFolder;
        blazor.RootComponents.Add<ExamApp>("#app");
        blazor.RootComponents.Add<HeadOutlet>("head::after");
        Controls.Add(blazor);

        FormClosed += (_, _) =>
        {
            try
            {
                if (Directory.Exists(userDataFolder)) Directory.Delete(userDataFolder, recursive: true);
            }
            catch
            {
                // Best-effort cleanup; WebView2 child processes may still be exiting.
            }
        };
    }

    private static string ResolveUserDataFolder()
    {
        var pid = Environment.ProcessId.ToString();
        string[] candidates =
        [
            Path.Combine(Path.GetTempPath(), "LuyenThi.WebView2", pid),
            Path.Combine(AppContext.BaseDirectory, ".webview2", pid)
        ];
        foreach (var path in candidates)
        {
            try
            {
                Directory.CreateDirectory(path);
                return path;
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
        return candidates[0];
    }
}
