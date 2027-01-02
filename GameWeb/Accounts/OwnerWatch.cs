using GameWeb.Games.Rooms;
using Microsoft.AspNetCore.Components.Authorization;

namespace GameWeb.Accounts;

/// <summary>
/// Lets the site's owner (<see cref="SiteOwner"/>), watching one person play against the computer, see the
/// game as that person sees it, with their cards. Everybody else who watches, and the owner in a game between
/// people, sees only what is on the table. Looking changes nothing: moves are still made under the watcher's own id.
/// </summary>
public sealed class OwnerWatch(IServiceProvider services, ILogger<OwnerWatch> logger)
{
    bool _owner;

    /// <summary>Call once, when the page has joined the room. Only for somebody without a seat does it look up who they are.</summary>
    public async Task CheckAsync(JoinOutcome outcome)
    {
        if (outcome != JoinOutcome.Spectating) return;
        try
        {
            _owner = services.GetService<SiteOwner>() is { } site && services.GetService<AuthenticationStateProvider>() is { } auth
                && await site.IsAsync((await auth.GetAuthenticationStateAsync()).User);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not find out whether the site's owner is watching"); // then they see what everybody sees
        }
    }

    /// <summary>The player whose view of the room to show.</summary>
    public string Eyes(Room room, string viewerId) => (_owner ? room.OnlyPersonFor(viewerId)?.PlayerId : null) ?? viewerId;

    /// <summary>Whose cards the owner sees; null when this is an ordinary view.</summary>
    public string? Name(Room? room, string viewerId) => _owner ? room?.OnlyPersonFor(viewerId)?.Name : null;
}
