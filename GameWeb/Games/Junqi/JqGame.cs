namespace GameWeb.Games.Junqi;

public enum JqPhase { Setup, Play, Over }

public enum JqEnd { None, FlagCaptured, NoMoves, Resigned, NoBattleDraw, MoveLimitDraw }

public enum JqOutcome { None, AttackerWins, DefenderWins, BothRemoved, FlagCaptured }

public sealed class JqPiece(int id, JqSide side, JqType type)
{
    public int Id { get; } = id;
    public JqSide Side { get; } = side;
    public JqType Type { get; internal set; } = type;
    /// <summary>The post it set up on; public, since everyone sees where the hidden pieces stand.</summary>
    public int StartCell { get; internal set; } = -1;
    public bool HasMoved { get; internal set; }
    public bool Alive { get; internal set; } = true;
}

public readonly record struct JqMove(int From, int To);

/// <summary>
/// One move as everyone saw it. Piece types are not part of it: a player knows only their own types,
/// and works out the rest from who survived.
/// </summary>
public sealed record JqPlayed(JqSide Side, int From, int To, int AttackerId, int DefenderId, JqOutcome Outcome);

/// <summary>
/// Two-player hidden Junqi (军棋暗棋) with the server as referee. Each side arranges its 25 pieces,
/// then the sides take turns moving one piece. Pieces are hidden from the opponent; when two meet,
/// the referee removes the loser without saying what either piece was. Purely logical: no timers, no I/O.
/// </summary>
public sealed class JqGame
{
    /// <summary>A game is drawn after this many moves in a row with no battle.</summary>
    public const int NoBattleLimit = 80;
    /// <summary>…or after this many moves in all.</summary>
    public const int MoveLimit = 600;

    readonly JqPiece?[] _board = new JqPiece?[JqBoard.Cells];
    readonly List<JqPiece> _pieces = [];
    readonly List<JqPlayed> _history = [];

    public JqGame(Random? rng = null)
    {
        var random = rng ?? Random.Shared;
        foreach (var side in new[] { JqSide.Red, JqSide.Blue })
        {
            var layout = JqLayouts.Random(side, random);
            var cells = JqBoard.SetupCells(side);
            for (int i = 0; i < cells.Count; i++)
            {
                var p = new JqPiece(_pieces.Count, side, layout[i]) { StartCell = cells[i] };
                _pieces.Add(p);
                _board[cells[i]] = p;
            }
        }
    }

    public JqPhase Phase { get; private set; } = JqPhase.Setup;
    public JqSide ToMove { get; private set; } = JqSide.Red;
    public bool[] Ready { get; } = new bool[2];
    public JqSide? Winner { get; private set; }
    public JqEnd End { get; private set; }
    public bool IsOver => Phase == JqPhase.Over;
    public IReadOnlyList<JqPlayed> History => _history;
    public JqPlayed? LastMove => _history.Count > 0 ? _history[^1] : null;
    public int MovesSinceBattle { get; private set; }
    /// <summary>A side's flag is shown to both players once that side's marshal (司令) is lost.</summary>
    public bool[] FlagShown { get; } = new bool[2];
    /// <summary>Changes on every state change (used for timers and hints).</summary>
    public int Version { get; private set; }

    public JqPiece? At(int cell) => _board[cell];
    public IReadOnlyList<JqPiece> Pieces => _pieces;
    public JqPiece Piece(int id) => _pieces[id];

    /// <summary>Test hook: replaces the board with these pieces and starts play.</summary>
    internal void PlaceForTest(IEnumerable<(int Cell, JqSide Side, JqType Type)> pieces, JqSide toMove = JqSide.Red)
    {
        Array.Clear(_board);
        _pieces.Clear();
        foreach (var (cell, side, type) in pieces)
        {
            var p = new JqPiece(_pieces.Count, side, type) { StartCell = cell };
            _pieces.Add(p);
            _board[cell] = p;
        }
        Ready[0] = Ready[1] = true;
        Phase = JqPhase.Play;
        ToMove = toMove;
    }

