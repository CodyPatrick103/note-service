using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace NotesApi.Tests;

internal static class TestHelpers
{
    /// <summary>
    /// Gives the controller an authenticated user, the way the JWT middleware would:
    /// the username lives in the "sub" claim, which Program.cs maps to User.Identity.Name.
    /// </summary>
    public static T WithUser<T>(this T controller, string username) where T : ControllerBase
    {
        var identity = new ClaimsIdentity(
            new[] { new Claim("sub", username) },
            authenticationType: "Test",
            nameType: "sub",
            roleType: null);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
        return controller;
    }

    /// <summary>Reads the "id" property from the anonymous object the controllers return on create.</summary>
    public static int GetId(object? value) =>
        (int)value!.GetType().GetProperty("id")!.GetValue(value)!;
}
