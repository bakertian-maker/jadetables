namespace GameWeb.Games.ThreeKingdoms;

/// <summary>Which sounds go with what has just happened. The browser makes them (gameweb.play in Scripts/gameweb.ts, which knows the same names).</summary>
public static class TkSounds
{
    public static readonly IReadOnlyList<string> Names = ["dice", "hooves", "boat", "gong", "build", "coins", "card", "event", "gate", "turn", "win", "lose"];

    /// <summary>The sounds between two views of the same game, in the order they should be heard; at most three.</summary>
    public static IReadOnlyList<string> Between(TkView? before, TkView now)
    {
        // Nothing for whoever has only just come in, or for a new game in the same room.
        if (before is not { Started: true } || !now.Started || now.LogCount < before.LogCount) return [];
        var sounds = new List<string>();
        foreach (var line in now.Log.TakeLast(now.LogCount - before.LogCount))
            if (Of(line.Kind) is { } sound) sounds.Add(sound);
        if (now.RidingFrom >= 0 && now.Actor >= 0)
        {
            int at = now.Seats[now.Actor].Position;
            if (now.RidingFrom != before.RidingFrom || now.Actor != before.Actor || at != before.Seats[now.Actor].Position)
                sounds.Add(TkBoard.IsBoatTrip(now.RidingFrom, at) ? "boat" : "hooves");
        }
        if (now.Phase == TkPhase.GameOver && before.Phase != TkPhase.GameOver)
            sounds.Add(now.MySeat < 0 || now.Winners.Contains(now.MySeat) ? "win" : "lose");
        else if (now is { MyMove: true, Phase: TkPhase.Roll } && !(before is { MyMove: true, Phase: TkPhase.Roll }))
            sounds.Add("turn");
        else if (now is { MyMove: true, Phase: TkPhase.Trade } && before.Phase != TkPhase.Trade)
            sounds.Add("turn");
        return sounds.Distinct().TakeLast(3).ToList();
    }

    static string? Of(TkLogKind kind) => kind switch
    {
        TkLogKind.Rolled => "dice",
        TkLogKind.Bought or TkLogKind.TookOver or TkLogKind.Traded => "gong",
        TkLogKind.Upgraded or TkLogKind.Constructed => "build",
        TkLogKind.Toll or TkLogKind.Levy or TkLogKind.Bail or TkLogKind.Paid or TkLogKind.Received or TkLogKind.Audience
            or TkLogKind.Mortgaged or TkLogKind.Redeemed or TkLogKind.SoldUpgrade => "coins",
        TkLogKind.DrewCard or TkLogKind.PlayedCard or TkLogKind.MusicCard or TkLogKind.TradeOffered => "card",
        TkLogKind.Event => "event",
        TkLogKind.ToDungeon or TkLogKind.Bankrupt or TkLogKind.Resigned => "gate",
        _ => null, // the salary and the market come every turn: too much of it
    };
}
