namespace GameWeb.Games.Go;

public enum GoLevel { Beginner, Medium, Difficult }

/// <summary>How much work one search may do: whichever runs out first.</summary>
public sealed record GoSearchLimits(int Playouts, TimeSpan Time, int MaxNodes);

public readonly record struct GoDecision(int Move, double WinRate, int Playouts)
{
    public bool IsPass => Move == GoGame.PassMove;
    public bool IsResign => Move == GoBot.ResignMove;
}

/// <summary>
/// The computer player: Monte Carlo tree search. From the position it plays thousands of quick
/// games to the end with simple move choices (capture a chain in atari, save one of its own, never
/// fill its own eyes, avoid big self-ataris, otherwise random), and grows a tree towards the moves
/// that win most often. RAVE (all-moves-as-first) statistics and a few rules of thumb give new moves
/// a sensible first estimate, which makes it much stronger for the same number of games.
/// The work is capped by GoSearchLimits, so the room decides how much CPU a move may use.
/// </summary>
public static class GoBot
{
    public const int ResignMove = -2;

    /// <summary>The work for one move at this level. load (≥ 1) shrinks it when moves are queuing.</summary>
    public static GoSearchLimits Limits(GoLevel level, int size, double load = 1)
    {
        var (playouts, seconds) = level switch
        {
            GoLevel.Beginner => (300, 0.5),
            GoLevel.Medium => (size switch { 9 => 3000, 13 => 2500, _ => 2000 }, 2.0),
            _ => (size switch { 9 => 20000, 13 => 12000, _ => 8000 }, 6.0),
        };
        double scale = Math.Max(0.25, 1 / Math.Max(1, load));
        return new GoSearchLimits((int)(playouts * scale), TimeSpan.FromSeconds(seconds * scale), 250_000);
    }

    public static GoDecision Decide(GoGame g, GoLevel level, GoSearchLimits? limits = null, Random? rng = null)
    {
        limits ??= Limits(level, g.Size);
        rng ??= new Random();
        if (g.Phase != GoPhase.Playing) return new(GoGame.PassMove, 0.5, 0);
        // The opponent passed: if counting now (with the stones that look dead taken off) wins, pass and end the game.
        if (g.LastWasPass)
        {
            var dead = EstimateDead(g, Math.Clamp(limits.Playouts / 10, 100, 400));
            double margin = g.Score(dead).Margin;
            if ((g.ToMove == GoSide.Black) == (margin > 0)) return new(GoGame.PassMove, 1, 0);
        }
        if (level != GoLevel.Beginner && CornerMove(g, rng) is int corner) return new(corner, 0.5, 0);
        var search = new Searcher(g, limits, rng);
        search.Run();
        return search.Choose(level, g);
    }

    /// <summary>The move Difficult would like here, for the hint button (null: pass is best).</summary>
    public static int? Hint(GoGame g, GoSearchLimits limits)
    {
        var d = Decide(g, GoLevel.Medium, limits);
        return d.Move >= 0 ? d.Move : null;
    }

    /// <summary>
    /// On the bigger boards the first stones belong in the corners, which quick random games are poor at
    /// seeing. While a corner is still untouched and nothing is in atari: a star point or one next to it.
    /// </summary>
    static int? CornerMove(GoGame g, Random rng)
    {
        int n = g.Size;
        if (n < 13 || g.History.Count >= n) return null;
        var board = g.BoardClone();
        for (int pt = 0; pt < g.Points; pt++)
            if (g.At(pt) != 0 && board.Liberties(g.InnerPoint(pt), 2) == 1) return null;
        int reach = n == 13 ? 6 : 8;
        var free = new List<(int R, int C)>();
        foreach (bool bottom in new[] { false, true })
            foreach (bool right in new[] { false, true })
            {
                bool empty = true;
                for (int r = 0; r < reach && empty; r++)
                    for (int c = 0; c < reach && empty; c++)
                        if (g.At((bottom ? n - 1 - r : r) * n + (right ? n - 1 - c : c)) != 0) empty = false;
                if (empty) free.Add((bottom ? 1 : 0, right ? 1 : 0));
            }
        if (free.Count == 0) return null;
        var (low, far) = free[rng.Next(free.Count)];
        // Fourth line both ways, or third and fourth.
        var (dr, dc) = rng.Next(4) switch { 0 => (2, 3), 1 => (3, 2), _ => (3, 3) };
        int point = (low == 1 ? n - 1 - dr : dr) * n + (far == 1 ? n - 1 - dc : dc);
        return g.IsLegal(g.ToMove, point) ? point : null;
    }

