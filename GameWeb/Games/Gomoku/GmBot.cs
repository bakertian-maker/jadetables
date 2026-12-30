namespace GameWeb.Games.Gomoku;

public enum GmLevel { Beginner, Medium, Difficult }

/// <summary>
/// Computer players for Gomoku.
/// <list type="bullet">
/// <item><b>Beginner</b> looks one move ahead with a loose eye: it always takes a five and usually
/// blocks one, but often misses an open three and prefers its own lines to stopping yours.</item>
/// <item><b>Medium</b> never misses a five, an open four or an open three. It searches three
/// moves ahead (its move, your reply, its next), with a little variety between good moves.</item>
/// <item><b>Difficult</b> searches deeper round by round until its budget is spent (further where moves are
/// forced), finds wins made of nothing but fours (VCF, 连续冲四) up to ten fours long, and won't
/// play a move that lets you win that way.</item>
/// </list>
/// </summary>
public static class GmBot
{
    public static int ChooseMove(GmGame g, GmLevel level = GmLevel.Medium, Random? rng = null)
    {
        rng ??= Random.Shared;
        if (g.History.Count == 0)
        {
            // Black's first stone: the centre, or (Beginner) somewhere near it.
            if (level != GmLevel.Beginner) return GmGame.Center;
            return GmGame.CellAt(GmGame.Size / 2 + rng.Next(-1, 2), GmGame.Size / 2 + rng.Next(-1, 2));
        }
        // White's first stone: next to Black's, on a side that varies, so games don't all open the same way.
        if (g.History.Count == 1 && level == GmLevel.Difficult)
        {
            int r = GmGame.Row(g.History[0]), c = GmGame.Col(g.History[0]), mid = GmGame.Size / 2;
            var near = new List<int>();
            for (int dr = -1; dr <= 1; dr++)
                for (int dc = -1; dc <= 1; dc++)
                    if ((dr, dc) != (0, 0) && Math.Abs(r + dr - mid) <= Math.Max(1, Math.Abs(r - mid)) && Math.Abs(c + dc - mid) <= Math.Max(1, Math.Abs(c - mid)))
                        near.Add(GmGame.CellAt(r + dr, c + dc));
            return near[rng.Next(near.Count)];
        }
        var search = new Searcher(g.Board.ToArray(), level, rng);
        return search.Root(GmGame.StoneOf(g.ToMove));
    }

    /// <summary>
    /// The board with every point's score for both players kept up to date as stones go down and come
    /// off, so the search never has to read the board again.
    /// </summary>
    sealed class Searcher
    {
        const int Win = 100_000_000;
        const int MaxPly = 40;
        const int TableSize = 1 << 16;

        readonly GmLevel _level;
        readonly Random _rng;
        readonly byte[] _board;
        /// <summary>By stone (0 Black, 1 White): each point's four line patterns, and its score.</summary>
        readonly int[][] _codes = [new int[GmGame.Cells * 4], new int[GmGame.Cells * 4]];
        readonly int[][] _scores = [new int[GmGame.Cells], new int[GmGame.Cells]];
        /// <summary>How many stones stand within two of each point; only points with some are worth a look.</summary>
        readonly byte[] _near = new byte[GmGame.Cells];
        readonly Point[][] _lists = new Point[MaxPly + 1][];
        readonly int _nodeBudget;
        readonly ulong _salt;
        ulong _hash;
        int _nodes, _vcfNodes, _vcfBudget;
        bool _stop;

        // ------------------------------------------------------------------ tables

        /// <summary>For each point, line and step (−4 … 4): the point there, or −1 off the board.</summary>
        static readonly short[] Along = BuildAlong();
        static readonly byte[][] Around = BuildAround();
        static readonly ulong[] Keys = BuildKeys();

        struct Entry { public ulong Key; public int Value; public short Move; public sbyte Depth; public byte Kind; }
        [ThreadStatic] static Entry[]? _table;

