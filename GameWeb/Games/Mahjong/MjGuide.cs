namespace GameWeb.Games.Mahjong;

public enum MjRules { HongKong, Taiwanese, Sichuan, Riichi }

/// <summary>The tips of the first-game guide, most urgent first: a claim lasts ten seconds, the goal of the game can wait.</summary>
public enum MjTip { Win, Riichi, Claim, Missing, Goal, Discard, Kong, MinFaan, Flowers, Ready, Furiten, BloodBattle }

/// <summary>
/// The first-game guide at the four mahjong tables: which tip fits the moment, and which ones this browser has
/// already shown. Tips that say the same in every game are shown once for all four.
/// </summary>
public sealed class MjGuide(MjRules rules)
{
    const string OffMark = "off";

    readonly HashSet<string> _seen = [];

    public bool Off { get; private set; }

    /// <summary>What the browser keeps: "off", or the names of the tips already shown.</summary>
    public string Saved => Off ? OffMark : string.Join(',', _seen.Order());

    public void Load(string? saved)
    {
        Off = saved == OffMark;
        _seen.Clear();
        if (!Off && saved is not null) _seen.UnionWith(saved.Split(',', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>The tip to show, if any of those that fit the moment is still new.</summary>
    public MjTip? Next(IEnumerable<MjTip> fitting)
    {
        if (Off) return null;
        var open = fitting.Where(t => !_seen.Contains(Name(t))).ToList();
        return open.Count > 0 ? open.Min() : null;
    }

    public void MarkSeen(MjTip tip) => _seen.Add(Name(tip));

    public void TurnOff() => Off = true;

    /// <summary>All tips again, from the start.</summary>
    public void Restart()
    {
        Off = false;
        _seen.Clear();
    }

    string Name(MjTip tip) => tip is MjTip.Goal or MjTip.Claim or MjTip.Ready ? $"{rules}-{tip}" : tip.ToString();
}
