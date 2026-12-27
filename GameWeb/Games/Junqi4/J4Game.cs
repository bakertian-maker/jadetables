using GameWeb.Games.Junqi;

namespace GameWeb.Games.Junqi4;

public enum J4Phase { Setup, Play, Over }

public enum J4End { None, TeamDefeated, Resigned, NoBattleDraw, MoveLimitDraw }

public sealed class J4Piece(int id, int seat, JqType type)
{
    public int Id { get; } = id;
    public int Seat { get; } = seat;
    public JqType Type { get; internal set; } = type;
    public int StartCell { get; internal set; } = -1;
    public bool HasMoved { get; internal set; }
    public bool Alive { get; internal set; } = true;
}

public readonly record struct J4Move(int From, int To);

/// <summary>One move as everyone saw it (no piece types). <paramref name="Eliminated"/>: a seat knocked out by it, or −1.</summary>
public sealed record J4Played(int Seat, int From, int To, int AttackerId, int DefenderId, JqOutcome Outcome, int Eliminated);

/// <summary>
/// Four-player hidden Junqi (四国军棋) with the server as referee. Two teams, partners opposite. Each
/// player arranges 25 pieces in their arm, then the four take turns (South, East, North, West). Pieces
/// are hidden from everyone else, partners included; battles are judged as in two-player Junqi. A
/// player whose flag is captured, or who can't move, is out and their pieces leave the board; a team
/// wins when both opponents are out. Purely logical: no timers, no I/O.
/// </summary>
public sealed class J4Game
{
    public const int NoBattleLimit = 160;
    public const int MoveLimit = 2000;

    readonly J4Piece?[] _board = new J4Piece?[J4Board.Cells];
    readonly List<J4Piece> _pieces = [];
    readonly List<J4Played> _history = [];

    public J4Game(Random? rng = null)
    {
        var random = rng ?? Random.Shared;
        for (int seat = 0; seat < J4Board.Seats; seat++)
        {
            var layout = J4Layouts.Random(seat, random);
            var cells = J4Board.SetupCells(seat);
            for (int i = 0; i < cells.Count; i++)
            {
                var p = new J4Piece(_pieces.Count, seat, layout[i]) { StartCell = cells[i] };
                _pieces.Add(p);
                _board[cells[i]] = p;
            }
        }
    }

    public J4Phase Phase { get; private set; } = J4Phase.Setup;
    public int ToMove { get; private set; }
    public bool[] Ready { get; } = new bool[4];
    public bool[] Out { get; } = new bool[4];
    /// <summary>A seat's flag is shown to everyone once its marshal is lost.</summary>
    public bool[] FlagShown { get; } = new bool[4];
    public int? WinnerTeam { get; private set; }
    public J4End End { get; private set; }
    public bool IsOver => Phase == J4Phase.Over;
    public IReadOnlyList<J4Played> History => _history;
    public int MovesSinceBattle { get; private set; }
    public int Version { get; private set; }
    /// <summary>Seats in the order they were knocked out.</summary>
    public List<int> OutOrder { get; } = [];

    public J4Piece? At(int cell) => _board[cell];
    public IReadOnlyList<J4Piece> Pieces => _pieces;
    public J4Piece Piece(int id) => _pieces[id];

    internal void PlaceForTest(IEnumerable<(int Cell, int Seat, JqType Type)> pieces, int toMove = 0)
    {
        Array.Clear(_board);
        _pieces.Clear();
        foreach (var (cell, seat, type) in pieces)
        {
            var p = new J4Piece(_pieces.Count, seat, type) { StartCell = cell };
            _pieces.Add(p);
            _board[cell] = p;
        }
        for (int s = 0; s < 4; s++) Ready[s] = true;
        Phase = J4Phase.Play;
        ToMove = toMove;
    }

    // ---------- Setup ----------

    public bool Swap(int seat, int a, int b)
    {
        if (Phase != J4Phase.Setup || Ready[seat] || a == b) return false;
        if (_board[a] is not { } pa || _board[b] is not { } pb || pa.Seat != seat || pb.Seat != seat) return false;
        if (!J4Board.CanStartAt(pa.Type, b) || !J4Board.CanStartAt(pb.Type, a)) return false;
        (_board[a], _board[b]) = (pb, pa);
        pa.StartCell = b;
        pb.StartCell = a;
        Version++;
        return true;
    }

    public bool Arrange(int seat, IReadOnlyList<JqType> layout)
    {
        if (Phase != J4Phase.Setup || Ready[seat] || !J4Layouts.IsValid(seat, layout)) return false;
        var cells = J4Board.SetupCells(seat);
        var mine = _pieces.Where(p => p.Seat == seat).ToList();
        for (int i = 0; i < cells.Count; i++)
        {
            mine[i].Type = layout[i];
            mine[i].StartCell = cells[i];
            _board[cells[i]] = mine[i];
        }
        Version++;
        return true;
    }

    public bool SetReady(int seat)
    {
        if (Phase != J4Phase.Setup || Ready[seat]) return false;
        Ready[seat] = true;
        if (Ready.All(r => r)) Phase = J4Phase.Play;
        Version++;
        return true;
    }

    // ---------- Moves ----------

