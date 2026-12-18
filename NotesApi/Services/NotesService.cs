using Dapper;
using Microsoft.Data.SqlClient;
using NotesApi.Models;

namespace NotesApi.Services;

public interface INotesService
{
    Task<IEnumerable<Note>> GetVisibleNotesAsync(string user);
    Task<Note?> GetNoteAsync(int id, string user);
    Task<int> CreateNoteAsync(string owner, NewNote input);
    Task<bool> UpdateNoteAsync(int id, string owner, UpdateNote input);
    Task<bool> DeleteNoteAsync(int id, string owner);
    Task<bool> ShareNoteAsync(int id, string owner, string shareWith);
    Task<bool> ShareNoteWithTeamAsync(int id, string owner, int teamId);
    Task<bool> UnshareNoteFromTeamAsync(int id, string owner, int teamId);
    Task<IEnumerable<Note>?> GetTeamNotesAsync(int teamId, string user);
}

public class NotesService(IConfiguration config) : INotesService
{
    private readonly string _connStr = config.GetConnectionString("Notes")
        ?? throw new InvalidOperationException("Missing connection string 'Notes'.");

    // Visibility check for ONE note that is already being looked up by primary key (see GetNoteAsync).
    // The list query in GetVisibleNotesAsync is written differently on purpose so it can seek by user.
    private const string CanRead = @"(n.Owner = @User
        OR EXISTS (SELECT 1 FROM NoteShares s WHERE s.NoteId = n.Id AND s.SharedWith = @User)
        OR EXISTS (SELECT 1 FROM NoteTeamShares nts
                   JOIN TeamMembers tm ON tm.TeamId = nts.TeamId
                   WHERE nts.NoteId = n.Id AND tm.Username = @User))";

    private SqlConnection Db() => new(_connStr);

    public async Task<IEnumerable<Note>> GetVisibleNotesAsync(string user)
    {
        await using var db = Db();
        return await db.QueryAsync<Note>(
            // Collect the visible note ids first, one index seek per source, then fetch the notes by primary key.
            // (A single "owner OR shared OR team" predicate would force a scan of every note.)
            @"SELECT n.* FROM Notes n
              WHERE n.Id IN (
                  SELECT Id FROM Notes WHERE Owner = @User
                  UNION
                  SELECT NoteId FROM NoteShares WHERE SharedWith = @User
                  UNION
                  SELECT nts.NoteId FROM NoteTeamShares nts
                  JOIN TeamMembers tm ON tm.TeamId = nts.TeamId
                  WHERE tm.Username = @User)
              ORDER BY n.CreatedAt DESC",
            new { User = user });
    }

    public async Task<Note?> GetNoteAsync(int id, string user)
    {
        await using var db = Db();
        return await db.QuerySingleOrDefaultAsync<Note>(
            $"SELECT n.* FROM Notes n WHERE n.Id = @Id AND {CanRead}",
            new { Id = id, User = user });
    }

    public async Task<int> CreateNoteAsync(string owner, NewNote input)
    {
        await using var db = Db();
        return await db.ExecuteScalarAsync<int>(
            @"INSERT INTO Notes (Owner, Title, Body) OUTPUT INSERTED.Id
              VALUES (@Owner, @Title, @Body)",
            new { Owner = owner, input.Title, input.Body });
    }

    /// <returns>false if the note doesn't exist or the caller isn't its owner.</returns>
    public async Task<bool> UpdateNoteAsync(int id, string owner, UpdateNote input)
    {
        await using var db = Db();
        var rows = await db.ExecuteAsync(
            "UPDATE Notes SET Title = @Title, Body = @Body WHERE Id = @Id AND Owner = @Owner",
            new { Id = id, Owner = owner, input.Title, input.Body });
        return rows > 0;
    }

    /// <returns>false if the note doesn't exist or the caller isn't its owner. Shares are removed by cascade.</returns>
    public async Task<bool> DeleteNoteAsync(int id, string owner)
    {
        await using var db = Db();
        var rows = await db.ExecuteAsync(
            "DELETE FROM Notes WHERE Id = @Id AND Owner = @Owner",
            new { Id = id, Owner = owner });
        return rows > 0;
    }

    /// <returns>false if the note doesn't exist or the caller isn't its owner.</returns>
    public async Task<bool> ShareNoteAsync(int id, string owner, string shareWith)
    {
        await using var db = Db();
        var isOwner = await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM Notes WHERE Id = @Id AND Owner = @Owner",
            new { Id = id, Owner = owner });
        if (isOwner == 0) return false;

        await db.ExecuteAsync(
            @"IF NOT EXISTS (SELECT 1 FROM NoteShares WHERE NoteId = @Id AND SharedWith = @With)
                INSERT INTO NoteShares (NoteId, SharedWith) VALUES (@Id, @With)",
            new { Id = id, With = shareWith });
        return true;
    }

    /// <returns>false unless the caller owns the note AND belongs to the team.</returns>
    public async Task<bool> ShareNoteWithTeamAsync(int id, string owner, int teamId)
    {
        await using var db = Db();
        var allowed = await db.ExecuteScalarAsync<int>(
            @"SELECT COUNT(1) FROM Notes n
              WHERE n.Id = @Id AND n.Owner = @Owner
                AND EXISTS (SELECT 1 FROM TeamMembers m WHERE m.TeamId = @TeamId AND m.Username = @Owner)",
            new { Id = id, Owner = owner, TeamId = teamId });
        if (allowed == 0) return false;

        await db.ExecuteAsync(
            @"IF NOT EXISTS (SELECT 1 FROM NoteTeamShares WHERE NoteId = @Id AND TeamId = @TeamId)
                INSERT INTO NoteTeamShares (NoteId, TeamId) VALUES (@Id, @TeamId)",
            new { Id = id, TeamId = teamId });
        return true;
    }

    /// <returns>false if the note isn't shared with that team or the caller isn't the note's owner.</returns>
    public async Task<bool> UnshareNoteFromTeamAsync(int id, string owner, int teamId)
    {
        await using var db = Db();
        var rows = await db.ExecuteAsync(
            @"DELETE nts FROM NoteTeamShares nts
              JOIN Notes n ON n.Id = nts.NoteId
              WHERE nts.NoteId = @Id AND nts.TeamId = @TeamId AND n.Owner = @Owner",
            new { Id = id, TeamId = teamId, Owner = owner });
        return rows > 0;
    }

    /// <returns>null if the caller isn't a member of the team (so the team stays hidden).</returns>
    public async Task<IEnumerable<Note>?> GetTeamNotesAsync(int teamId, string user)
    {
        await using var db = Db();
        var isMember = await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM TeamMembers WHERE TeamId = @TeamId AND Username = @User",
            new { TeamId = teamId, User = user });
        if (isMember == 0) return null;

        return await db.QueryAsync<Note>(
            @"SELECT n.* FROM Notes n
              JOIN NoteTeamShares nts ON nts.NoteId = n.Id
              WHERE nts.TeamId = @TeamId ORDER BY n.CreatedAt DESC",
            new { TeamId = teamId });
    }
}
