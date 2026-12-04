using LuyenThi.Application;
using LuyenThi.Access;
using Microsoft.Extensions.DependencyInjection;

namespace LuyenThi.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddExamServices(this IServiceCollection services, string? databasePath = null)
    {
        var resolvedDatabasePath = databasePath
            ?? Environment.GetEnvironmentVariable("LUYENTHI_DATABASE_PATH")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LuyenThi", "LuyenThi.db");
        services.AddSingleton<IExamRepository>(_ => new SqliteExamRepository(resolvedDatabasePath));
        services.AddSingleton<IQuestionGenerator, DemoQuestionGenerator>();
        services.AddSingleton<IDataChangeNotifier, DataChangeNotifier>();
        services.AddSingleton<IExamService, ExamService>();
        services.AddAccessServices(resolvedDatabasePath);
        return services;
    }
}
