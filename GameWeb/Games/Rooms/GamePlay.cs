namespace GameWeb.Games.Rooms;

/// <summary>
/// One player's game, as Scripts/measure.ts needs it to count games started and finished.
/// <see cref="Id"/> only tells games apart in the browser; it is never sent to Google.
/// </summary>
/// <param name="Mode">"computer" (quick play), "friends", "room_alone" (a private room with only the computer) or "solo".</param>
/// <param name="Difficulty">The computer's level; null if there is none, or no computer player.</param>
/// <param name="Again">Not the first game in this room.</param>
/// <param name="Over">The game has ended, for this player at least.</param>
/// <param name="Ending">"finished", "resigned" or "knocked_out", once it is over.</param>
public sealed record GamePlay(
    string Game, string Id, string Mode, string? Difficulty = null, int People = 1,
    bool Private = false, bool Host = false, bool Started = false, bool Again = false, bool Over = false, string? Ending = null);
