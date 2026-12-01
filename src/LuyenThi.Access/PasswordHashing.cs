using System.Buffers.Binary;
using System.Security.Cryptography;

namespace LuyenThi.Access;

internal static class PasswordHashing
{
    private const int Iterations = 600_000;
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const string Prefix = "pbkdf2-sha256";

    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashSize);
        return $"{Prefix}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string storedHash, string password, out bool needsRehash)
    {
        needsRehash = false;
        if (string.IsNullOrEmpty(storedHash) || string.IsNullOrEmpty(password)) return false;
        if (storedHash.StartsWith(Prefix + "$", StringComparison.Ordinal))
        {
            var parts = storedHash.Split('$');
            if (parts.Length != 4 || !int.TryParse(parts[1], out var iterations) || iterations is < 100_000 or > 5_000_000) return false;
            try
            {
                var salt = Convert.FromBase64String(parts[2]);
                var expected = Convert.FromBase64String(parts[3]);
                if (salt.Length < SaltSize || expected.Length != HashSize) return false;
                var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
                needsRehash = iterations < Iterations;
                return CryptographicOperations.FixedTimeEquals(actual, expected);
            }
            catch (FormatException) { return false; }
        }

        // Backward compatibility for hashes created by ASP.NET Core Identity v3.
        try
        {
            var payload = Convert.FromBase64String(storedHash);
            if (payload.Length < 13 || payload[0] != 0x01) return false;
            var prf = BinaryPrimitives.ReadUInt32BigEndian(payload.AsSpan(1, 4));
            var iterations = BinaryPrimitives.ReadUInt32BigEndian(payload.AsSpan(5, 4));
            var saltLength = BinaryPrimitives.ReadUInt32BigEndian(payload.AsSpan(9, 4));
            if (iterations is < 1 or > 5_000_000 || saltLength < 16 || saltLength > payload.Length - 13) return false;
            var salt = payload.AsSpan(13, (int)saltLength);
            var expected = payload.AsSpan(13 + (int)saltLength);
            var algorithm = prf switch
            {
                0 => HashAlgorithmName.SHA1,
                1 => HashAlgorithmName.SHA256,
                2 => HashAlgorithmName.SHA512,
                _ => default
            };
            if (algorithm == default || expected.Length == 0) return false;
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, (int)iterations, algorithm, expected.Length);
            needsRehash = true;
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException) { return false; }
    }
}
