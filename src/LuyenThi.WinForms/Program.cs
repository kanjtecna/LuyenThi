using LuyenThi.Application;
using LuyenThi.Infrastructure;
using Microsoft.AspNetCore.Components.WebView.WindowsForms;
using Microsoft.Extensions.DependencyInjection;

namespace LuyenThi.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        var initializeDatabaseOnly = Environment.GetCommandLineArgs().Skip(1).Contains("--initialize-database", StringComparer.OrdinalIgnoreCase);
        var hostPagePath = Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html");
        if (!initializeDatabaseOnly && !File.Exists(hostPagePath))
        {
            MessageBox.Show($"Không tìm thấy trang host Blazor: {hostPagePath}", "Không thể khởi động Luyện Thi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        var services = new ServiceCollection();
        services.AddWindowsFormsBlazorWebView();
#if DEBUG
        services.AddBlazorWebViewDeveloperTools();
#endif
        var databasePath = Environment.GetEnvironmentVariable("LUYENTHI_DATABASE_PATH")
            ?? Path.Combine(AppContext.BaseDirectory, "LuyenThi.db");
        services.AddExamServices(databasePath);
        using var serviceProvider = services.BuildServiceProvider();
        if (initializeDatabaseOnly)
        {
            serviceProvider.GetRequiredService<IExamService>().GetPublicCatalogAsync().GetAwaiter().GetResult();
            return;
        }
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
        {
            MessageBox.Show("WinForms phải chạy trên thread STA để khởi tạo WebView2.", "Không thể khởi động Luyện Thi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        System.Windows.Forms.Application.Run(new MainForm(serviceProvider));
    }
}
