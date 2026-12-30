namespace GameWeb.Games.Go;

public enum GoSide { Black, White }

public enum GoPhase { Playing, Scoring, Over }

public enum GoEnd { None, Score, Resigned }

public sealed class GoSettings
{
    /// <summary>9, 13 or 19.</summary>
    public int Size { get; init; } = 19;
    /// <summary>Points given to White. With handicap stones this is usually 0.5.</summary>
    public double Komi { get; init; } = 7.5;
    /// <summary>Black stones placed before play; then White moves first. 0 or 2–9.</summary>
    public int Handicap { get; init; }

    public static readonly int[] Sizes = [9, 13, 19];
    public static int MaxHandicap(int size) => size == 9 ? 5 : 9;
}

/// <summary>The score under area (Chinese) counting: stones on the board plus surrounded points.</summary>
public sealed class GoScore
{
    public int BlackStones { get; init; }
    public int BlackTerritory { get; init; }
    public int WhiteStones { get; init; }
    public int WhiteTerritory { get; init; }
    public double Komi { get; init; }
    public int BlackArea => BlackStones + BlackTerritory;
    public double WhiteArea => WhiteStones + WhiteTerritory + Komi;
    /// <summary>Black's lead (negative: White leads).</summary>
    public double Margin => BlackArea - WhiteArea;
    public GoSide Winner => Margin > 0 ? GoSide.Black : GoSide.White;
    /// <summary>By point (row * size + col): 0 neutral, 1 Black's area, 2 White's area.</summary>
    public byte[] Owner { get; init; } = [];
}

/// <summary>
/// One game of Go (圍棋) under Chinese rules: area counting, positional superko (a move may never
/// recreate an earlier whole-board position), no suicide. Two passes in a row end play; the
/// players then agree which stones are dead, and the game is counted. No timers or I/O.
/// Points are numbered row * Size + col from the top left; -1 is a pass.
/// </summary>
public sealed class GoGame
{
    public const int PassMove = -1;

    GoBoard _board;
    readonly List<int> _history = [];
    readonly HashSet<ulong> _seen = [];
    readonly HashSet<int> _dead = [];
    readonly bool[] _accepted = new bool[2];
    int _passes;

    public GoGame(GoSettings? settings = null)
    {
        Settings = settings ?? new GoSettings();
        if (!GoSettings.Sizes.Contains(Settings.Size)) throw new ArgumentException("size");
        Size = Settings.Size;
        _board = new GoBoard(Size);
        int h = Math.Clamp(Settings.Handicap, 0, GoSettings.MaxHandicap(Size));
        if (h >= 2)
        {
            foreach (var p in HandicapPoints(Size, h)) _board.Play(_board.Point(p / Size, p % Size), GoBoard.Black);
            Handicap = h;
            _board.ToMove = GoBoard.White;
        }
        else _board.ToMove = GoBoard.Black;
        _seen.Add(_board.Hash);
    }

    /// <summary>A copy to think about, exactly as things stand (the moves alone don't say when play went on after counting).</summary>
    public GoGame Clone()
    {
        var copy = new GoGame(Settings)
        {
            _board = _board.Clone(), _passes = _passes, Phase = Phase, Version = Version,
            End = End, Winner = Winner, Resigned = Resigned, FinalScore = FinalScore,
        };
        copy._history.AddRange(_history);
        copy._seen.UnionWith(_seen);
        copy._dead.UnionWith(_dead);
        _accepted.CopyTo(copy._accepted, 0);
        return copy;
    }

    public GoSettings Settings { get; }
    public int Size { get; }
    public int Points => Size * Size;
    public int Handicap { get; }
    public double Komi => Settings.Komi;
    public GoPhase Phase { get; private set; }
    public bool IsOver => Phase == GoPhase.Over;
    public GoEnd End { get; private set; }
    public GoSide? Winner { get; private set; }
    public GoSide? Resigned { get; private set; }
    public GoSide ToMove => _board.ToMove == GoBoard.Black ? GoSide.Black : GoSide.White;
    public IReadOnlyList<int> History => _history;
    /// <summary>The last stone played, or null at the start or after a pass.</summary>
    public int? LastMove => _history.Count > 0 && _history[^1] >= 0 ? _history[^1] : null;
    /// <summary>The other player has just passed (not so once play goes on after counting).</summary>
    public bool LastWasPass => _passes > 0;
    public int ConsecutivePasses => _passes;
    /// <summary>How many stones the last move took off the board.</summary>
    public int LastCaptured => LastMove is null ? 0 : _board.LastCaptureCount;
    /// <summary>Changes on every move or change while counting.</summary>
    public int Version { get; private set; }
    /// <summary>Stones each side has captured (Black, White).</summary>
    public int Captures(GoSide side) => _board.Prisoners[Stone(side)];
    /// <summary>Above this many moves play stops and the game is counted, so a game always ends.</summary>
    public int MoveLimit => Points * 3;