        static short[] BuildAlong()
        {
            var a = new short[GmGame.Cells * 36];
            for (int cell = 0; cell < GmGame.Cells; cell++)
                for (int d = 0; d < 4; d++)
                    for (int k = -4; k <= 4; k++)
                    {
                        int r = GmGame.Row(cell) + GmShapes.Directions[d].Dr * k, c = GmGame.Col(cell) + GmShapes.Directions[d].Dc * k;
                        a[cell * 36 + d * 9 + k + 4] = GmGame.OnBoard(r, c) ? (short)GmGame.CellAt(r, c) : (short)-1;
                    }
            return a;
        }

        static byte[][] BuildAround() => Enumerable.Range(0, GmGame.Cells).Select(cell => Enumerable.Range(0, GmGame.Cells)
            .Where(o => o != cell && Math.Abs(GmGame.Row(o) - GmGame.Row(cell)) <= 2 && Math.Abs(GmGame.Col(o) - GmGame.Col(cell)) <= 2)
            .Select(o => (byte)o).ToArray()).ToArray();

        static ulong[] BuildKeys()
        {
            var rng = new Random(20260105);
            return Enumerable.Range(0, GmGame.Cells * 2 + 1).Select(_ => (ulong)rng.NextInt64() << 1 ^ (ulong)rng.NextInt64()).ToArray();
        }

        public Searcher(byte[] board, GmLevel level, Random rng)
        {
            _board = board;
            _level = level;
            _rng = rng;
            _nodeBudget = level == GmLevel.Difficult ? 35_000 : 8_000;
            _salt = (ulong)rng.NextInt64() << 1;
            for (int cell = 0; cell < GmGame.Cells; cell++)
            {
                for (int d = 0; d < 4; d++)
                {
                    _codes[0][cell * 4 + d] = GmShapes.CodeAt(board, GmGame.Row(cell), GmGame.Col(cell), d, 1);
                    _codes[1][cell * 4 + d] = GmShapes.CodeAt(board, GmGame.Row(cell), GmGame.Col(cell), d, 2);
                }
                Rescore(cell);
                if (board[cell] == 0) continue;
                _hash ^= Keys[cell * 2 + board[cell] - 1];
                foreach (var o in Around[cell]) _near[o]++;
            }
        }

        static byte Opp(byte stone) => (byte)(3 - stone);

        void Rescore(int cell)
        {
            _scores[0][cell] = GmShapes.ScoreOf(_codes[0].AsSpan(cell * 4, 4));
            _scores[1][cell] = GmShapes.ScoreOf(_codes[1].AsSpan(cell * 4, 4));
        }

        void Put(int cell, byte stone)
        {
            _board[cell] = stone;
            Change(cell, stone, 1);
        }

        void Take(int cell)
        {
            byte stone = _board[cell];
            _board[cell] = 0;
            Change(cell, stone, -1);
            Rescore(cell);
        }

        void Change(int cell, byte stone, int sign)
        {
            _hash ^= Keys[cell * 2 + stone - 1];
            foreach (var o in Around[cell]) _near[o] = (byte)(_near[o] + sign);
            int[] own = _codes[stone - 1], other = _codes[2 - stone];
            for (int d = 0; d < 4; d++)
                for (int k = -4; k <= 4; k++)
                {
                    // Seen from the point k steps back, this stone is k steps forward.
                    int at = Along[cell * 36 + d * 9 + 4 - k];
                    if (k == 0 || at < 0) continue;
                    int weight = GmShapes.Pow3[k + 4] * sign;
                    own[at * 4 + d] += weight;
                    other[at * 4 + d] += 2 * weight;
                    if (_board[at] == 0) Rescore(at);
                }
        }

        readonly record struct Point(int Cell, int Mine, int Theirs)
        {
            public long Order => 10L * Mine + 9L * Theirs;
        }

        // ------------------------------------------------------------------ looking at a position

        /// <summary>What the player to move has in front of them: the best scores on the board and the points that make five.</summary>
        ref struct Look
        {
            public int Count, MyBest, MyBestCell, TheirBest, Blocks, BlockCell;
        }

