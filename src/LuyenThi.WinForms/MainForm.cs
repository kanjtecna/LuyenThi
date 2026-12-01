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
        var blazor = new BlazorWebView
        {
            Dock = DockStyle.Fill,
            HostPage = Path.Combine("wwwroot", "index.html"),
            Services = services
        };
        blazor.RootComponents.Add<ExamApp>("#app");
        blazor.RootComponents.Add<HeadOutlet>("head::after");
        Controls.Add(blazor);
    }
}
