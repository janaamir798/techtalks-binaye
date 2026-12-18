using Binaye.Api.Domain;
using Microsoft.AspNetCore.Identity;

namespace Binaye.Api.Services;

/// <summary>
/// TDD §4.2: passwords need at least one letter and one digit. Identity's built-in options can
/// require a digit, but only "a lowercase" or "an uppercase" letter separately, so this small
/// validator adds the rule "any letter". Identity runs it automatically on every new password.
/// </summary>
public class LetterPasswordValidator : IPasswordValidator<AppUser>
{
    public Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string? password)
    {
        var hasLetter = password?.Any(char.IsLetter) ?? false;
        return Task.FromResult(hasLetter
            ? IdentityResult.Success
            : IdentityResult.Failed(new IdentityError
            {
                Code = "PasswordRequiresLetter",
                Description = "Passwords must contain at least one letter."
            }));
    }
}