        Look Read(byte me, Span<Point> into)
        {
            var look = new Look { MyBest = -1, TheirBest = -1, MyBestCell = -1, BlockCell = -1 };
            int[] mine = _scores[me - 1], theirs = _scores[2 - me];
            for (int cell = 0; cell < GmGame.Cells; cell++)
            {
                if (_near[cell] == 0 || _board[cell] != 0) continue;
                int m = mine[cell], t = theirs[cell];
                into[look.Count++] = new Point(cell, m, t);
                if (m > look.MyBest) { look.MyBest = m; look.MyBestCell = cell; }
                if (t > look.TheirBest) look.TheirBest = t;
                if (t >= GmShapes.FiveScore) { look.Blocks++; if (look.BlockCell < 0) look.BlockCell = cell; }
            }
            return look;
        }

        // ------------------------------------------------------------------ root

        public int Root(byte me)
        {
            var all = new Point[GmGame.Cells];
            var look = Read(me, all);
            if (look.Count == 0) return Array.IndexOf(_board, (byte)0);
            var points = all.Take(look.Count).ToList();

            if (look.MyBest >= GmShapes.FiveScore) return look.MyBestCell;
            if (_level == GmLevel.Beginner) return Beginner(points, look.BlockCell);
            if (look.Blocks > 0) return look.BlockCell;
            if (look.MyBest >= GmShapes.OpenFourScore) return look.MyBestCell;

            if (_level == GmLevel.Medium) return Medium(me, Moves(points, 8));

            _vcfBudget = 10_000;
            if (Vcf(me, 10) is int vcf) return vcf;
            return Deepen(me, AvoidTheirVcf(me, Moves(points, 14)));
        }

        int Beginner(List<Point> points, int mustBlock)
        {
            if (mustBlock >= 0 && _rng.NextDouble() < 0.85) return mustBlock;
            return points.MaxBy(p => (p.Mine + 0.5 * p.Theirs) * (0.5 + _rng.NextDouble())).Cell;
        }

        /// <summary>Three moves deep, with a little variety between near-equal moves.</summary>
        int Medium(byte me, List<Point> moves)
        {
            int best = moves[0].Cell, bestValue = int.MinValue;
            foreach (var p in moves)
            {
                Put(p.Cell, me);
                int v = -Negamax(Opp(me), 2, -Win - 1, Win + 1, 1) + _rng.Next(0, 120);
                Take(p.Cell);
                if (v > bestValue) { bestValue = v; best = p.Cell; }
            }
            return best;
        }

        /// <summary>
        /// Difficult: searches two moves deeper each time round until the budget is spent, looking first
        /// at what the last round liked. A round cut short still counts if it got past that move.
        /// </summary>
        int Deepen(byte me, List<Point> moves)
        {
            _table ??= new Entry[TableSize];
            int best = moves[0].Cell;
            if (moves.Count == 1) return best;
            _vcfBudget = 60;
            _nodes = 0;
            for (int depth = 3; depth <= 15 && !_stop; depth += 2)
            {
                int alpha = -Win - 1, roundBest = -1;
                foreach (var p in moves.OrderByDescending(p => p.Cell == best))
                {
                    Put(p.Cell, me);
                    int v = -Negamax(Opp(me), depth - 1, -Win - 1, -alpha, 1);
                    Take(p.Cell);
                    if (_stop) break;
                    if (v > alpha) { alpha = v; roundBest = p.Cell; }
                }
                if (roundBest >= 0) best = roundBest;
                // Won or lost for certain: looking deeper changes nothing.
                if (Math.Abs(alpha) > Win / 2 && !_stop) break;
            }
            return best;
        }

        /// <summary>
        /// The moves worth searching. If the other player threatens an open four (or two fours), only
        /// moves that stop it or make a four of our own; otherwise the best few by attack and defence.
        /// </summary>
        static List<Point> Moves(List<Point> points, int keep)
        {
            if (points.Any(p => p.Theirs >= GmShapes.OpenFourScore))
            {
                var defence = points.Where(p => p.Theirs >= GmShapes.FourScore || p.Mine >= GmShapes.FourScore)
                    .OrderByDescending(p => Math.Max(p.Mine, p.Theirs)).ToList();
                if (defence.Count > 0) return defence;
            }
            return points.OrderByDescending(p => p.Order).Take(keep).ToList();
        }