    // ---------- Ownership and dead stones ----------

    /// <summary>
    /// Plays this many quick games to the end from the position and returns, for every point, how often
    /// Black ended up owning it minus how often White did (−1 … 1).
    /// </summary>
    public static double[] Ownership(GoGame g, int playouts, Random? rng = null)
    {
        rng ??= new Random(12345);
        var root = g.BoardClone();
        var b = root.Clone();
        var own = new double[g.Points];
        var policy = new Playout(rng);
        for (int i = 0; i < playouts; i++)
        {
            b.CopyFrom(root);
            policy.Run(b, 0, -1, null, g.Points * 2);
            for (int pt = 0; pt < g.Points; pt++)
            {
                int p = g.InnerPoint(pt);
                byte c = b.C[p];
                if (c == GoBoard.Empty) c = OwnerOfEmpty(b, p);
                if (c == GoBoard.Black) own[pt]++;
                else if (c == GoBoard.White) own[pt]--;
            }
        }
        for (int pt = 0; pt < own.Length; pt++) own[pt] /= playouts;
        return own;
    }

    static byte OwnerOfEmpty(GoBoard b, int p)
    {
        int black = 0, white = 0;
        foreach (var d in b.Dirs) { if (b.C[p + d] == GoBoard.Black) black++; else if (b.C[p + d] == GoBoard.White) white++; }
        return black > 0 && white == 0 ? GoBoard.Black : white > 0 && black == 0 ? GoBoard.White : GoBoard.Empty;
    }

    /// <summary>The stones that look dead: chains that end up the other side's in most quick games.</summary>
    public static HashSet<int> EstimateDead(GoGame g, int playouts = 300)
    {
        var own = Ownership(g, playouts);
        var dead = new HashSet<int>();
        var done = new bool[g.Points];
        for (int pt = 0; pt < g.Points; pt++)
        {
            byte c = g.At(pt);
            if (c == 0 || done[pt]) continue;
            var chain = g.ChainOf(pt);
            double avg = chain.Average(q => own[q]);
            foreach (var q in chain) done[q] = true;
            // Black stones mostly owned by White at the end are dead, and the other way round.
            if ((c == 1 && avg < -0.15) || (c == 2 && avg > 0.15)) foreach (var q in chain) dead.Add(q);
        }
        return dead;
    }

    /// <summary>Does the computer (side) agree to the dead stones as marked? Yes unless it scores worse than by its own count.</summary>
    public static bool AcceptsMarking(GoGame g, GoSide side, HashSet<int>? estimate = null)
    {
        estimate ??= EstimateDead(g);
        double mine = g.Score(estimate).Margin, theirs = g.Score().Margin;
        return side == GoSide.Black ? theirs >= mine : theirs <= mine;
    }

    // ---------- Playouts ----------

    sealed class Playout(Random rng)
    {
        /// <summary>
        /// Plays to the end (two passes or maxMoves). Records (point, colour) of each move in seq if given.
        /// Returns true if Black wins on area by more than komi.
        /// </summary>
        public void Run(GoBoard b, int passes, int last, List<(int P, byte Color)>? seq, int maxMoves)
        {
            for (int moves = 0; passes < 2 && moves < maxMoves; moves++)
            {
                byte color = b.ToMove;
                int p = Choose(b, color, last);
                if (p < 0)
                {
                    b.Pass();
                    passes++;
                    last = -1;
                }
                else
                {
                    b.Play(p, color);
                    seq?.Add((p, color));
                    passes = 0;
                    last = p;
                }
            }
        }

