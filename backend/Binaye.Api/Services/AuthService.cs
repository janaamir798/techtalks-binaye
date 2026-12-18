using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Data;
using Binaye.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Api.Services;

/// <summary>Registration and login (invitations follow in a later story).</summary>
public class AuthService(
    BinayeDbContext db,
    UserManager<AppUser> userManager,
    TokenService tokenService,
    ILogger<AuthService> logger)
{
    /// <summary>
    /// Checks email + password and returns a JWT. Uses Identity's lockout counter:
    /// every wrong password counts; the 5th in a row locks the account for 5 minutes (TDD §6.3).
    /// Unknown email and wrong password give the SAME message, so an attacker cannot find out
    /// which emails have accounts.
    /// </summary>
    public async Task<LoginResponse> LoginAsync(LoginRequest request)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            logger.LogWarning("Failed login for unknown email {Email}", request.Email);
            throw InvalidCredentials();
        }

        if (await userManager.IsLockedOutAsync(user))
            throw AccountLocked();

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            await userManager.AccessFailedAsync(user); // +1 failed attempt; locks the account at 5
            logger.LogWarning("Failed login for user {UserId}", user.Id);
            if (await userManager.IsLockedOutAsync(user))
                throw AccountLocked();
            throw InvalidCredentials();
        }

        await userManager.ResetAccessFailedCountAsync(user); // a successful login clears the counter
        var (token, expiresAt) = tokenService.CreateToken(user);
        return new LoginResponse(token, expiresAt, ToDto(user));
    }

    /// <summary>The account behind the current token (used by GET /api/auth/me).</summary>
    public async Task<CurrentUserDto> GetCurrentUserAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString())
                   ?? throw new ApiException(StatusCodes.Status401Unauthorized, "UNAUTHENTICATED", "Please log in again.");
        return ToDto(user);
    }

    private static CurrentUserDto ToDto(AppUser user) =>
        new(user.Id, user.FullName, user.Email ?? "", user.Role.ToString(), user.BuildingId, user.ApartmentId);

    private static ApiException InvalidCredentials() =>
        new(StatusCodes.Status401Unauthorized, "INVALID_CREDENTIALS", "Email or password is incorrect.");

    private static ApiException AccountLocked() =>
        new(StatusCodes.Status423Locked, "ACCOUNT_LOCKED",
            "Too many failed login attempts. Please try again in 5 minutes.");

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
