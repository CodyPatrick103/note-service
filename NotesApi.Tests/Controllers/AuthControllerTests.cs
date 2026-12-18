using Microsoft.AspNetCore.Mvc;
using Moq;
using NotesApi.Controllers;
using NotesApi.Models;
using NotesApi.Services;

namespace NotesApi.Tests.Controllers;

public class AuthControllerTests
{
    private readonly Mock<IUserService> _users = new();
    private readonly Mock<ITokenService> _tokens = new();
    private readonly AuthController _sut;

    public AuthControllerTests() =>
        _sut = new AuthController(_users.Object, _tokens.Object);

    // ---- POST /auth/register ----

    [Fact]
    public async Task Register_WithValidCredentials_Returns201AndTrimsUsername()
    {
        _users.Setup(s => s.RegisterAsync("alice", "correct-horse")).ReturnsAsync(true);

        var result = await _sut.Register(new Credentials("  alice ", "correct-horse"));

        var status = Assert.IsType<StatusCodeResult>(result);
        Assert.Equal(201, status.StatusCode);
        _users.Verify(s => s.RegisterAsync("alice", "correct-horse"), Times.Once);
    }

    [Fact]
    public async Task Register_WhenUsernameTaken_ReturnsConflict()
    {
        _users.Setup(s => s.RegisterAsync("alice", "correct-horse")).ReturnsAsync(false);

        Assert.IsType<ConflictObjectResult>(await _sut.Register(new Credentials("alice", "correct-horse")));
    }

    [Theory]
    [InlineData("ab")]    // too short
    [InlineData("  a  ")] // too short once trimmed
    public async Task Register_WithTooShortUsername_ReturnsBadRequest(string username)
    {
        Assert.IsType<BadRequestObjectResult>(await _sut.Register(new Credentials(username, "correct-horse")));
        _users.Verify(s => s.RegisterAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Register_WithTooLongUsername_ReturnsBadRequest()
    {
        var result = await _sut.Register(new Credentials(new string('a', 101), "correct-horse"));

        Assert.IsType<BadRequestObjectResult>(result);
        _users.Verify(s => s.RegisterAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Register_WithShortPassword_ReturnsBadRequest()
    {
        Assert.IsType<BadRequestObjectResult>(await _sut.Register(new Credentials("alice", "short")));
        _users.Verify(s => s.RegisterAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    // ---- POST /auth/login ----

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsTokenForTheStoredUsername()
    {
        var expires = DateTime.UtcNow.AddHours(1);
        // The user typed "ALICE"; the database knows the account as "alice".
        _users.Setup(s => s.ValidateAsync("ALICE", "correct-horse")).ReturnsAsync("alice");
        _tokens.Setup(s => s.CreateToken("alice")).Returns(("jwt-token", expires));

        var result = await _sut.Login(new Credentials("ALICE", "correct-horse"));

        var response = Assert.IsType<AuthResponse>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal("jwt-token", response.Token);
        Assert.Equal(expires, response.ExpiresAt);
        _tokens.Verify(s => s.CreateToken("alice"), Times.Once);
    }

    [Fact]
    public async Task Login_WithBadCredentials_ReturnsUnauthorizedAndIssuesNoToken()
    {
        _users.Setup(s => s.ValidateAsync("alice", "wrong")).ReturnsAsync((string?)null);

        var result = await _sut.Login(new Credentials("alice", "wrong"));

        Assert.IsType<UnauthorizedObjectResult>(result);
        _tokens.Verify(s => s.CreateToken(It.IsAny<string>()), Times.Never);
    }
}
