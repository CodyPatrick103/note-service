using Microsoft.AspNetCore.Mvc;
using Moq;
using NotesApi.Controllers;
using NotesApi.Models;
using NotesApi.Services;

namespace NotesApi.Tests.Controllers;

public class TeamsControllerTests
{
    private readonly Mock<ITeamService> _teams = new();
    private readonly Mock<INotesService> _notes = new();
    private readonly TeamsController _sut;

    public TeamsControllerTests() =>
        _sut = new TeamsController(_teams.Object, _notes.Object).WithUser("alice");

    // ---- POST /teams ----

    [Fact]
    public async Task Create_WithValidName_ReturnsCreatedAndTrimsName()
    {
        _teams.Setup(s => s.CreateTeamAsync("Design", "alice", "alice")).ReturnsAsync(3);

        var result = await _sut.Create(new NewTeam("  Design  "));

        var created = Assert.IsType<CreatedResult>(result);
        Assert.Equal("/teams/3", created.Location);
        Assert.Equal(3, TestHelpers.GetId(created.Value));
        _teams.Verify(s => s.CreateTeamAsync("Design", "alice", "alice"), Times.Once);
    }

    [Theory]
    [InlineData("")]
    [InlineData("    ")]
    public async Task Create_WithBlankName_ReturnsBadRequest(string name)
    {
        Assert.IsType<BadRequestObjectResult>(await _sut.Create(new NewTeam(name)));
        _teams.Verify(s => s.CreateTeamAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Create_WithNameOver100Characters_ReturnsBadRequest()
    {
        var result = await _sut.Create(new NewTeam(new string('x', 101)));

        Assert.IsType<BadRequestObjectResult>(result);
        _teams.Verify(s => s.CreateTeamAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Create_WithADifferentLead_PassesTheTrimmedLeadToTheService()
    {
        _teams.Setup(s => s.CreateTeamAsync("Design", "alice", "bob")).ReturnsAsync(4);

        var result = await _sut.Create(new NewTeam("Design", "  bob "));

        Assert.IsType<CreatedResult>(result);
        _teams.Verify(s => s.CreateTeamAsync("Design", "alice", "bob"), Times.Once);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_WithNoLeadSpecified_DefaultsLeadToTheCreator(string? lead)
    {
        _teams.Setup(s => s.CreateTeamAsync("Design", "alice", "alice")).ReturnsAsync(5);

        var result = await _sut.Create(new NewTeam("Design", lead));

        Assert.IsType<CreatedResult>(result);
        _teams.Verify(s => s.CreateTeamAsync("Design", "alice", "alice"), Times.Once);
    }

    [Fact]
    public async Task Create_WhenLeadIsNotARegisteredUser_ReturnsBadRequest()
    {
        _teams.Setup(s => s.CreateTeamAsync("Design", "alice", "ghost")).ReturnsAsync((int?)null);

        Assert.IsType<BadRequestObjectResult>(await _sut.Create(new NewTeam("Design", "ghost")));
    }

    // ---- GET /teams ----

    [Fact]
    public async Task GetMine_ReturnsTheCurrentUsersTeams()
    {
        var expected = new[] { new Team(1, "Design", "alice", "alice", DateTime.UtcNow) };
        _teams.Setup(s => s.GetMyTeamsAsync("alice")).ReturnsAsync(expected);

        var result = await _sut.GetMine();

        Assert.Same(expected, Assert.IsType<OkObjectResult>(result).Value);
    }

    // ---- GET /teams/{id} ----

    [Fact]
    public async Task Get_WhenMember_ReturnsTeamDetailIncludingLead()
    {
        var detail = new TeamDetail(1, "Design", "alice", "alice", DateTime.UtcNow,
            new[] { new TeamMember("alice", DateTime.UtcNow) });
        _teams.Setup(s => s.GetTeamAsync(1, "alice")).ReturnsAsync(detail);

        var ok = Assert.IsType<OkObjectResult>(await _sut.Get(1));

        Assert.Same(detail, ok.Value);
        Assert.Equal("alice", detail.LeadUsername);
    }

    [Fact]
    public async Task Get_WhenNotMemberOrMissing_ReturnsNotFound()
    {
        _teams.Setup(s => s.GetTeamAsync(1, "alice")).ReturnsAsync((TeamDetail?)null);

        Assert.IsType<NotFoundResult>(await _sut.Get(1));
    }

    // ---- DELETE /teams/{id} ----

    [Fact]
    public async Task Delete_WhenLead_ReturnsNoContent()
    {
        _teams.Setup(s => s.DeleteTeamAsync(1, "alice")).ReturnsAsync(true);

        Assert.IsType<NoContentResult>(await _sut.Delete(1));
    }

    [Fact]
    public async Task Delete_WhenNotLeadOrMissing_ReturnsNotFound()
    {
        _teams.Setup(s => s.DeleteTeamAsync(1, "alice")).ReturnsAsync(false);

        Assert.IsType<NotFoundResult>(await _sut.Delete(1));
    }

    // ---- POST /teams/{id}/members (lead only) ----

    [Fact]
    public async Task AddMember_WhenAdded_ReturnsNoContentAndTrimsUsername()
    {
        _teams.Setup(s => s.AddMemberAsync(1, "alice", "bob")).ReturnsAsync(AddMemberResult.Added);

        var result = await _sut.AddMember(1, new AddMemberRequest("  bob "));

        Assert.IsType<NoContentResult>(result);
        _teams.Verify(s => s.AddMemberAsync(1, "alice", "bob"), Times.Once);
    }

    [Fact]
    public async Task AddMember_WhenCallerIsAMemberButNotTheLead_ReturnsForbid()
    {
        _teams.Setup(s => s.AddMemberAsync(1, "alice", "bob")).ReturnsAsync(AddMemberResult.Forbidden);

        Assert.IsType<ForbidResult>(await _sut.AddMember(1, new AddMemberRequest("bob")));
    }

    [Fact]
    public async Task AddMember_WhenUserDoesNotExist_ReturnsBadRequest()
    {
        _teams.Setup(s => s.AddMemberAsync(1, "alice", "ghost")).ReturnsAsync(AddMemberResult.UserNotFound);

        Assert.IsType<BadRequestObjectResult>(await _sut.AddMember(1, new AddMemberRequest("ghost")));
    }

    [Fact]
    public async Task AddMember_WhenTeamMissingOrCallerNotAMember_ReturnsNotFound()
    {
        _teams.Setup(s => s.AddMemberAsync(1, "alice", "bob")).ReturnsAsync(AddMemberResult.TeamNotFound);

        Assert.IsType<NotFoundResult>(await _sut.AddMember(1, new AddMemberRequest("bob")));
    }

    [Fact]
    public async Task AddMember_WithBlankUser_ReturnsBadRequestAndDoesNotCallService()
    {
        var result = await _sut.AddMember(1, new AddMemberRequest("  "));

        Assert.IsType<BadRequestObjectResult>(result);
        _teams.Verify(s => s.AddMemberAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    // ---- DELETE /teams/{id}/members/{username} (lead only) ----

    [Fact]
    public async Task RemoveMember_WhenRemoved_ReturnsNoContent()
    {
        _teams.Setup(s => s.RemoveMemberAsync(1, "alice", "bob")).ReturnsAsync(RemoveMemberResult.Removed);

        Assert.IsType<NoContentResult>(await _sut.RemoveMember(1, "bob"));
    }

    [Fact]
    public async Task RemoveMember_WhenNotFound_ReturnsNotFound()
    {
        _teams.Setup(s => s.RemoveMemberAsync(1, "alice", "bob")).ReturnsAsync(RemoveMemberResult.NotFound);

        Assert.IsType<NotFoundResult>(await _sut.RemoveMember(1, "bob"));
    }

    [Fact]
    public async Task RemoveMember_WhenCallerIsNotTheLead_ReturnsForbid()
    {
        _teams.Setup(s => s.RemoveMemberAsync(1, "alice", "bob")).ReturnsAsync(RemoveMemberResult.Forbidden);

        Assert.IsType<ForbidResult>(await _sut.RemoveMember(1, "bob"));
    }

    [Fact]
    public async Task RemoveMember_WhenTargetIsTheLead_ReturnsBadRequest()
    {
        _teams.Setup(s => s.RemoveMemberAsync(1, "alice", "carol")).ReturnsAsync(RemoveMemberResult.CannotRemoveLead);

        Assert.IsType<BadRequestObjectResult>(await _sut.RemoveMember(1, "carol"));
    }

    // ---- PUT /teams/{id}/lead (lead only) ----

    [Fact]
    public async Task AssignLead_WhenAssigned_ReturnsNoContentAndTrimsUsername()
    {
        _teams.Setup(s => s.AssignLeadAsync(1, "alice", "bob")).ReturnsAsync(AssignLeadResult.Assigned);

        var result = await _sut.AssignLead(1, new AssignLeadRequest(" bob "));

        Assert.IsType<NoContentResult>(result);
        _teams.Verify(s => s.AssignLeadAsync(1, "alice", "bob"), Times.Once);
    }

    [Fact]
    public async Task AssignLead_WhenNewLeadIsNotAMember_ReturnsBadRequest()
    {
        _teams.Setup(s => s.AssignLeadAsync(1, "alice", "dave")).ReturnsAsync(AssignLeadResult.NotAMember);

        Assert.IsType<BadRequestObjectResult>(await _sut.AssignLead(1, new AssignLeadRequest("dave")));
    }

    [Fact]
    public async Task AssignLead_WhenCallerIsNotTheLead_ReturnsForbid()
    {
        _teams.Setup(s => s.AssignLeadAsync(1, "alice", "bob")).ReturnsAsync(AssignLeadResult.Forbidden);

        Assert.IsType<ForbidResult>(await _sut.AssignLead(1, new AssignLeadRequest("bob")));
    }

    [Fact]
    public async Task AssignLead_WhenTeamMissingOrCallerNotAMember_ReturnsNotFound()
    {
        _teams.Setup(s => s.AssignLeadAsync(1, "alice", "bob")).ReturnsAsync(AssignLeadResult.TeamNotFound);

        Assert.IsType<NotFoundResult>(await _sut.AssignLead(1, new AssignLeadRequest("bob")));
    }

    [Fact]
    public async Task AssignLead_WithBlankUser_ReturnsBadRequestAndDoesNotCallService()
    {
        var result = await _sut.AssignLead(1, new AssignLeadRequest(""));

        Assert.IsType<BadRequestObjectResult>(result);
        _teams.Verify(s => s.AssignLeadAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    // ---- GET /teams/{id}/notes ----

    [Fact]
    public async Task GetNotes_WhenMember_ReturnsTheTeamsNotes()
    {
        var expected = new[] { new Note(1, "bob", "Plan", "Body", DateTime.UtcNow) };
        _notes.Setup(s => s.GetTeamNotesAsync(1, "alice")).ReturnsAsync(expected);

        var result = await _sut.GetNotes(1);

        Assert.Same(expected, Assert.IsType<OkObjectResult>(result).Value);
    }

    [Fact]
    public async Task GetNotes_WhenNotMember_ReturnsNotFound()
    {
        _notes.Setup(s => s.GetTeamNotesAsync(1, "alice")).ReturnsAsync((IEnumerable<Note>?)null);

        Assert.IsType<NotFoundResult>(await _sut.GetNotes(1));
    }
}