        int Choose(GoBoard b, byte color, int last)
        {
            if (last >= 0)
            {
                // Capture the chain just played if it's in atari.
                if (b.C[last] == GoBoard.Opp(color) && b.Liberties(last, 2) == 1)
                {
                    int lib = b.AnyLiberty(last);
                    if (b.IsLegal(lib, color)) return lib;
                }
                // Save our own chains next to it that it put in atari, if running gives two liberties.
                foreach (var d in b.Dirs)
                {
                    int q = last + d;
                    if (b.C[q] != color || b.Liberties(q, 2) != 1) continue;
                    int lib = b.AnyLiberty(q);
                    if (b.IsLegal(lib, color) && b.LibertiesAfterPlay(lib, color, 3) >= 2) return lib;
                }
                // Often answer locally.
                if (rng.Next(2) == 0)
                {
                    int start = rng.Next(8);
                    for (int k = 0; k < 8; k++)
                    {
                        int i = (start + k) & 7;
                        int q = last + (i < 4 ? b.Dirs[i] : b.Diags[i - 4]);
                        if (Good(b, q, color) && rng.Next(3) == 0) return q;
                    }
                }
            }
            int count = b.EmptyCount;
            if (count == 0) return -1;
            int first = rng.Next(count);
            for (int k = 0; k < count; k++)
            {
                int p = b.EmptyAt((first + k) % count);
                if (Good(b, p, color)) return p;
            }
            return -1;
        }

        /// <summary>Legal, not filling our own eye, and not a self-atari of more than one stone.</summary>
        static bool Good(GoBoard b, int p, byte color)
        {
            if (b.C[p] != GoBoard.Empty || !b.IsLegal(p, color) || b.IsTrueEye(p, color)) return false;
            return !SelfAtari(b, p, color);
        }
    }

    static bool SelfAtari(GoBoard b, int p, byte color)
    {
        int empties = 0;
        foreach (var d in b.Dirs) if (b.C[p + d] == GoBoard.Empty) empties++;
        if (empties >= 2) return false;
        return b.HasNeighbour(p, color) && b.LibertiesAfterPlay(p, color, 2) < 2;
    }

    // ---------- Tree search ----------

    sealed class Node
    {
        public int Move;           // inner point, or -1 pass
        public Node[]? Children;
        public float N, W;         // visits and wins for the player who made Move (including prior)
        public float AN, AW;       // all-moves-as-first statistics
        public int Real;           // real visits (no prior)
        public int RealWins;       // real wins (no prior)
    }

    sealed class Searcher
    {
        const float RaveK = 0.0015f;
        const float Explore = 0.12f;

        readonly GoGame _game;
        readonly GoBoard _root;
        readonly GoBoard _board;
        readonly GoSearchLimits _limits;
        readonly Random _rng;
        readonly Playout _playout;
        readonly Node _top = new() { Move = -1 };
        readonly List<(int P, byte Color)> _seq = [];
        readonly List<Node> _path = [];
        readonly int[] _firstStamp, _firstColor;
        readonly int _expandAt;
        readonly int _maxMoves;
        int _stamp, _nodes, _played;

        public Searcher(GoGame g, GoSearchLimits limits, Random rng)
        {
            _game = g;
            _root = g.BoardClone();
            _board = _root.Clone();
            _limits = limits;
            _rng = rng;
            _playout = new Playout(rng);
            _firstStamp = new int[_root.C.Length];
            _firstColor = new int[_root.C.Length];
            _expandAt = g.Size switch { 9 => 2, 13 => 4, _ => 6 };
            _maxMoves = g.Points * 2;
        }

        public void Run()
        {
            ExpandRoot();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (_played < _limits.Playouts)
            {
                if ((_played & 63) == 0 && watch.Elapsed > _limits.Time) break;
                Simulate();
                _played++;
            }
        }

