using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NotesApi.Models;
using NotesApi.Services;

namespace NotesApi.Controllers;

[ApiController]
[AllowAnonymous]
[Route("auth")]
public class AuthController(IUserService users, ITokenService tokens) : ControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> Register(Credentials input)
    {
        var username = input.Username.Trim();
        if (username.Length is < 3 or > 100)
            return BadRequest("Username must be 3-100 characters.");
        if (input.Password.Length < 8)
            return BadRequest("Password must be at least 8 characters.");

        return await users.RegisterAsync(username, input.Password)
            ? StatusCode(StatusCodes.Status201Created)
            : Conflict("Username already taken.");
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(Credentials input)
    {
        var username = await users.ValidateAsync(input.Username.Trim(), input.Password);
        if (username is null) return Unauthorized("Invalid username or password.");

        var (token, expiresAt) = tokens.CreateToken(username);
        return Ok(new AuthResponse(token, expiresAt));
    }
}
