namespace NotesApi.Models;

public record Note(int Id, string Owner, string Title, string Body, DateTime CreatedAt);
public record NewNote(string Title, string Body);
public record UpdateNote(string Title, string Body);
public record ShareRequest(string User);

public record Credentials(string Username, string Password);
public record AuthResponse(string Token, DateTime ExpiresAt);

public record NewTeam(string Name, string? Lead = null);
public record AddMemberRequest(string User);
public record AssignLeadRequest(string User);
public record ShareTeamRequest(int TeamId);
public record Team(int Id, string Name, string CreatedBy, string LeadUsername, DateTime CreatedAt);
public record TeamMember(string Username, DateTime JoinedAt);
public record TeamDetail(int Id, string Name, string CreatedBy, string LeadUsername, DateTime CreatedAt, IEnumerable<TeamMember> Members);
