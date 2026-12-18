using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NotesApi.Models;
using NotesApi.Services;

namespace NotesApi.Controllers;

[ApiController]
[Authorize]
[Route("notes")]
public class NotesController(INotesService notes) : ControllerBase
{
    // The caller's username, taken from the validated JWT's "sub" claim.
    // It can't be spoofed by the client: the token is signed by the server.
    private string CurrentUser => User.Identity!.Name!;

    [HttpGet]
    public async Task<IActionResult> GetAll() =>
        Ok(await notes.GetVisibleNotesAsync(CurrentUser));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var note = await notes.GetNoteAsync(id, CurrentUser);
        return note is null ? NotFound() : Ok(note);
    }

    [HttpPost]
    public async Task<IActionResult> Create(NewNote input)
    {
        if (string.IsNullOrWhiteSpace(input.Title)) return BadRequest("Title is required.");

        var id = await notes.CreateNoteAsync(CurrentUser, input);
        return Created($"/notes/{id}", new { id });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateNote input)
    {
        if (string.IsNullOrWhiteSpace(input.Title)) return BadRequest("Title is required.");

        return await notes.UpdateNoteAsync(id, CurrentUser, input) ? NoContent() : NotFound();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id) =>
        await notes.DeleteNoteAsync(id, CurrentUser) ? NoContent() : NotFound();

    [HttpPost("{id:int}/share")]
    public async Task<IActionResult> Share(int id, ShareRequest input)
    {
        if (string.IsNullOrWhiteSpace(input.User)) return BadRequest("User is required.");

        return await notes.ShareNoteAsync(id, CurrentUser, input.User) ? NoContent() : NotFound();
    }

    [HttpPost("{id:int}/share/team")]
    public async Task<IActionResult> ShareWithTeam(int id, ShareTeamRequest input) =>
        await notes.ShareNoteWithTeamAsync(id, CurrentUser, input.TeamId) ? NoContent() : NotFound();

    [HttpDelete("{id:int}/share/team/{teamId:int}")]
    public async Task<IActionResult> UnshareFromTeam(int id, int teamId) =>
        await notes.UnshareNoteFromTeamAsync(id, CurrentUser, teamId) ? NoContent() : NotFound();
}
