using LuyenThi.Application;
using Microsoft.Extensions.DependencyInjection;

namespace LuyenThi.Access;

public static class DependencyInjection
{
    public static IServiceCollection AddAccessServices(this IServiceCollection services, string databasePath)
    {
        services.AddSingleton<IAccountRepository>(_ => new SqliteAccountRepository(databasePath));
        services.AddSingleton<AuthService>();
        services.AddSingleton<IAuthService>(provider => provider.GetRequiredService<AuthService>());
        services.AddSingleton<IExamAccessPolicy>(provider => provider.GetRequiredService<AuthService>());
        services.AddScoped<IUserSession, UserSession>();
        return services;
    }
}