        void ExpandRoot()
        {
            // Root moves respect superko; inside the tree only simple ko is checked.
            var list = new List<Node>();
            byte color = _root.ToMove;
            for (int pt = 0; pt < _game.Points; pt++)
            {
                int p = _game.InnerPoint(pt);
                if (_root.C[p] != GoBoard.Empty || !_root.IsLegal(p, color) || _root.IsTrueEye(p, color)) continue;
                if (!_game.IsLegal(_game.ToMove, pt)) continue;
                list.Add(NewChild(_root, p, color, _game.LastMove is int lm ? _game.InnerPoint(lm) : -1));
            }
            // After the opponent passes, passing (ending the game) deserves a fair look.
            list.Add(_game.LastWasPass ? new Node { Move = -1, N = 10, W = 5 } : PassChild(_root));
            _top.Children = [.. list];
            _nodes = list.Count;
        }

        Node PassChild(GoBoard b)
        {
            // Passing is a poor idea until the board is mostly settled; the search finds out when it isn't.
            return new Node { Move = -1, N = 10, W = 1 };
        }

        Node NewChild(GoBoard b, int p, byte color, int last)
        {
            float wins = 5;
            int edge = b.EdgeDistance(p);
            if (edge == 0) wins = 1;
            else if (b.N >= 13 && edge is 2 or 3 && b.EmptyCount > b.N * b.N * 3 / 4) wins = 6.5f;
            if (last >= 0 && Math.Abs(b.Row(p) - b.Row(last)) <= 2 && Math.Abs(b.Col(p) - b.Col(last)) <= 2) wins += 0.7f;
            int after = b.LibertiesAfterPlay(p, color, 3);
            bool captures = false, saves = false;
            foreach (var d in b.Dirs)
            {
                int q = p + d;
                if (b.C[q] == GoBoard.Opp(color) && b.Liberties(q, 2) == 1) captures = true;
                else if (b.C[q] == color && b.Liberties(q, 2) == 1 && after >= 2) saves = true;
            }
            float visits = 10;
            if (captures) { wins = 9; visits = 12; wins = 11; }
            else if (saves) wins = 8;
            else if (after == 1 && b.HasNeighbour(p, color)) wins = 1;
            return new Node { Move = p, N = visits, W = Math.Min(wins, visits) };
        }

        void Expand(Node node, GoBoard b, int last)
        {
            byte color = b.ToMove;
            var list = new List<Node>();
            for (int i = 0; i < b.EmptyCount; i++)
            {
                int p = b.EmptyAt(i);
                if (!b.IsLegal(p, color) || b.IsTrueEye(p, color)) continue;
                list.Add(NewChild(b, p, color, last));
            }
            list.Add(PassChild(b));
            node.Children = [.. list];
            _nodes += list.Count;
        }

        void Simulate()
        {
            _board.CopyFrom(_root);
            _seq.Clear();
            _path.Clear();
            var node = _top;
            _path.Add(node);
            int passes = _game.ConsecutivePasses, last = _game.LastMove is int lm ? _game.InnerPoint(lm) : -1;
            // Down the tree.
            while (node.Children is { } kids && passes < 2)
            {
                var child = Select(node, kids);
                if (child.Move < 0) { _board.Pass(); passes++; last = -1; }
                else { _seq.Add((child.Move, _board.ToMove)); _board.Play(child.Move); passes = 0; last = child.Move; }
                node = child;
                _path.Add(node);
                if (node.Children is null && node.Real >= _expandAt && _nodes < _limits.MaxNodes && passes < 2)
                {
                    Expand(node, _board, last);
                    break;
                }
            }
            int treeMoves = _seq.Count;
            // Two passes end the game, but dead stones are still on the board: a playout from here captures them before counting.
            _playout.Run(_board, passes < 2 ? passes : 0, passes < 2 ? last : -1, _seq, _maxMoves);
            bool blackWins = _board.AreaScoreBlack() - _game.Komi > 0;
            Backup(blackWins, treeMoves);
        }

        Node Select(Node parent, Node[] kids)
        {
            Node best = kids[0];
            float bestValue = float.MinValue;
            float logN = MathF.Log(parent.Real + 1);
            foreach (var c in kids)
            {
                float q = c.W / c.N;
                float value;
                if (c.AN > 0)
                {
                    float beta = c.AN / (c.AN + c.N + RaveK * c.AN * c.N);
                    value = (1 - beta) * q + beta * (c.AW / c.AN);
                }
                else value = q;
                value += Explore * MathF.Sqrt(logN / c.N);
                if (value > bestValue) { bestValue = value; best = c; }
            }
            return best;
        }