        // ------------------------------------------------------------------ search

        int Negamax(byte me, int depth, int alpha, int beta, int ply)
        {
            if (++_nodes > _nodeBudget && _level == GmLevel.Difficult) { _stop = true; return 0; }
            var list = _lists[ply] ??= new Point[GmGame.Cells];
            var look = Read(me, list);
            if (look.Count == 0) return 0;
            if (look.MyBest >= GmShapes.FiveScore) return Win - ply;
            if (look.Blocks >= 2) return -(Win - ply - 1);
            if (look.Blocks == 0 && look.MyBest >= GmShapes.OpenFourScore) return Win - ply - 2;

            bool difficult = _level == GmLevel.Difficult;
            // A forced reply doesn't use up depth, so lines of fours are followed to their end.
            if (difficult && look.Blocks == 1 && ply < MaxPly / 2) depth++;
            if (depth <= 0 || ply >= MaxPly || _nodes > _nodeBudget)
            {
                if (difficult && look.Blocks == 0 && look.MyBest >= GmShapes.FourScore && Vcf(me, 6) is not null) return Win - ply - 4;
                return Evaluate(list.AsSpan(0, look.Count));
            }

            int hashMove = -1, floor = alpha;
            ulong key = 0;
            if (difficult)
            {
                key = _hash ^ _salt ^ (me == 2 ? Keys[^1] : 0);
                ref var e = ref _table![key & (TableSize - 1)];
                if (e.Key == key)
                {
                    hashMove = e.Move;
                    if (e.Depth >= depth)
                    {
                        int v = e.Value > Win / 2 ? e.Value - ply : e.Value < -Win / 2 ? e.Value + ply : e.Value;
                        if (e.Kind == 0 || (e.Kind == 1 && v >= beta) || (e.Kind == 2 && v <= alpha)) return v;
                    }
                }
            }

            int count = Pick(list, look, difficult ? 10 : 8, hashMove);
            int best = int.MinValue, bestMove = -1;
            for (int i = 0; i < count; i++)
            {
                int cell = list[i].Cell;
                Put(cell, me);
                int v = -Negamax(Opp(me), depth - 1, -beta, -alpha, ply + 1);
                Take(cell);
                if (_stop) return 0;
                if (v > best) { best = v; bestMove = cell; }
                if (v > alpha) alpha = v;
                if (alpha >= beta) break;
            }
            if (difficult)
            {
                int stored = best > Win / 2 ? best + ply : best < -Win / 2 ? best - ply : best;
                _table![key & (TableSize - 1)] = new Entry
                {
                    Key = key, Value = stored, Move = (short)bestMove, Depth = (sbyte)depth,
                    Kind = (byte)(best >= beta ? 1 : best <= floor ? 2 : 0),
                };
            }
            return best;
        }

        /// <summary>Moves the ones worth searching to the front of the list, best first; returns how many.</summary>
        static int Pick(Point[] list, in Look look, int keep, int first)
        {
            if (look.Blocks == 1)
            {
                list[0] = new Point(look.BlockCell, 0, 0);
                return 1;
            }
            int count = look.Count;
            bool defend = look.TheirBest >= GmShapes.OpenFourScore;
            if (defend)
            {
                int kept = 0;
                for (int i = 0; i < count; i++)
                    if (list[i].Theirs >= GmShapes.FourScore || list[i].Mine >= GmShapes.FourScore) list[kept++] = list[i];
                count = keep = kept;
            }
            keep = Math.Min(keep, count);
            for (int i = 0; i < keep; i++)
            {
                int at = i;
                for (int j = i + 1; j < count; j++)
                {
                    bool better = list[j].Cell == first || (list[at].Cell != first
                        && (defend ? Math.Max(list[j].Mine, list[j].Theirs) > Math.Max(list[at].Mine, list[at].Theirs) : list[j].Order > list[at].Order));
                    if (better) at = j;
                }
                if (at == i) continue;
                // Shift rather than swap, so equal moves keep their order.
                var p = list[at];
                Array.Copy(list, i, list, i + 1, at - i);
                list[i] = p;
            }
            return keep;
        }

