using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Binaye.Api.Controllers;

/// <summary>Authentication endpoints (TDD §5.1, API-01..03).</summary>
[ApiController]
[Route("api/auth")]
[EnableRateLimiting(RateLimits.Auth)]
public class AuthController(AuthService authService, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>API-01: create a treasurer account together with their building.</summary>
    [HttpPost("register")]
    [ProducesResponseType<ApiResponse<RegisterResponse>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        // [ApiController] has already validated the request body (400 if invalid) before we get here.
        var result = await authService.RegisterTreasurerAsync(request);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<RegisterResponse>.Ok(result));
    }

    /// <summary>API-02: log in and receive a JWT valid for 2 hours.</summary>
    [HttpPost("login")]
    [ProducesResponseType<ApiResponse<LoginResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Login(LoginRequest request) =>
        Ok(ApiResponse<LoginResponse>.Ok(await authService.LoginAsync(request)));

    /// <summary>
    /// API-03: create a resident account from an invitation link (public; the token is the proof).
    /// Returns a JWT so the resident is logged in immediately.
    /// </summary>
    [HttpPost("accept-invitation")]
    [ProducesResponseType<ApiResponse<LoginResponse>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AcceptInvitation(AcceptInvitationRequest request) =>
        StatusCode(StatusCodes.Status201Created,
            ApiResponse<LoginResponse>.Ok(await authService.AcceptInvitationAsync(request)));

    /// <summary>Who am I? Requires a valid token; handy to check a token and to restore the UI.</summary>
    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<ApiResponse<CurrentUserDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Me() =>
        Ok(ApiResponse<CurrentUserDto>.Ok(await authService.GetCurrentUserAsync(currentUser.UserId!.Value)));
}
