namespace GameWeb.Games.Xiangqi.Classics;

/// <summary>
/// Which classics this browser has beaten (or held to a draw where a draw is the goal) against the computer.
/// Kept in the browser as "seven-stars:d,wild-horse:w".
/// </summary>
public sealed class XqClassicProgress
{
    /// <summary>The browser setting it is kept in.</summary>
    public const string PrefKey = "xqc.done";

    readonly SortedDictionary<string, char> _done = new(StringComparer.Ordinal);

    public int Count => _done.Count;
    public bool IsDone(string key) => _done.ContainsKey(key);
    public bool IsWon(string key) => _done.TryGetValue(key, out var how) && how == 'w';

    /// <summary>Records a finished game played as Red. False when it changes nothing.</summary>
    public bool Record(XqClassic classic, XqResult result)
    {
        char how;
        if (result == XqResult.RedWins) how = 'w';
        else if (result == XqResult.Draw && classic.Goal == XqClassicGoal.Draw) how = 'd';
        else return false;
        if (_done.TryGetValue(classic.Key, out var before) && (before == how || before == 'w')) return false;
        _done[classic.Key] = how;
        return true;
    }

    public override string ToString() => string.Join(',', _done.Select(d => $"{d.Key}:{d.Value}"));

    /// <summary>Reads what <see cref="ToString"/> wrote; anything unknown or damaged is skipped.</summary>
    public static XqClassicProgress Parse(string? text)
    {
        var progress = new XqClassicProgress();
        foreach (var item in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (item.Split(':') is [var key, "w" or "d"] && XqClassics.Find(key) is not null) progress._done[key] = item[^1];
        return progress;
    }
}