    // ---------- Setup ----------

    /// <summary>Swaps two of a side's pieces during setup; refused if either would then stand where it may not start.</summary>
    public bool Swap(JqSide side, int a, int b)
    {
        if (Phase != JqPhase.Setup || Ready[(int)side] || a == b) return false;
        if (_board[a] is not { } pa || _board[b] is not { } pb || pa.Side != side || pb.Side != side) return false;
        if (!JqBoard.CanStartAt(pa.Type, side, b) || !JqBoard.CanStartAt(pb.Type, side, a)) return false;
        (_board[a], _board[b]) = (pb, pa);
        pa.StartCell = b;
        pb.StartCell = a;
        Version++;
        return true;
    }

    /// <summary>Replaces a side's whole arrangement (setup cells in <see cref="JqBoard.SetupCells"/> order).</summary>
    public bool Arrange(JqSide side, IReadOnlyList<JqType> layout)
    {
        if (Phase != JqPhase.Setup || Ready[(int)side] || !JqLayouts.IsValid(side, layout)) return false;
        var cells = JqBoard.SetupCells(side);
        var mine = _pieces.Where(p => p.Side == side).ToList();
        for (int i = 0; i < cells.Count; i++)
        {
            mine[i].Type = layout[i];
            mine[i].StartCell = cells[i];
            _board[cells[i]] = mine[i];
        }
        Version++;
        return true;
    }

    public IReadOnlyList<JqType> LayoutOf(JqSide side) => JqBoard.SetupCells(side).Select(c => _board[c]!.Type).ToList();

    public bool SetReady(JqSide side)
    {
        if (Phase != JqPhase.Setup || Ready[(int)side]) return false;
        Ready[(int)side] = true;
        if (Ready[0] && Ready[1]) Phase = JqPhase.Play;
        Version++;
        return true;
    }

    // ---------- Moves ----------

