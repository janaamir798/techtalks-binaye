using System.ComponentModel.DataAnnotations;

namespace Binaye.Api.Contracts;

// "Contracts" (DTOs = Data Transfer Objects) are the JSON shapes the API accepts and returns.
// They are separate from the database entities so we never expose or accept fields by accident
// (for example, a client can never send its own BuildingId or Role).

/// <summary>Body of POST /api/auth/register (API-01): creates the treasurer and the building.</summary>
public class RegisterRequest
{
    [Required, StringLength(100, MinimumLength = 2)]
    public string FullName { get; set; } = "";

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    /// <summary>At least 8 characters with a letter and a digit (checked by Identity).</summary>
    [Required]
    public string Password { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 2)]
    public string BuildingName { get; set; } = "";

    [Required, StringLength(60, MinimumLength = 2)]
    public string City { get; set; } = "";
}

public record RegisterResponse(Guid UserId, Guid BuildingId, string FullName, string Email, string Role);

/// <summary>Body of POST /api/auth/check-invitation (API-16).</summary>
public class CheckInvitationRequest
{
    [Required]
    public string Token { get; set; } = "";
}

public record CheckInvitationResponse(bool Valid);

/// <summary>Body of POST /api/auth/accept-invitation (API-03): the token from the link + the new account.</summary>
public class AcceptInvitationRequest
{
    [Required]
    public string Token { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 2)]
    public string FullName { get; set; } = "";

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    [Required]
    public string Password { get; set; } = "";
}

/// <summary>Body of POST /api/auth/login (API-02).</summary>
public class LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required]
    public string Password { get; set; } = "";
}

/// <summary>The logged-in user, as the React app needs it (also returned by GET /api/auth/me).</summary>
public record CurrentUserDto(Guid Id, string FullName, string Email, string Role, Guid BuildingId, Guid? ApartmentId);

/// <summary>Login result: the JWT to send as "Authorization: Bearer ..." on every later request.</summary>
public record LoginResponse(string Token, DateTime ExpiresAt, CurrentUserDto User);