        void Backup(bool blackWins, int treeMoves)
        {
            // Real statistics: each node scores a win for the player who made its move.
            byte mover = GoBoard.Opp(_root.ToMove);   // the "mover" of the root node
            for (int i = 0; i < _path.Count; i++)
            {
                var node = _path[i];
                node.Real++;
                if (i > 0)
                {
                    node.N++;
                    if ((mover == GoBoard.Black) == blackWins) { node.W++; node.RealWins++; }
                }
                mover = GoBoard.Opp(mover);
            }
            // All-moves-as-first: walk the game backwards so _firstColor holds the first player of each
            // point from move j on; at each tree node, credit its children played first by its side.
            int stamp = ++_stamp;
            // Map each path node to the index of the first move after it in _seq (passes aren't in _seq).
            int seqIndex = treeMoves;
            var starts = new int[_path.Count];
            for (int i = _path.Count - 1; i >= 0; i--)
            {
                starts[i] = seqIndex;
                if (i > 0 && _path[i].Move >= 0) seqIndex--;
            }
            byte toMoveAt = _root.ToMove;
            var colors = new byte[_path.Count];
            for (int i = 0; i < _path.Count; i++) { colors[i] = toMoveAt; toMoveAt = GoBoard.Opp(toMoveAt); }
            int next = _path.Count - 1;
            for (int j = _seq.Count - 1; j >= -1 && next >= 0; j--)
            {
                while (next >= 0 && starts[next] == j + 1)
                {
                    var node = _path[next];
                    if (node.Children is { } kids)
                    {
                        byte side = colors[next];
                        float win = (side == GoBoard.Black) == blackWins ? 1 : 0;
                        foreach (var c in kids)
                        {
                            if (c.Move < 0) continue;
                            if (_firstStamp[c.Move] == stamp && _firstColor[c.Move] == side) { c.AN++; c.AW += win; }
                        }
                    }
                    next--;
                }
                if (j >= 0)
                {
                    _firstStamp[_seq[j].P] = stamp;
                    _firstColor[_seq[j].P] = _seq[j].Color;
                }
            }
        }

        public GoDecision Choose(GoLevel level, GoGame g)
        {
            var kids = _top.Children!;
            var ranked = kids.OrderByDescending(c => c.Real).ThenByDescending(c => c.W / c.N).ToList();
            var best = ranked[0];
            double rate = best.Real > 0 ? best.W / best.N : 0.5;

            if (level == GoLevel.Beginner && ranked.Count > 2)
            {
                // Pick among the better-looking moves in proportion to how often they were tried: it makes mistakes.
                var pool = ranked.Where(c => c.Move >= 0).Take(8).ToList();
                double total = pool.Sum(c => (double)c.Real + 1);
                double r = _rng.NextDouble() * total;
                foreach (var c in pool) { r -= c.Real + 1; if (r <= 0) { best = c; break; } }
            }

            var pass = kids.First(c => c.Move < 0);
            double passRate = pass.Real > 0 ? (double)pass.RealWins / pass.Real : 0;
            double bestReal = best.Real > 0 ? (double)best.RealWins / best.Real : 0;
            // The opponent passed and passing wins: end the game rather than play on.
            if (g.LastWasPass && pass.Real >= 20 && passRate >= 0.5 && passRate >= bestReal - 0.1) return new(GoGame.PassMove, passRate, _played);
            if (best.Move < 0) return new(GoGame.PassMove, passRate, _played);
            // Hopeless: give up (not at Beginner, and not in the opening).
            if (level != GoLevel.Beginner && rate < 0.03 && _played >= 500 && g.History.Count > g.Points / 4)
                return new(ResignMove, rate, _played);
            return new(_game.OuterPoint(best.Move), rate, _played);
        }
    }
}