    /// <summary>Where the piece on this cell may go (empty posts and enemy pieces it may attack).</summary>
    public List<int> Destinations(int from)
    {
        var result = new List<int>();
        if (_board[from] is not { } p || !JqBoard.CanMove(p.Type) || JqBoard.IsHq(from)) return result;

        void Consider(int to)
        {
            if (result.Contains(to)) return;
            var q = _board[to];
            if (q is null || (q.Side != p.Side && !JqBoard.IsCamp(to))) result.Add(to);
        }

        foreach (var n in JqBoard.Roads(from)) Consider(n);
        if (!JqBoard.IsRail(from)) return result;

        if (p.Type == JqType.Engineer)
        {
            // Engineers may follow the railways round corners, through empty posts only.
            var seen = new HashSet<int> { from };
            var queue = new Queue<int>([from]);
            while (queue.Count > 0)
            {
                int c = queue.Dequeue();
                foreach (var n in JqBoard.Rails(c))
                {
                    if (!seen.Add(n)) continue;
                    if (_board[n] is null) { Consider(n); queue.Enqueue(n); }
                    else Consider(n);
                }
            }
        }
        else
        {
            // Everyone else travels in a straight line along one railway.
            foreach (var (dr, dc) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
            {
                int c = from;
                while (true)
                {
                    int r = JqBoard.Row(c) + dr, col = JqBoard.Col(c) + dc;
                    if (r is < 0 or >= JqBoard.Rows || col is < 0 or >= JqBoard.Cols) break;
                    int n = JqBoard.Cell(r, col);
                    if (!JqBoard.Rails(c).Contains(n)) break;
                    Consider(n);
                    if (_board[n] is not null) break;
                    c = n;
                }
            }
        }
        return result;
    }

    public IEnumerable<JqMove> LegalMoves(JqSide side)
    {
        if (Phase != JqPhase.Play || side != ToMove) yield break;
        for (int c = 0; c < JqBoard.Cells; c++)
            if (_board[c] is { } p && p.Side == side)
                foreach (var to in Destinations(c)) yield return new JqMove(c, to);
    }

    public bool HasLegalMove(JqSide side)
    {
        for (int c = 0; c < JqBoard.Cells; c++)
            if (_board[c] is { } p && p.Side == side && Destinations(c).Count > 0) return true;
        return false;
    }

    /// <summary>What happens when <paramref name="attacker"/> moves onto <paramref name="defender"/>.</summary>
    public static JqOutcome Battle(JqType attacker, JqType defender)
    {
        if (defender == JqType.Flag) return JqOutcome.FlagCaptured;
        if (attacker == JqType.Bomb || defender == JqType.Bomb) return JqOutcome.BothRemoved;
        if (defender == JqType.Mine) return attacker == JqType.Engineer ? JqOutcome.AttackerWins : JqOutcome.DefenderWins;
        int a = JqBoard.Rank(attacker), d = JqBoard.Rank(defender);
        return a > d ? JqOutcome.AttackerWins : a < d ? JqOutcome.DefenderWins : JqOutcome.BothRemoved;
    }

    /// <summary>Plays a move for the side to move; returns false (and changes nothing) if it is not legal.</summary>
    public bool Move(JqSide side, JqMove m)
    {
        if (Phase != JqPhase.Play || side != ToMove) return false;
        if (m.From is < 0 or >= JqBoard.Cells || _board[m.From] is not { } p || p.Side != side) return false;
        if (!Destinations(m.From).Contains(m.To)) return false;

        var target = _board[m.To];
        var outcome = target is null ? JqOutcome.None : Battle(p.Type, target.Type);
        p.HasMoved = true;
        _board[m.From] = null;
        switch (outcome)
        {
            case JqOutcome.None:
            case JqOutcome.AttackerWins:
            case JqOutcome.FlagCaptured:
                if (target is not null) Remove(target);
                _board[m.To] = p;
                break;
            case JqOutcome.DefenderWins:
                Remove(p);
                break;
            case JqOutcome.BothRemoved:
                Remove(p);
                Remove(target!);
                _board[m.To] = null;
                break;
        }
        _history.Add(new JqPlayed(side, m.From, m.To, p.Id, target?.Id ?? -1, outcome));
        MovesSinceBattle = outcome == JqOutcome.None ? MovesSinceBattle + 1 : 0;
        Version++;

        if (outcome == JqOutcome.FlagCaptured) { Finish(side, JqEnd.FlagCaptured); return true; }
        ToMove = JqBoard.Other(side);
        if (!HasLegalMove(ToMove)) Finish(side, JqEnd.NoMoves);
        else if (MovesSinceBattle >= NoBattleLimit) Finish(null, JqEnd.NoBattleDraw);
        else if (_history.Count >= MoveLimit) Finish(null, JqEnd.MoveLimitDraw);
        return true;
    }

    void Remove(JqPiece p)
    {
        p.Alive = false;
        if (_board.Contains(p)) _board[Array.IndexOf(_board, p)] = null;
        if (p.Type == JqType.Marshal) FlagShown[(int)p.Side] = true;
    }

    public bool Resign(JqSide side)
    {
        if (IsOver) return false;
        Finish(JqBoard.Other(side), JqEnd.Resigned);
        return true;
    }

    void Finish(JqSide? winner, JqEnd end)
    {
        Winner = winner;
        End = end;
        Phase = JqPhase.Over;
        Version++;
    }

    /// <summary>The cell of a side's flag, or -1 if it is gone.</summary>
    public int FlagCell(JqSide side) => Array.FindIndex(_board, p => p is { Type: JqType.Flag } && p.Side == side);

    /// <summary>The pieces a side has lost, as types.</summary>
    public IEnumerable<JqType> Lost(JqSide side) => _pieces.Where(p => p.Side == side && !p.Alive).Select(p => p.Type);

    /// <summary>The moves as text for the archive: "from-to" in board cells, space separated.</summary>
    public string MovesText() => string.Join(' ', _history.Select(h => $"{h.From}-{h.To}"));
}
