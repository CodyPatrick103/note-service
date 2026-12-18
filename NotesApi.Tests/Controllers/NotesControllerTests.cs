using Microsoft.AspNetCore.Mvc;
using Moq;
using NotesApi.Controllers;
using NotesApi.Models;
using NotesApi.Services;

namespace NotesApi.Tests.Controllers;

public class NotesControllerTests
{
    private readonly Mock<INotesService> _notes = new();
    private readonly NotesController _sut;

    public NotesControllerTests() =>
        _sut = new NotesController(_notes.Object).WithUser("alice");

    private static Note SampleNote(int id = 1, string owner = "alice") =>
        new(id, owner, "Title", "Body", DateTime.UtcNow);

    // ---- GET /notes ----

    [Fact]
    public async Task GetAll_ReturnsNotesVisibleToTheCurrentUser()
    {
        var expected = new[] { SampleNote(1), SampleNote(2, "bob") };
        _notes.Setup(s => s.GetVisibleNotesAsync("alice")).ReturnsAsync(expected);

        var result = await _sut.GetAll();

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Same(expected, ok.Value);
    }

    // ---- GET /notes/{id} ----

    [Fact]
    public async Task GetById_WhenVisible_ReturnsOk()
    {
        var note = SampleNote(7);
        _notes.Setup(s => s.GetNoteAsync(7, "alice")).ReturnsAsync(note);

        var result = await _sut.GetById(7);

        Assert.Same(note, Assert.IsType<OkObjectResult>(result).Value);
    }

    [Fact]
    public async Task GetById_WhenMissingOrNotVisible_ReturnsNotFound()
    {
        _notes.Setup(s => s.GetNoteAsync(7, "alice")).ReturnsAsync((Note?)null);

        Assert.IsType<NotFoundResult>(await _sut.GetById(7));
    }

    // ---- POST /notes ----

    [Fact]
    public async Task Create_WithValidInput_ReturnsCreatedAndOwnsNoteAsCurrentUser()
    {
        _notes.Setup(s => s.CreateNoteAsync("alice", It.IsAny<NewNote>())).ReturnsAsync(42);

        var result = await _sut.Create(new NewNote("Groceries", "Milk"));

        var created = Assert.IsType<CreatedResult>(result);
        Assert.Equal("/notes/42", created.Location);
        Assert.Equal(42, TestHelpers.GetId(created.Value));
        _notes.Verify(s => s.CreateNoteAsync("alice", It.Is<NewNote>(n => n.Title == "Groceries")), Times.Once);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_WithBlankTitle_ReturnsBadRequestAndDoesNotSave(string title)
    {
        var result = await _sut.Create(new NewNote(title, "body"));

        Assert.IsType<BadRequestObjectResult>(result);
        _notes.Verify(s => s.CreateNoteAsync(It.IsAny<string>(), It.IsAny<NewNote>()), Times.Never);
    }

    // ---- PUT /notes/{id} ----

    [Fact]
    public async Task Update_WhenOwner_ReturnsNoContent()
    {
        _notes.Setup(s => s.UpdateNoteAsync(1, "alice", It.IsAny<UpdateNote>())).ReturnsAsync(true);

        Assert.IsType<NoContentResult>(await _sut.Update(1, new UpdateNote("New", "Body")));
    }

    [Fact]
    public async Task Update_WhenNotOwnerOrMissing_ReturnsNotFound()
    {
        _notes.Setup(s => s.UpdateNoteAsync(1, "alice", It.IsAny<UpdateNote>())).ReturnsAsync(false);

        Assert.IsType<NotFoundResult>(await _sut.Update(1, new UpdateNote("New", "Body")));
    }

    [Fact]
    public async Task Update_WithBlankTitle_ReturnsBadRequestAndDoesNotSave()
    {
        var result = await _sut.Update(1, new UpdateNote(" ", "Body"));

        Assert.IsType<BadRequestObjectResult>(result);
        _notes.Verify(s => s.UpdateNoteAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<UpdateNote>()), Times.Never);
    }

