using LuyenThi.Access;
using LuyenThi.Application;
using Microsoft.Data.Sqlite;

namespace LuyenThi.Tests;

public sealed class PasswordHashingAndAuthTests : IDisposable
{
    private readonly string dbPath = Path.Combine(Path.GetTempPath(), $"luyenthi-auth-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(dbPath)) File.Delete(dbPath);
        if (File.Exists(dbPath + "-wal")) File.Delete(dbPath + "-wal");
        if (File.Exists(dbPath + "-shm")) File.Delete(dbPath + "-shm");
    }

    [Fact]
    public void PasswordHashing_RoundTripsAndRejectsWrongPassword()
    {
        var hash = PasswordHashing.Hash("Secret@123");
        Assert.True(PasswordHashing.Verify(hash, "Secret@123", out var needsRehash));
        Assert.False(needsRehash);
        Assert.False(PasswordHashing.Verify(hash, "Wrong@123", out _));
    }

    [Fact]
    public async Task AuthService_LockoutAndTeacherLifecycle_Works()
    {
        var repo = new SqliteAccountRepository(dbPath);
        var auth = new AuthService(repo);

        // Default admin login
        var admin = await auth.AuthenticateAsync("admin", "123456");
        Assert.NotNull(admin);
        Assert.Equal(AccountRole.Admin, admin.Role);
        Assert.True(admin.MustChangePassword);

        // Must change password before creating teacher
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => auth.CreateTeacherAsync(admin.Id, "gv1", "Giáo viên 1", "123456"));
        await auth.ChangePasswordAsync(admin.Id, "123456", "AdminNew@123");

        var teacherId = await auth.CreateTeacherAsync(admin.Id, "gv1", "Giáo viên 1", "Teacher@123");
        var teacher = await auth.AuthenticateAsync("gv1", "Teacher@123");
        Assert.NotNull(teacher);
        Assert.Equal(AccountRole.Teacher, teacher.Role);
        Assert.True(teacher.MustChangePassword);

        // Lockout after 5 failed attempts
        for (var i = 0; i < 5; i++)
            Assert.Null(await auth.AuthenticateAsync("gv1", "wrong-pass"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => auth.AuthenticateAsync("gv1", "Teacher@123"));

        // Deactivate teacher
        await auth.SetActiveAsync(admin.Id, teacherId, false);
        var accounts = await auth.GetAccountsAsync(admin.Id);
        Assert.Contains(accounts, a => a.Id == teacherId && !a.IsActive);
    }
}