    public IReadOnlySet<int> Dead => _dead;
    public bool HasAccepted(GoSide side) => _accepted[(int)side];
    /// <summary>The final score (when the game ended by counting).</summary>
    public GoScore? FinalScore { get; private set; }

    public static byte Stone(GoSide side) => side == GoSide.Black ? GoBoard.Black : GoBoard.White;
    public static GoSide Other(GoSide side) => side == GoSide.Black ? GoSide.White : GoSide.Black;

    /// <summary>0 empty, 1 Black, 2 White.</summary>
    public byte At(int point) => _board.C[Inner(point)];
    public byte[] BoardCopy()
    {
        var b = new byte[Points];
        for (int i = 0; i < b.Length; i++) b[i] = At(i);
        return b;
    }

    int Inner(int point) => _board.Point(point / Size, point % Size);
    int Outer(int p) => _board.Row(p) * Size + _board.Col(p);

    /// <summary>A copy of the board for the computer to think about.</summary>
    public GoBoard BoardClone() => _board.Clone();
    /// <summary>Board positions seen so far (for superko in the computer's root moves).</summary>
    public bool WouldRepeat(GoBoard after) => _seen.Contains(after.Hash);
    public int InnerPoint(int point) => Inner(point);
    public int OuterPoint(int p) => Outer(p);

    public bool IsLegal(GoSide side, int point)
    {
        if (Phase != GoPhase.Playing || side != ToMove || point < 0 || point >= Points) return false;
        int p = Inner(point);
        if (!_board.IsLegal(p, Stone(side))) return false;
        var copy = _board.Clone();
        copy.Play(p);
        return !_seen.Contains(copy.Hash);
    }

    public bool Play(GoSide side, int point)
    {
        if (!IsLegal(side, point)) return false;
        _board.Play(Inner(point));
        _seen.Add(_board.Hash);
        _history.Add(point);
        _passes = 0;
        Version++;
        if (_history.Count >= MoveLimit) StartScoring();
        return true;
    }

    public bool Pass(GoSide side)
    {
        if (Phase != GoPhase.Playing || side != ToMove) return false;
        _board.Pass();
        _history.Add(PassMove);
        _passes++;
        Version++;
        if (_passes >= 2 || _history.Count >= MoveLimit) StartScoring();
        return true;
    }

    public bool Resign(GoSide side)
    {
        if (IsOver) return false;
        Resigned = side;
        Winner = Other(side);
        End = GoEnd.Resigned;
        Phase = GoPhase.Over;
        Version++;
        return true;
    }

    void StartScoring()
    {
        Phase = GoPhase.Scoring;
        _dead.Clear();
        _accepted[0] = _accepted[1] = false;
    }

    /// <summary>Sets the dead stones (the computer's estimate when counting starts). Clears agreement.</summary>
    public void SetDead(IEnumerable<int> points)
    {
        if (Phase != GoPhase.Scoring) return;
        _dead.Clear();
        foreach (var p in points) if (p >= 0 && p < Points && At(p) != 0) _dead.Add(p);
        _accepted[0] = _accepted[1] = false;
        Version++;
    }

    /// <summary>While counting: marks the chain at this point dead, or alive again. Both players must then agree again.</summary>
    public bool ToggleDead(GoSide side, int point)
    {
        if (Phase != GoPhase.Scoring || point < 0 || point >= Points || At(point) == 0) return false;
        bool makeDead = !_dead.Contains(point);
        foreach (var q in ChainOf(point))
            if (makeDead) _dead.Add(q); else _dead.Remove(q);
        _accepted[0] = _accepted[1] = false;
        Version++;
        return true;
    }

    /// <summary>The stones of the chain at this point.</summary>
    public List<int> ChainOf(int point)
    {
        var list = new List<int>();
        int p = Inner(point), s = p;
        if (_board.C[p] is not (GoBoard.Black or GoBoard.White)) return list;
        do { list.Add(Outer(s)); s = _board.NextInChain(s); } while (s != p);
        return list;
    }

    /// <summary>Agrees to the dead stones as marked. When both have agreed the game is counted.</summary>
    public bool Accept(GoSide side)
    {
        if (Phase != GoPhase.Scoring || _accepted[(int)side]) return false;
        _accepted[(int)side] = true;
        Version++;
        if (_accepted[0] && _accepted[1]) Finish();
        return true;
    }

    /// <summary>Counts now with the stones as marked (both agreed, or the room settled it).</summary>
    public void Finish()
    {
        if (Phase != GoPhase.Scoring) return;
        FinalScore = Score();
        Winner = FinalScore.Winner;
        End = GoEnd.Score;
        Phase = GoPhase.Over;
        Version++;
    }

    /// <summary>Disagreeing about dead stones: go back to playing. The player who passed first moves.</summary>
    public bool Resume(GoSide side)
    {
        if (Phase != GoPhase.Scoring || _history.Count >= MoveLimit) return false;
        Phase = GoPhase.Playing;
        _passes = 0;
        _dead.Clear();
        _accepted[0] = _accepted[1] = false;
        // Two passes left the turn with the first passer; let the player who asked go second.
        if (ToMove == side) _board.Pass();
        Version++;
        return true;
    }