        /// <summary>For the player to move: their best chances less the other player's.</summary>
        static int Evaluate(ReadOnlySpan<Point> points)
        {
            long mine = 0, theirs = 0;
            int top = 0;
            foreach (var p in points)
            {
                mine += Math.Min(p.Mine, GmShapes.DoubleThreeScore);
                theirs += Math.Min(p.Theirs, GmShapes.DoubleThreeScore);
                top = Math.Max(top, Math.Min(p.Mine, GmShapes.OpenFourScore));
            }
            return (int)Math.Clamp(mine - theirs * 9 / 10 + top, -Win / 2, Win / 2);
        }

        // ------------------------------------------------------------------ VCF

        /// <summary>
        /// A win for <paramref name="me"/> (to move) by fours alone: each four forces one reply, and the
        /// last makes an open four or five. Returns the first move, or null.
        /// </summary>
        int? Vcf(byte me, int depth)
        {
            _vcfNodes = 0;
            return VcfSearch(me, depth);
        }

        int? VcfSearch(byte me, int depth)
        {
            _nodes++;
            if (++_vcfNodes > _vcfBudget) return null;
            int[] mine = _scores[me - 1], theirs = _scores[2 - me];
            Span<int> fours = stackalloc int[48];
            int count = 0, open = -1;
            bool threatened = false;
            for (int cell = 0; cell < GmGame.Cells; cell++)
            {
                if (_near[cell] == 0 || _board[cell] != 0) continue;
                int m = mine[cell];
                if (m >= GmShapes.FiveScore) return cell;
                if (theirs[cell] >= GmShapes.FiveScore) threatened = true;
                if (m >= GmShapes.OpenFourScore) { if (open < 0) open = cell; }
                else if (m >= GmShapes.FourScore && count < fours.Length && MakesFour(cell, me)) fours[count++] = cell;
            }
            if (threatened) return null;
            if (open >= 0) return open;
            if (depth == 0) return null;

            fours[..count].Sort((a, b) => mine[b] != mine[a] ? mine[b].CompareTo(mine[a]) : a.CompareTo(b));
            for (int i = 0; i < count; i++)
            {
                int cell = fours[i];
                Put(cell, me);
                bool won = false;
                int reply = FivePoint(cell, me);
                if (reply >= 0)
                {
                    Put(reply, Opp(me));
                    // Their forced block must not give them a four we then have to answer.
                    if (FivePoint(reply, Opp(me)) < 0) won = VcfSearch(me, depth - 1) is not null;
                    Take(reply);
                }
                Take(cell);
                if (won) return cell;
            }
            return null;
        }

        bool MakesFour(int cell, byte me)
        {
            for (int d = 0; d < 4; d++)
                if (GmShapes.ShapeOf(_codes[me - 1][cell * 4 + d]) is GmShape.Four or GmShape.OpenFour) return true;
            return false;
        }

        /// <summary>The point where <paramref name="me"/> would now make five, near a stone just placed, or −1.</summary>
        int FivePoint(int placed, byte me)
        {
            var scores = _scores[me - 1];
            for (int i = 0; i < 36; i++)
            {
                int cell = Along[placed * 36 + i];
                if (cell >= 0 && _board[cell] == 0 && scores[cell] >= GmShapes.FiveScore) return cell;
            }
            return -1;
        }

        /// <summary>Drops moves after which the other player has a win by fours, unless every move allows one.</summary>
        List<Point> AvoidTheirVcf(byte me, List<Point> moves)
        {
            _vcfBudget = 1_500;
            var safe = new List<Point>();
            foreach (var p in moves)
            {
                Put(p.Cell, me);
                bool lost = Vcf(Opp(me), 8) is not null;
                Take(p.Cell);
                if (!lost) safe.Add(p);
            }
            return safe.Count > 0 ? safe : moves;
        }
    }
}
