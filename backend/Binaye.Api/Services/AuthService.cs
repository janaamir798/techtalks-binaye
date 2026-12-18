using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Data;
using Binaye.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Api.Services;

/// <summary>Registration (and, in later stories, login and invitations).</summary>
public class AuthService(BinayeDbContext db, UserManager<AppUser> userManager)
{
    /// <summary>
    /// Creates the building and its treasurer in ONE database transaction (TDD §4.9):
    /// if creating the user fails (weak password, email taken), the building is rolled back too,
    /// so we never end up with a building that has no treasurer.
    /// </summary>
    public async Task<RegisterResponse> RegisterTreasurerAsync(RegisterRequest request)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();

        var building = new Building { Name = request.BuildingName.Trim(), City = request.City.Trim() };
        db.Buildings.Add(building);
        await db.SaveChangesAsync();

        var email = request.Email.Trim();
        var user = new AppUser
        {
            UserName = email, // Identity requires a user name; we simply use the email
            Email = email,
            FullName = request.FullName.Trim(),
            Role = UserRole.Treasurer,
            BuildingId = building.Id,
            ApartmentId = null // the treasurer is not linked to an apartment
        };

        IdentityResult result;
        try
        {
            // UserManager hashes the password (PBKDF2) and runs all password/email validators.
            // It uses the same DbContext, so it is part of the transaction above.
            result = await userManager.CreateAsync(user, request.Password);
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("EmailIndex") == true)
        {
            // Two registrations with the same email at the same moment: the unique index stops the second.
            throw EmailTaken();
        }

        if (!result.Succeeded)
        {
            // Leaving without Commit() rolls the building back automatically.
            if (result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
                throw EmailTaken();

            throw new ApiException(StatusCodes.Status400BadRequest, "VALIDATION_ERROR", "Some fields are invalid.",
                new Dictionary<string, string[]> { ["password"] = result.Errors.Select(e => e.Description).ToArray() });
        }

        await transaction.CommitAsync();
        return new RegisterResponse(user.Id, building.Id, user.FullName, email, user.Role.ToString());
    }

    private static ApiException EmailTaken() =>
        new(StatusCodes.Status409Conflict, "EMAIL_TAKEN", "An account with this email already exists.");
}
