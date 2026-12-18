using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NotesApi.Models;
using NotesApi.Services;

namespace NotesApi.Controllers;

[ApiController]
[Authorize]
[Route("teams")]
public class TeamsController(ITeamService teams, INotesService notes) : ControllerBase
{
    private string CurrentUser => User.Identity!.Name!;

    // POST /teams - create a team. The creator is the lead unless a different "lead" user is named.
    [HttpPost]
    public async Task<IActionResult> Create(NewTeam input)
    {
        var name = input.Name.Trim();
        if (name.Length is < 1 or > 100) return BadRequest("Team name must be 1-100 characters.");

        var lead = string.IsNullOrWhiteSpace(input.Lead) ? CurrentUser : input.Lead.Trim();

        var id = await teams.CreateTeamAsync(name, CurrentUser, lead);
        if (id is null) return BadRequest("Lead user not found.");

        return Created($"/teams/{id}", new { id = id.Value });
    }

    // GET /teams - teams the caller belongs to
    [HttpGet]
    public async Task<IActionResult> GetMine() =>
        Ok(await teams.GetMyTeamsAsync(CurrentUser));

    // GET /teams/{id} - team details, lead and members (members only)
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var team = await teams.GetTeamAsync(id, CurrentUser);
        return team is null ? NotFound() : Ok(team);
    }

    // DELETE /teams/{id} - lead only
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id) =>
        await teams.DeleteTeamAsync(id, CurrentUser) ? NoContent() : NotFound();

    // POST /teams/{id}/members - lead only: add a registered user
    [HttpPost("{id:int}/members")]
    public async Task<IActionResult> AddMember(int id, AddMemberRequest input)
    {
        if (string.IsNullOrWhiteSpace(input.User)) return BadRequest("User is required.");

        return await teams.AddMemberAsync(id, CurrentUser, input.User.Trim()) switch
        {
            AddMemberResult.Added => NoContent(),
            AddMemberResult.UserNotFound => BadRequest("User not found."),
            AddMemberResult.Forbidden => Forbid(),
            _ => NotFound()
        };
    }

    // DELETE /teams/{id}/members/{username} - lead only
    [HttpDelete("{id:int}/members/{username}")]
    public async Task<IActionResult> RemoveMember(int id, string username)
    {
        return await teams.RemoveMemberAsync(id, CurrentUser, username) switch
        {
            RemoveMemberResult.Removed => NoContent(),
            RemoveMemberResult.Forbidden => Forbid(),
            RemoveMemberResult.CannotRemoveLead => BadRequest("The team lead can't be removed; assign a new lead first."),
            _ => NotFound()
        };
    }

    // PUT /teams/{id}/lead - lead only: hand the role to another existing member
    [HttpPut("{id:int}/lead")]
    public async Task<IActionResult> AssignLead(int id, AssignLeadRequest input)
    {
        if (string.IsNullOrWhiteSpace(input.User)) return BadRequest("User is required.");

        return await teams.AssignLeadAsync(id, CurrentUser, input.User.Trim()) switch
        {
            AssignLeadResult.Assigned => NoContent(),
            AssignLeadResult.NotAMember => BadRequest("The new lead must already be a member of the team."),
            AssignLeadResult.Forbidden => Forbid(),
            _ => NotFound()
        };
    }

    // GET /teams/{id}/notes - every note shared with the team (members only)
    [HttpGet("{id:int}/notes")]
    public async Task<IActionResult> GetNotes(int id)
    {
        var teamNotes = await notes.GetTeamNotesAsync(id, CurrentUser);
        return teamNotes is null ? NotFound() : Ok(teamNotes);
    }
}
