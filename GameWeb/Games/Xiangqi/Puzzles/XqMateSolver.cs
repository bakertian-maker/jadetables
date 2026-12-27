namespace GameWeb.Games.Xiangqi.Puzzles;

/// <summary>
/// Proves checkmates in which every move of the attacker gives check (连将杀). Looks at every checking move and
/// every reply, so its answers are exact, not an engine's opinion. Used to make and test the puzzles;
/// the site itself only looks up the stored solutions.
/// </summary>
public sealed class XqMateSolver
{
    readonly Dictionary<(ulong Hash, int Moves), bool> _known = [];

    /// <summary>True if the side to move can force checkmate within this many of its own moves, checking every time.</summary>
    public bool Mates(XqPosition pos, int moves)
    {
        if (moves <= 0) return false;
        var key = (XqZobrist.Hash(pos), moves);
        if (_known.TryGetValue(key, out var known)) return known;
        bool found = false;
        foreach (var m in pos.LegalMoves())
        {
            var undo = pos.Make(m);
            found = Refutes(pos, moves);
            pos.Unmake(m, undo);
            if (found) break;
        }
        return _known[key] = found;
    }

    /// <summary>After the attacker's move: is it check, and does every reply still lose within the moves left?</summary>
    bool Refutes(XqPosition pos, int moves)
    {
        if (!pos.InCheck(pos.SideToMove)) return false;
        var replies = pos.LegalMoves();
        if (replies.Count == 0) return true;
        if (moves == 1) return false;
        foreach (var reply in replies)
        {
            var undo = pos.Make(reply);
            bool mates = Mates(pos, moves - 1);
            pos.Unmake(reply, undo);
            if (!mates) return false;
        }
        return true;
    }

    /// <summary>The fewest moves the side to move needs, or 0 if there is no such checkmate within <paramref name="max"/>.</summary>
    public int Distance(XqPosition pos, int max)
    {
        for (int n = 1; n <= max; n++)
            if (Mates(pos, n)) return n;
        return 0;
    }

    /// <summary>Every move that forces checkmate within this many moves.</summary>
    public List<XqMove> WinningMoves(XqPosition pos, int moves)
    {
        var winning = new List<XqMove>();
        foreach (var m in pos.LegalMoves())
        {
            var undo = pos.Make(m);
            if (Refutes(pos, moves)) winning.Add(m);
            pos.Unmake(m, undo);
        }
        return winning;
    }

    /// <summary>
    /// Can the side to move win right now, even without giving check? A side with no legal move loses in Xiangqi
    /// (困毙), so a quiet move can end the game too, which would be a second answer to the puzzle.
    /// </summary>
    static bool WinsAtOnce(XqPosition pos)
    {
        foreach (var m in pos.LegalMoves())
        {
            var undo = pos.Make(m);
            bool wins = pos.LegalMoves().Count == 0;
            pos.Unmake(m, undo);
            if (wins) return true;
        }
        return false;
    }

    /// <summary>
    /// The solution as a line of moves, the defender always holding out as long as possible. Null if there is no
    /// checkmate in exactly <paramref name="moves"/>, or if at any point before the last move there is more than one
    /// way to do it: a puzzle needs one right answer. (Several ways to finish on the last move are fine.)
    /// </summary>
    public List<XqMove>? UniqueLine(XqPosition start, int moves)
    {
        var pos = start.Clone();
        if (Distance(pos, moves) != moves) return null;
        var line = new List<XqMove>();
        for (int left = moves; ; left--)
        {
            var winning = WinningMoves(pos, left);
            if (winning.Count == 0 || (left > 1 && winning.Count > 1)) return null;
            if (left > 1 && WinsAtOnce(pos)) return null;
            line.Add(winning[0]);
            pos.Make(winning[0]);
            var replies = pos.LegalMoves();
            if (replies.Count == 0) return line;
            // The longest defence; between equals, a capture looks the most natural.
            XqMove best = default;
            int bestScore = -1;
            foreach (var reply in replies)
            {
                bool captures = pos[reply.To] != 0;
                var undo = pos.Make(reply);
                int score = Distance(pos, left - 1) * 2 + (captures ? 1 : 0);
                pos.Unmake(reply, undo);
                if (score > bestScore) (best, bestScore) = (reply, score);
            }
            line.Add(best);
            pos.Make(best);
        }
    }
}
