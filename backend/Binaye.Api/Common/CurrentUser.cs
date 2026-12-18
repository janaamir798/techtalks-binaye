namespace Binaye.Api.Common;

/// <summary>Names of the claims we put inside the JWT (TDD §6.3).</summary>
public static class ClaimNames
{
    public const string UserId = "sub";
    public const string Role = "role";
    public const string BuildingId = "buildingId";
    public const string ApartmentId = "apartmentId";
}

/// <summary>Role names for [Authorize(Roles = ...)], matching the UserRole enum.</summary>
public static class Roles
{
    public const string Treasurer = nameof(Domain.UserRole.Treasurer);
    public const string Resident = nameof(Domain.UserRole.Resident);
}

/// <summary>
/// Who is calling the API, read from the validated JWT. Services use this instead of trusting
/// IDs sent in the request body: the building always comes from the token (TDD §6.3).
/// All values are null for anonymous requests.
/// </summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    string? Role { get; }
    Guid? BuildingId { get; }
    Guid? ApartmentId { get; }
}

/// <summary>Reads the claims of the current HTTP request's user.</summary>
public class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private string? Claim(string type) => accessor.HttpContext?.User.FindFirst(type)?.Value;

    private static Guid? ParseGuid(string? value) => Guid.TryParse(value, out var id) ? id : null;

    public Guid? UserId => ParseGuid(Claim(ClaimNames.UserId));
    public string? Role => Claim(ClaimNames.Role);
    public Guid? BuildingId => ParseGuid(Claim(ClaimNames.BuildingId));
    public Guid? ApartmentId => ParseGuid(Claim(ClaimNames.ApartmentId));
}
