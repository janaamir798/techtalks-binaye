using System.Security.Cryptography;
using System.Text;
using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Data;
using Binaye.Api.Domain;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Api.Services;

/// <summary>Single-use resident invitation links (PRD R1, TDD §4.4, API-06).</summary>
public class InvitationService(BinayeDbContext db, ICurrentUser currentUser, IConfiguration configuration)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <summary>
    /// Creates an invitation for one apartment of the caller's building and returns the link.
    ///
    /// Security, the same idea as storing passwords:
    ///   - the token is 32 bytes from a cryptographic random generator (impossible to guess);
    ///   - only its SHA-256 hash goes into the database;
    ///   - the readable token exists only in the link we return now, never again.
    /// Someone who reads the database therefore cannot build a working invitation link.
    /// </summary>
    public async Task<InvitationDto> CreateAsync(Guid apartmentId)
    {
        // The building filter makes another building's apartment invisible → 404, nothing revealed.
        var apartment = await db.Apartments.FirstOrDefaultAsync(a => a.Id == apartmentId)
                        ?? throw new ApiException(StatusCodes.Status404NotFound, "NOT_FOUND", "Apartment not found.");

        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32)); // URL-safe text
        var invitation = new Invitation
        {
            ApartmentId = apartment.Id,
            TokenHash = HashToken(token),
            ExpiresAt = DateTime.UtcNow.Add(Lifetime),
            CreatedByUserId = currentUser.UserId!.Value
        };
        db.Invitations.Add(invitation);
        await db.SaveChangesAsync();

        var frontendBaseUrl = (configuration["Frontend:BaseUrl"] ?? "http://localhost:5173").TrimEnd('/');
        var link = $"{frontendBaseUrl}/accept-invitation?token={token}";
        return new InvitationDto(invitation.Id, apartment.Id, apartment.Number, link, invitation.ExpiresAt);
    }

    /// <summary>SHA-256 of the token text. Used when creating and when accepting an invitation.</summary>
    public static byte[] HashToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
