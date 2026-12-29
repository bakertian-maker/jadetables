namespace GameWeb.Games.Rooms;

/// <summary>
/// First-game tips at a table: which ones this browser has already shown, by name. (The mahjong tables share theirs
/// between four games: see <see cref="Mahjong.MjGuide"/>.)
/// </summary>
public sealed class SeenTips
{
    const string OffMark = "off";

    readonly HashSet<string> _seen = [];

    public bool Off { get; private set; }

    /// <summary>What the browser keeps: "off", or the names of the tips already shown.</summary>
    public string Saved => Off ? OffMark : string.Join(',', _seen.Order(StringComparer.Ordinal));

    public void Load(string? saved)
    {
        Off = saved == OffMark;
        _seen.Clear();
        if (!Off && saved is not null) _seen.UnionWith(saved.Split(',', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>The first of the tips that fit the moment (most urgent first) that is still new.</summary>
    public GameTip? Next(IEnumerable<GameTip> fitting) => Off ? null : fitting.FirstOrDefault(t => !_seen.Contains(t.Name));

    public void MarkSeen(GameTip tip) => _seen.Add(tip.Name);

    public void TurnOff() => Off = true;

    /// <summary>All tips again, from the start.</summary>
    public void Restart()
    {
        Off = false;
        _seen.Clear();
    }
}

/// <param name="Name">Short and fixed: the browser remembers it.</param>
/// <param name="Text">In the player's language.</param>
public sealed record GameTip(string Name, string Text);