    /// <summary>Where the piece on this cell may go: empty posts, and enemy (not partner) pieces outside camps.</summary>
    public List<int> Destinations(int from)
    {
        var result = new List<int>();
        if (_board[from] is not { } p || !JqBoard.CanMove(p.Type) || J4Board.IsHq(from)) return result;
        void Consider(int to)
        {
            if (result.Contains(to)) return;
            var q = _board[to];
            if (q is null || (J4Board.AreEnemies(q.Seat, p.Seat) && !J4Board.IsCamp(to))) result.Add(to);
        }
        foreach (var n in J4Board.Roads(from)) Consider(n);
        if (!J4Board.IsRail(from)) return result;
        if (p.Type == JqType.Engineer)
        {
            var seen = new HashSet<int> { from };
            var queue = new Queue<int>([from]);
            while (queue.Count > 0)
            {
                int c = queue.Dequeue();
                foreach (var n in J4Board.Rails(c))
                {
                    if (!seen.Add(n)) continue;
                    Consider(n);
                    if (_board[n] is null) queue.Enqueue(n);
                }
            }
        }
        else
        {
            foreach (var (line, pos) in J4Board.LinesThrough(from))
            {
                var (cells, cyclic) = J4Board.Lines[line];
                foreach (var dir in new[] { 1, -1 })
                {
                    int i = pos;
                    while (true)
                    {
                        i += dir;
                        if (cyclic) i = (i + cells.Length) % cells.Length;
                        else if (i < 0 || i >= cells.Length) break;
                        if (i == pos) break;
                        int n = cells[i];
                        Consider(n);
                        if (_board[n] is not null) break;
                    }
                }
            }
        }
        return result;
    }

    public IEnumerable<J4Move> LegalMoves(int seat)
    {
        if (Phase != J4Phase.Play || seat != ToMove) yield break;
        foreach (var c in J4Board.AllPosts)
            if (_board[c] is { } p && p.Seat == seat)
                foreach (var to in Destinations(c)) yield return new J4Move(c, to);
    }

    public bool HasLegalMove(int seat)
    {
        foreach (var c in J4Board.AllPosts)
            if (_board[c] is { } p && p.Seat == seat && Destinations(c).Count > 0) return true;
        return false;
    }

    public bool Move(int seat, J4Move m)
    {
        if (Phase != J4Phase.Play || seat != ToMove) return false;
        if (!J4Board.IsPost(m.From) || _board[m.From] is not { } p || p.Seat != seat) return false;
        if (!Destinations(m.From).Contains(m.To)) return false;
        var target = _board[m.To];
        var outcome = target is null ? JqOutcome.None : JqGame.Battle(p.Type, target.Type);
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
        int eliminated = outcome == JqOutcome.FlagCaptured ? target!.Seat : -1;
        if (eliminated >= 0) Eliminate(eliminated);
        _history.Add(new J4Played(seat, m.From, m.To, p.Id, target?.Id ?? -1, outcome, eliminated));
        MovesSinceBattle = outcome == JqOutcome.None ? MovesSinceBattle + 1 : 0;
        Version++;
        if (CheckTeamDefeated()) return true;
        AdvanceTurn(seat);
        if (Phase == J4Phase.Play)
        {
            if (MovesSinceBattle >= NoBattleLimit) Finish(null, J4End.NoBattleDraw);
            else if (_history.Count >= MoveLimit) Finish(null, J4End.MoveLimitDraw);
        }
        return true;
    }

    /// <summary>Passes the turn to the next seat still in; a seat with no move is knocked out on the way.</summary>
    void AdvanceTurn(int from)
    {
        int s = from;
        for (int k = 0; k < 8; k++)
        {
            s = (s + 1) % 4;
            if (Out[s]) continue;
            if (HasLegalMove(s)) { ToMove = s; return; }
            Eliminate(s);
            if (CheckTeamDefeated()) return;
        }
    }

    void Eliminate(int seat)
    {
        if (Out[seat]) return;
        Out[seat] = true;
        OutOrder.Add(seat);
        foreach (var p in _pieces.Where(p => p.Seat == seat && p.Alive)) Remove(p);
    }

    bool CheckTeamDefeated()
    {
        for (int team = 0; team < 2; team++)
            if (Out[team] && Out[team + 2])
            {
                Finish(1 - team, J4End.TeamDefeated);
                return true;
            }
        return false;
    }

    void Remove(J4Piece p)
    {
        p.Alive = false;
        int at = Array.IndexOf(_board, p);
        if (at >= 0) _board[at] = null;
        if (p.Type == JqType.Marshal) FlagShown[p.Seat] = true;
    }

    /// <summary>A player gives up: they are out (their pieces leave the board).</summary>
    public bool Resign(int seat)
    {
        if (IsOver || Out[seat]) return false;
        if (Phase == J4Phase.Setup) { Finish(1 - J4Board.TeamOf(seat), J4End.Resigned); return true; }
        Eliminate(seat);
        Version++;
        if (CheckTeamDefeated()) { End = J4End.Resigned; return true; }
        if (ToMove == seat) AdvanceTurn(seat);
        return true;
    }

    void Finish(int? winnerTeam, J4End end)
    {
        WinnerTeam = winnerTeam;
        End = end;
        Phase = J4Phase.Over;
        Version++;
    }

    public int FlagCell(int seat) => J4Board.AllPosts.FirstOrDefault(c => _board[c] is { Type: JqType.Flag } p && p.Seat == seat, -1);

    public IEnumerable<JqType> Lost(int seat) => _pieces.Where(p => p.Seat == seat && !p.Alive).Select(p => p.Type);

    public string MovesText() => string.Join(' ', _history.Select(h => $"{h.From}-{h.To}"));
}
