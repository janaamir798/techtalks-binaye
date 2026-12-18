using Microsoft.AspNetCore.Identity;

namespace Binaye.Api.Domain;

/// <summary>
/// Login account (TDD §4.2). Extends ASP.NET Core Identity's user, which already provides
/// Email, PasswordHash (PBKDF2), lockout fields, etc. We only add our own columns.
/// The role is a simple column: a user is either the Treasurer or a Resident.
/// </summary>
public class AppUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = "";
    public UserRole Role { get; set; }
    public Guid BuildingId { get; set; }

    /// <summary>Required for residents, null for the treasurer (enforced by a check constraint).</summary>
    public Guid? ApartmentId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
