using Dapper;
using Microsoft.Data.SqlClient;
using NotesApi.Models;

namespace NotesApi.Services;

public enum AddMemberResult { Added, TeamNotFound, Forbidden, UserNotFound }
public enum RemoveMemberResult { Removed, NotFound, Forbidden, CannotRemoveLead }
public enum AssignLeadResult { Assigned, TeamNotFound, Forbidden, NotAMember }

public interface ITeamService
{
    /// <returns>The new team's id, or null if the requested lead isn't a registered user.</returns>
    Task<int?> CreateTeamAsync(string name, string creator, string lead);
    Task<IEnumerable<Team>> GetMyTeamsAsync(string user);
    Task<TeamDetail?> GetTeamAsync(int teamId, string user);
    Task<bool> DeleteTeamAsync(int teamId, string caller);
    Task<AddMemberResult> AddMemberAsync(int teamId, string caller, string username);
    Task<RemoveMemberResult> RemoveMemberAsync(int teamId, string caller, string username);
    Task<AssignLeadResult> AssignLeadAsync(int teamId, string caller, string newLead);
}

public class TeamService(IConfiguration config) : ITeamService
{
    private readonly string _connStr = config.GetConnectionString("Notes")
        ?? throw new InvalidOperationException("Missing connection string 'Notes'.");

    private SqlConnection Db() => new(_connStr);

    private static bool Same(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <returns>The team's lead, or null if the team doesn't exist or the caller isn't a member.</returns>
    private static Task<string?> GetLeadVisibleToAsync(SqlConnection db, int teamId, string caller) =>
        db.QuerySingleOrDefaultAsync<string?>(
            @"SELECT t.LeadUsername FROM Teams t
              JOIN TeamMembers m ON m.TeamId = t.Id
              WHERE t.Id = @TeamId AND m.Username = @Caller",
            new { TeamId = teamId, Caller = caller });

    /// <summary>
    /// Creates a team led by <paramref name="lead"/> (normally the creator). The lead is the first member.
    /// When someone creates a team for another person, the creator is NOT added as a member
    /// (they're only recorded in CreatedBy) and has no access to the team afterwards.
    /// </summary>
    /// <returns>The new team's id, or null if the lead isn't a registered user.</returns>
    public async Task<int?> CreateTeamAsync(string name, string creator, string lead)
    {
        await using var db = Db();

        if (!Same(lead, creator))
        {
            // Use the stored spelling so the lead lines up with a real account.
            var canonical = await db.QuerySingleOrDefaultAsync<string>(
                "SELECT Username FROM Users WHERE Username = @Username", new { Username = lead });
            if (canonical is null) return null;
            lead = canonical;
        }

        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();

        var id = await db.ExecuteScalarAsync<int>(
            @"INSERT INTO Teams (Name, CreatedBy, LeadUsername) OUTPUT INSERTED.Id
              VALUES (@Name, @Creator, @Lead)",
            new { Name = name, Creator = creator, Lead = lead }, tx);
        await db.ExecuteAsync(
            "INSERT INTO TeamMembers (TeamId, Username) VALUES (@Id, @Lead)",
            new { Id = id, Lead = lead }, tx);

        await tx.CommitAsync();
        return id;
    }

    public async Task<IEnumerable<Team>> GetMyTeamsAsync(string user)
    {
        await using var db = Db();
        return await db.QueryAsync<Team>(
            @"SELECT t.* FROM Teams t
              JOIN TeamMembers m ON m.TeamId = t.Id
              WHERE m.Username = @User ORDER BY t.Name",
            new { User = user });
    }

    /// <returns>null if the team doesn't exist or the caller isn't a member.</returns>
    public async Task<TeamDetail?> GetTeamAsync(int teamId, string user)
    {
        await using var db = Db();
        var team = await db.QuerySingleOrDefaultAsync<Team>(
            @"SELECT t.* FROM Teams t
              JOIN TeamMembers m ON m.TeamId = t.Id
              WHERE t.Id = @TeamId AND m.Username = @User",
            new { TeamId = teamId, User = user });
        if (team is null) return null;

        var members = await db.QueryAsync<TeamMember>(
            "SELECT Username, JoinedAt FROM TeamMembers WHERE TeamId = @TeamId ORDER BY JoinedAt",
            new { TeamId = teamId });
        return new TeamDetail(team.Id, team.Name, team.CreatedBy, team.LeadUsername, team.CreatedAt, members);
    }

    /// <returns>false if the team doesn't exist or the caller isn't its lead. Members and note shares cascade.</returns>
    public async Task<bool> DeleteTeamAsync(int teamId, string caller)
    {
        await using var db = Db();
        var rows = await db.ExecuteAsync(
            "DELETE FROM Teams WHERE Id = @TeamId AND LeadUsername = @Caller",
            new { TeamId = teamId, Caller = caller });
        return rows > 0;
    }

    public async Task<AddMemberResult> AddMemberAsync(int teamId, string caller, string username)
    {
        await using var db = Db();

        var lead = await GetLeadVisibleToAsync(db, teamId, caller);
        if (lead is null) return AddMemberResult.TeamNotFound;       // not a member: team stays hidden
        if (!Same(lead, caller)) return AddMemberResult.Forbidden;   // a member, but not the lead

        // Use the stored spelling of the username so memberships always line up with real accounts.
        var canonical = await db.QuerySingleOrDefaultAsync<string>(
            "SELECT Username FROM Users WHERE Username = @Username", new { Username = username });
        if (canonical is null) return AddMemberResult.UserNotFound;

        await db.ExecuteAsync(
            @"IF NOT EXISTS (SELECT 1 FROM TeamMembers WHERE TeamId = @TeamId AND Username = @Username)
                INSERT INTO TeamMembers (TeamId, Username) VALUES (@TeamId, @Username)",
            new { TeamId = teamId, Username = canonical });
        return AddMemberResult.Added;
    }

    public async Task<RemoveMemberResult> RemoveMemberAsync(int teamId, string caller, string username)
    {
        await using var db = Db();

        var lead = await GetLeadVisibleToAsync(db, teamId, caller);
        if (lead is null) return RemoveMemberResult.NotFound;        // not a member: team stays hidden
        if (!Same(lead, caller)) return RemoveMemberResult.Forbidden;

        if (Same(lead, username)) return RemoveMemberResult.CannotRemoveLead;

        var rows = await db.ExecuteAsync(
            "DELETE FROM TeamMembers WHERE TeamId = @TeamId AND Username = @Username",
            new { TeamId = teamId, Username = username });
        return rows > 0 ? RemoveMemberResult.Removed : RemoveMemberResult.NotFound;
    }

    public async Task<AssignLeadResult> AssignLeadAsync(int teamId, string caller, string newLead)
    {
        await using var db = Db();

        var lead = await GetLeadVisibleToAsync(db, teamId, caller);
        if (lead is null) return AssignLeadResult.TeamNotFound;
        if (!Same(lead, caller)) return AssignLeadResult.Forbidden;

        // The new lead must already be a member of this team.
        var canonical = await db.QuerySingleOrDefaultAsync<string>(
            "SELECT Username FROM TeamMembers WHERE TeamId = @TeamId AND Username = @Username",
            new { TeamId = teamId, Username = newLead });
        if (canonical is null) return AssignLeadResult.NotAMember;

        await db.ExecuteAsync(
            "UPDATE Teams SET LeadUsername = @NewLead WHERE Id = @TeamId",
            new { TeamId = teamId, NewLead = canonical });
        return AssignLeadResult.Assigned;
    }
}
