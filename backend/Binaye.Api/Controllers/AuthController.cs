using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Binaye.Api.Controllers;

/// <summary>Public authentication endpoints (TDD §5.1, API-01..03).</summary>
[ApiController]
[Route("api/auth")]
public class AuthController(AuthService authService) : ControllerBase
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
}
