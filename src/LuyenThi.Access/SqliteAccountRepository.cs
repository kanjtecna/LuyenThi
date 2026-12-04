using System.Globalization;
using Microsoft.Data.Sqlite;

namespace LuyenThi.Access;

internal sealed class SqliteAccountRepository : IAccountRepository
{
    private static readonly Guid DefaultAdminId = Guid.Parse("a1d74558-b78d-4e1d-b527-8b626af5dd88");
    private readonly string databasePath;
    private readonly SemaphoreSlim initializationGate = new(1, 1);
    private bool initialized;

    public SqliteAccountRepository(string databasePath) => this.databasePath = Path.GetFullPath(databasePath);

    public async Task<StoredAccount?> FindByUsernameAsync(string username, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Username, NormalizedUsername, DisplayName, PasswordHash, Role, IsActive, MustChangePassword, CreatedAt FROM Accounts WHERE NormalizedUsername = $username LIMIT 1;";
        command.Parameters.AddWithValue("$username", Normalize(username));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadAccount(reader) : null;
    }

    public async Task<StoredAccount?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Username, NormalizedUsername, DisplayName, PasswordHash, Role, IsActive, MustChangePassword, CreatedAt FROM Accounts WHERE Id = $id LIMIT 1;";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadAccount(reader) : null;
    }

    public async Task<IReadOnlyList<StoredAccount>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Username, NormalizedUsername, DisplayName, PasswordHash, Role, IsActive, MustChangePassword, CreatedAt FROM Accounts ORDER BY CASE Role WHEN 'Admin' THEN 0 ELSE 1 END, NormalizedUsername;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var accounts = new List<StoredAccount>();
        while (await reader.ReadAsync(cancellationToken)) accounts.Add(ReadAccount(reader));
        return accounts;
    }

    public async Task InsertAsync(StoredAccount account, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Accounts(Id, Username, NormalizedUsername, DisplayName, PasswordHash, Role, IsActive, MustChangePassword, CreatedAt) VALUES ($id, $username, $normalized, $display, $hash, $role, $active, $mustChange, $created);";
        AddAccountParameters(command, account);
        try { await command.ExecuteNonQueryAsync(cancellationToken); }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            throw new InvalidOperationException("Tên đăng nhập này đã được sử dụng.", ex);
        }
    }

    public async Task UpdatePasswordAsync(Guid id, string passwordHash, bool mustChangePassword, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Accounts SET PasswordHash = $hash, MustChangePassword = $mustChange WHERE Id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.Parameters.AddWithValue("$hash", passwordHash);
        command.Parameters.AddWithValue("$mustChange", mustChangePassword ? 1 : 0);
        if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
            throw new InvalidOperationException("Không tìm thấy tài khoản cần cập nhật.");
    }

    public async Task SetActiveAsync(Guid id, bool isActive, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Accounts SET IsActive = $active WHERE Id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.Parameters.AddWithValue("$active", isActive ? 1 : 0);
        if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
            throw new InvalidOperationException("Không tìm thấy tài khoản cần cập nhật.");
    }

    public async Task<FailedLoginState> GetFailedLoginAsync(string normalizedUsername, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Failures, LastFailure FROM FailedLoginAttempts WHERE Username = $username LIMIT 1;";
        command.Parameters.AddWithValue("$username", normalizedUsername);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return new FailedLoginState(0, DateTimeOffset.MinValue);
        return new FailedLoginState(reader.GetInt32(0), DateTimeOffset.Parse(reader.GetString(1), CultureInfo.InvariantCulture));
    }

    public async Task RecordFailedLoginAsync(string normalizedUsername, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO FailedLoginAttempts(Username, Failures, LastFailure) VALUES ($username, 1, $at)
            ON CONFLICT(Username) DO UPDATE SET Failures = Failures + 1, LastFailure = $at;
            """;
        command.Parameters.AddWithValue("$username", normalizedUsername);
        command.Parameters.AddWithValue("$at", at.ToString("O", CultureInfo.InvariantCulture));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task ResetFailedLoginAsync(string normalizedUsername, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM FailedLoginAttempts WHERE Username = $username;";
        command.Parameters.AddWithValue("$username", normalizedUsername);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (initialized) return;
        await initializationGate.WaitAsync(cancellationToken);
        try
        {
            if (initialized) return;
            var directory = Path.GetDirectoryName(databasePath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            await using var connection = await OpenAsync(cancellationToken);
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = """
                    CREATE TABLE IF NOT EXISTS Accounts (
                        Id TEXT PRIMARY KEY NOT NULL,
                        Username TEXT NOT NULL,
                        NormalizedUsername TEXT NOT NULL UNIQUE,
                        DisplayName TEXT NOT NULL,
                        PasswordHash TEXT NOT NULL,
                        Role TEXT NOT NULL,
                        IsActive INTEGER NOT NULL DEFAULT 1,
                        MustChangePassword INTEGER NOT NULL DEFAULT 0,
                        CreatedAt TEXT NOT NULL
                    );
                    """;
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var failedLogin = connection.CreateCommand())
            {
                failedLogin.CommandText = """
                    CREATE TABLE IF NOT EXISTS FailedLoginAttempts (
                        Username TEXT PRIMARY KEY NOT NULL,
                        Failures INTEGER NOT NULL,
                        LastFailure TEXT NOT NULL
                    );
                    """;
                await failedLogin.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var count = connection.CreateCommand())
            {
                count.CommandText = "SELECT COUNT(*) FROM Accounts;";
                if (Convert.ToInt32(await count.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) == 0)
                {
                    var admin = new StoredAccount
                    {
                        Id = DefaultAdminId,
                        Username = "admin",
                        NormalizedUsername = "ADMIN",
                        DisplayName = "Quản trị viên",
                        PasswordHash = PasswordHashing.Hash("123456"),
                        Role = AccountRole.Admin,
                        MustChangePassword = true
                    };
                    await using var seed = connection.CreateCommand();
                    seed.CommandText = "INSERT INTO Accounts(Id, Username, NormalizedUsername, DisplayName, PasswordHash, Role, IsActive, MustChangePassword, CreatedAt) VALUES ($id, $username, $normalized, $display, $hash, $role, $active, $mustChange, $created);";
                    AddAccountParameters(seed, admin);
                    await seed.ExecuteNonQueryAsync(cancellationToken);
                }
            }
            initialized = true;
        }
        finally { initializationGate.Release(); }
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var builder = new SqliteConnectionStringBuilder { DataSource = databasePath, Mode = SqliteOpenMode.ReadWriteCreate, Cache = SqliteCacheMode.Shared, DefaultTimeout = 30 };
        var connection = new SqliteConnection(builder.ToString());
        await connection.OpenAsync(cancellationToken);
        await using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 30000; PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;";
        await pragma.ExecuteNonQueryAsync(cancellationToken);
        return connection;
    }

    private static void AddAccountParameters(SqliteCommand command, StoredAccount account)
    {
        command.Parameters.AddWithValue("$id", account.Id.ToString("D"));
        command.Parameters.AddWithValue("$username", account.Username);
        command.Parameters.AddWithValue("$normalized", account.NormalizedUsername);
        command.Parameters.AddWithValue("$display", account.DisplayName);
        command.Parameters.AddWithValue("$hash", account.PasswordHash);
        command.Parameters.AddWithValue("$role", account.Role.ToString());
        command.Parameters.AddWithValue("$active", account.IsActive ? 1 : 0);
        command.Parameters.AddWithValue("$mustChange", account.MustChangePassword ? 1 : 0);
        command.Parameters.AddWithValue("$created", account.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
    }

    private static StoredAccount ReadAccount(SqliteDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(0)),
        Username = reader.GetString(1),
        NormalizedUsername = reader.GetString(2),
        DisplayName = reader.GetString(3),
        PasswordHash = reader.GetString(4),
        Role = Enum.Parse<AccountRole>(reader.GetString(5), ignoreCase: true),
        IsActive = reader.GetInt64(6) != 0,
        MustChangePassword = reader.GetInt64(7) != 0,
        CreatedAt = DateTimeOffset.Parse(reader.GetString(8), CultureInfo.InvariantCulture)
    };

    private static string Normalize(string username) => username.Trim().ToUpperInvariant();
}
