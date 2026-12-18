using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Binaye.Api.Common;
using Binaye.Api.Domain;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Binaye.Api.Services;

/// <summary>
/// Creates the JWT returned at login. A JWT is a signed JSON "pass": the API puts the user's id,
/// role, building and apartment inside and signs it with a secret key. On every later request the
/// API checks the signature, so it can trust these values without a database lookup, and the
/// client cannot change them (changing one byte breaks the signature).
/// </summary>
public class TokenService(IOptions<JwtSettings> options)
{
    private readonly JwtSettings _settings = options.Value;

    public (string Token, DateTime ExpiresAt) CreateToken(AppUser user)
    {
        var claims = new List<Claim>
        {
            new(ClaimNames.UserId, user.Id.ToString()),
            new(ClaimNames.Role, user.Role.ToString()),
            new(ClaimNames.BuildingId, user.BuildingId.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email ?? ""),
            new(JwtRegisteredClaimNames.Name, user.FullName),
        };
        // Only residents belong to an apartment; the treasurer's token has no apartmentId.
        if (user.ApartmentId is Guid apartmentId)
            claims.Add(new Claim(ClaimNames.ApartmentId, apartmentId.ToString()));

        var expiresAt = DateTime.UtcNow.AddMinutes(_settings.ExpiresMinutes);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_settings.SigningKey));

        var token = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }
}
