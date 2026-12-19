using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Data;
using Binaye.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Api.Services;

/// <summary>Treasurer registration, login, and resident sign-up through an invitation.</summary>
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
            logger.LogWarning("Failed login for an unknown email on /api/auth/login");
            throw InvalidCredentials();
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            logger.LogWarning("Failed login for user {UserId} on /api/auth/login: account locked", user.Id);
            throw AccountLocked();
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            await userManager.AccessFailedAsync(user); // +1 failed attempt; locks the account at 5
            logger.LogWarning("Failed login for user {UserId} on /api/auth/login: wrong password", user.Id);
            if (await userManager.IsLockedOutAsync(user))
                throw AccountLocked();
            throw InvalidCredentials();
        }

        // Residents of a deactivated apartment have moved out (TDD §6.3). Checked after the password,
        // so only the account's owner learns this.
        if (user.ApartmentId is Guid apartmentId
            && !await db.Apartments.IgnoreQueryFilters().AnyAsync(a => a.Id == apartmentId && a.IsActive))
        {
            logger.LogWarning("Failed login for user {UserId} on /api/auth/login: apartment inactive", user.Id);
            throw new ApiException(StatusCodes.Status403Forbidden, "APARTMENT_INACTIVE",
                "Your apartment is no longer active, so you can't log in. Please contact your treasurer.");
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

        // If this throws (weak password, email taken), we leave without Commit() and the
        // building is rolled back automatically.
        await CreateUserAsync(user, request.Password);

        await transaction.CommitAsync();
        return new RegisterResponse(user.Id, building.Id, user.FullName, email, user.Role.ToString());
    }

    /// <summary>The invitation behind a link, or 410 if the link is unknown, used, expired or for an inactive apartment.</summary>
    public async Task<Invitation> FindValidInvitationAsync(string token)
    {
        var tokenHash = InvitationService.HashToken(token.Trim());

        // The caller is anonymous, so the building filter would hide every invitation:
        // IgnoreQueryFilters() is needed here. The token itself is the proof of access.
        var invitation = await db.Invitations.IgnoreQueryFilters()
            .Include(i => i.Apartment)
            .FirstOrDefaultAsync(i => i.TokenHash == tokenHash);
        if (invitation is null || invitation.UsedAt is not null
            || invitation.ExpiresAt <= DateTime.UtcNow || !invitation.Apartment.IsActive)
            throw InvitationInvalid();
        return invitation;
    }

    /// <summary>
    /// API-03: a resident opens their invitation link and creates an account for that apartment.
    /// In ONE transaction (TDD §4.9): mark the invitation used + create the user. If creating the
    /// user fails (email taken, weak password), the invitation goes back to unused, so the
    /// resident can simply fix the form and try again with the same link.
    /// Returns a login response, so the resident is logged in straight away.
    /// </summary>
    public async Task<LoginResponse> AcceptInvitationAsync(AcceptInvitationRequest request)
    {
        var invitation = await FindValidInvitationAsync(request.Token);

        await using var transaction = await db.Database.BeginTransactionAsync();

        // Mark it used with a conditional UPDATE ("... WHERE UsedAt IS NULL"). If two people open the
        // same link at the same moment, only one UPDATE changes a row; the other sees 0 rows and stops.
        int claimed = await db.Invitations.IgnoreQueryFilters()
            .Where(i => i.Id == invitation.Id && i.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.UsedAt, DateTime.UtcNow));
        if (claimed == 0)
            throw InvitationInvalid();

        var email = request.Email.Trim();
        var user = new AppUser
        {
            UserName = email,
            Email = email,
            FullName = request.FullName.Trim(),
            Role = UserRole.Resident,
            BuildingId = invitation.Apartment.BuildingId, // taken from the invitation, never from the request
            ApartmentId = invitation.ApartmentId          // linked to this one apartment only
        };
        await CreateUserAsync(user, request.Password);

        await transaction.CommitAsync();

        var (token, expiresAt) = tokenService.CreateToken(user);
        return new LoginResponse(token, expiresAt, ToDto(user));
    }

    /// <summary>
    /// Creates an Identity user (hashes the password with PBKDF2 and runs the password/email
    /// validators) and turns Identity's errors into our API errors. It uses the same DbContext,
    /// so it takes part in the caller's transaction.
    /// </summary>
    private async Task CreateUserAsync(AppUser user, string password)
    {
        IdentityResult result;
        try
        {
            result = await userManager.CreateAsync(user, password);
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("EmailIndex") == true)
        {
            // Two sign-ups with the same email at the same moment: the unique index stops the second.
            throw EmailTaken();
        }

        if (result.Succeeded) return;

        if (result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
            throw EmailTaken();

        throw new ApiException(StatusCodes.Status400BadRequest, "VALIDATION_ERROR", "Some fields are invalid.",
            new Dictionary<string, string[]> { ["password"] = result.Errors.Select(e => e.Description).ToArray() });
    }

    private static ApiException EmailTaken() =>
        new(StatusCodes.Status409Conflict, "EMAIL_TAKEN", "An account with this email already exists.");

    /// <summary>Same message for unknown, used and expired links (PRD R1), so nothing is revealed.</summary>
    private static ApiException InvitationInvalid() =>
        new(StatusCodes.Status410Gone, "INVITATION_INVALID", "This invitation is no longer valid");
}