    // ---- DELETE /notes/{id} ----

    [Fact]
    public async Task Delete_WhenOwner_ReturnsNoContent()
    {
        _notes.Setup(s => s.DeleteNoteAsync(1, "alice")).ReturnsAsync(true);

        Assert.IsType<NoContentResult>(await _sut.Delete(1));
    }

    [Fact]
    public async Task Delete_WhenNotOwnerOrMissing_ReturnsNotFound()
    {
        _notes.Setup(s => s.DeleteNoteAsync(1, "alice")).ReturnsAsync(false);

        Assert.IsType<NotFoundResult>(await _sut.Delete(1));
    }

    // ---- POST /notes/{id}/share ----

    [Fact]
    public async Task Share_WhenOwner_ReturnsNoContent()
    {
        _notes.Setup(s => s.ShareNoteAsync(1, "alice", "bob")).ReturnsAsync(true);

        Assert.IsType<NoContentResult>(await _sut.Share(1, new ShareRequest("bob")));
    }

    [Fact]
    public async Task Share_WhenNotOwnerOrMissing_ReturnsNotFound()
    {
        _notes.Setup(s => s.ShareNoteAsync(1, "alice", "bob")).ReturnsAsync(false);

        Assert.IsType<NotFoundResult>(await _sut.Share(1, new ShareRequest("bob")));
    }

    [Fact]
    public async Task Share_WithBlankUser_ReturnsBadRequestAndDoesNotShare()
    {
        var result = await _sut.Share(1, new ShareRequest(""));

        Assert.IsType<BadRequestObjectResult>(result);
        _notes.Verify(s => s.ShareNoteAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    // ---- POST /notes/{id}/share/team ----

    [Fact]
    public async Task ShareWithTeam_WhenAllowed_ReturnsNoContent()
    {
        _notes.Setup(s => s.ShareNoteWithTeamAsync(1, "alice", 5)).ReturnsAsync(true);

        Assert.IsType<NoContentResult>(await _sut.ShareWithTeam(1, new ShareTeamRequest(5)));
    }

    [Fact]
    public async Task ShareWithTeam_WhenNotOwnerOrNotTeamMember_ReturnsNotFound()
    {
        _notes.Setup(s => s.ShareNoteWithTeamAsync(1, "alice", 5)).ReturnsAsync(false);

        Assert.IsType<NotFoundResult>(await _sut.ShareWithTeam(1, new ShareTeamRequest(5)));
    }

    // ---- DELETE /notes/{id}/share/team/{teamId} ----

    [Fact]
    public async Task UnshareFromTeam_WhenShared_ReturnsNoContent()
    {
        _notes.Setup(s => s.UnshareNoteFromTeamAsync(1, "alice", 5)).ReturnsAsync(true);

        Assert.IsType<NoContentResult>(await _sut.UnshareFromTeam(1, 5));
    }

    [Fact]
    public async Task UnshareFromTeam_WhenNotSharedOrNotOwner_ReturnsNotFound()
    {
        _notes.Setup(s => s.UnshareNoteFromTeamAsync(1, "alice", 5)).ReturnsAsync(false);

        Assert.IsType<NotFoundResult>(await _sut.UnshareFromTeam(1, 5));
    }

    // ---- identity ----

    [Fact]
    public async Task Actions_UseTheUsernameFromTheToken_NotAnyoneElse()
    {
        var asBob = new NotesController(_notes.Object).WithUser("bob");
        _notes.Setup(s => s.GetVisibleNotesAsync(It.IsAny<string>())).ReturnsAsync(Array.Empty<Note>());

        await asBob.GetAll();

        _notes.Verify(s => s.GetVisibleNotesAsync("bob"), Times.Once);
        _notes.Verify(s => s.GetVisibleNotesAsync("alice"), Times.Never);
    }
}
