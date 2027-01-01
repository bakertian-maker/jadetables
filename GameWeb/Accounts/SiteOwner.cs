using System.Security.Claims;
using GameWeb.Data;
using Microsoft.AspNetCore.Identity;

namespace GameWeb.Accounts;

/// <summary>
/// The account that may see the game health page: the one whose address is in the setting Site:OwnerEmail
/// (an environment variable on the server). Without the setting, nobody may.
/// </summary>
public sealed class SiteOwner(IConfiguration config, IHostEnvironment env, UserManager<ApplicationUser> users)
{
    public async Task<bool> IsAsync(ClaimsPrincipal? visitor) =>
        visitor?.Identity?.IsAuthenticated == true && Is(await users.GetUserAsync(visitor), config["Site:OwnerEmail"], env.IsDevelopment());

    /// <summary>The address must be confirmed: until email is set up, anybody can register with any address.</summary>
    internal static bool Is(ApplicationUser? user, string? owner, bool development) =>
        user is not null && !string.IsNullOrWhiteSpace(owner)
        && string.Equals(user.Email, owner.Trim(), StringComparison.OrdinalIgnoreCase)
        && (user.EmailConfirmed || development);
}