    /// <summary>The count with the stones currently marked dead taken off.</summary>
    public GoScore Score() => Score(_dead);

    public GoScore Score(IReadOnlySet<int> dead)
    {
        var owner = new byte[Points];
        var color = BoardCopy();
        foreach (var d in dead) color[d] = 0;
        int bs = 0, ws = 0, bt = 0, wt = 0;
        for (int i = 0; i < Points; i++)
        {
            if (color[i] == 1) { bs++; owner[i] = 1; }
            else if (color[i] == 2) { ws++; owner[i] = 2; }
        }
        var seen = new bool[Points];
        var stack = new Stack<int>();
        var region = new List<int>();
        for (int i = 0; i < Points; i++)
        {
            if (color[i] != 0 || seen[i]) continue;
            region.Clear();
            bool touchB = false, touchW = false;
            stack.Push(i);
            seen[i] = true;
            while (stack.Count > 0)
            {
                int p = stack.Pop();
                region.Add(p);
                foreach (var q in Neighbours(p))
                {
                    if (color[q] == 1) touchB = true;
                    else if (color[q] == 2) touchW = true;
                    else if (!seen[q]) { seen[q] = true; stack.Push(q); }
                }
            }
            byte who = touchB && !touchW ? (byte)1 : touchW && !touchB ? (byte)2 : (byte)0;
            foreach (var p in region) owner[p] = who;
            if (who == 1) bt += region.Count; else if (who == 2) wt += region.Count;
        }
        return new GoScore { BlackStones = bs, WhiteStones = ws, BlackTerritory = bt, WhiteTerritory = wt, Komi = Komi, Owner = owner };
    }

    public IEnumerable<int> Neighbours(int p)
    {
        int r = p / Size, c = p % Size;
        if (r > 0) yield return p - Size;
        if (r < Size - 1) yield return p + Size;
        if (c > 0) yield return p - 1;
        if (c < Size - 1) yield return p + 1;
    }

    /// <summary>The star points (hoshi) to mark on the board.</summary>
    public static IReadOnlyList<int> StarPoints(int size)
    {
        int lo = size == 9 ? 2 : 3, hi = size - 1 - lo, mid = size / 2;
        var list = new List<int> { lo * size + lo, lo * size + hi, hi * size + lo, hi * size + hi, mid * size + mid };
        if (size == 19) list.AddRange([lo * size + mid, mid * size + lo, mid * size + hi, hi * size + mid]);
        return list;
    }

    /// <summary>The usual fixed handicap points, in order of placement.</summary>
    public static IReadOnlyList<int> HandicapPoints(int size, int stones)
    {
        int lo = size == 9 ? 2 : 3, hi = size - 1 - lo, mid = size / 2;
        int P(int r, int c) => r * size + c;
        int tr = P(lo, hi), bl = P(hi, lo), br = P(hi, hi), tl = P(lo, lo), center = P(mid, mid);
        int ml = P(mid, lo), mr = P(mid, hi), tm = P(lo, mid), bm = P(hi, mid);
        return stones switch
        {
            2 => [tr, bl],
            3 => [tr, bl, br],
            4 => [tr, bl, br, tl],
            5 => [tr, bl, br, tl, center],
            6 => [tr, bl, br, tl, ml, mr],
            7 => [tr, bl, br, tl, ml, mr, center],
            8 => [tr, bl, br, tl, ml, mr, tm, bm],
            9 => [tr, bl, br, tl, ml, mr, tm, bm, center],
            _ => [],
        };
    }

    /// <summary>Column letters skip I, as on real boards: A–T on 19×19.</summary>
    public static string ColumnLetter(int col) => ((char)('A' + col + (col >= 8 ? 1 : 0))).ToString();

    /// <summary>"D4" style, rows counted from the bottom; "pass" for a pass.</summary>
    public string Name(int point) => point < 0 ? "pass" : $"{ColumnLetter(point % Size)}{Size - point / Size}";

    public static int Parse(string name, int size)
    {
        if (name.Equals("pass", StringComparison.OrdinalIgnoreCase)) return PassMove;
        char ch = char.ToUpperInvariant(name[0]);
        int col = ch - 'A' - (ch > 'I' ? 1 : 0);
        return (size - int.Parse(name[1..])) * size + col;
    }

    /// <summary>The moves as text for the archive: "D4 Q16 pass …".</summary>
    public string MovesText() => string.Join(' ', _history.Select(Name));

    /// <summary>Test hook: plays these moves in turn, e.g. "D4 Q16 pass".</summary>
    internal void PlayForTest(string moves)
    {
        foreach (var m in moves.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int p = Parse(m, Size);
            bool ok = p < 0 ? Pass(ToMove) : Play(ToMove, p);
            if (!ok) throw new InvalidOperationException($"illegal {m}");
        }
    }
}
