using Dapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;

namespace NotesApi.Services;

public interface IUserService
{
    /// <returns>false if the username is already taken.</returns>
    Task<bool> RegisterAsync(string username, string password);

    /// <returns>The stored username if the credentials are valid; otherwise null.</returns>
    Task<string?> ValidateAsync(string username, string password);
}

public class UserService(IConfiguration config) : IUserService
{
    private readonly string _connStr = config.GetConnectionString("Notes")
        ?? throw new InvalidOperationException("Missing connection string 'Notes'.");

    // PBKDF2 with a per-user salt and a work factor that ASP.NET Core keeps up to date.
    private readonly PasswordHasher<string> _hasher = new();

    private record UserRow(string Username, string PasswordHash);

    public async Task<bool> RegisterAsync(string username, string password)
    {
        await using var db = new SqlConnection(_connStr);
        try
        {
            await db.ExecuteAsync(
                "INSERT INTO Users (Username, PasswordHash) VALUES (@Username, @Hash)",
                new { Username = username, Hash = _hasher.HashPassword(username, password) });
            return true;
        }
        catch (SqlException ex) when (ex.Number is 2627 or 2601) // unique constraint violation
        {
            return false;
        }
    }

    public async Task<string?> ValidateAsync(string username, string password)
    {
        await using var db = new SqlConnection(_connStr);
        var row = await db.QuerySingleOrDefaultAsync<UserRow>(
            "SELECT Username, PasswordHash FROM Users WHERE Username = @Username",
            new { Username = username });
        if (row is null) return null;

        var result = _hasher.VerifyHashedPassword(row.Username, row.PasswordHash, password);
        return result == PasswordVerificationResult.Failed ? null : row.Username;
    }
}
