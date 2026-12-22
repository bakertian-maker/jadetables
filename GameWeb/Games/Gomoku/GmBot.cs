namespace GameWeb.Games.Gomoku;

public enum GmLevel { Beginner, Medium, Difficult }

/// <summary>
/// Computer players for Gomoku.
/// <list type="bullet">
/// <item><b>Beginner</b> looks one move ahead with a loose eye: it always takes a five and usually
/// blocks one, but often misses an open three and prefers its own lines to stopping yours.</item>
/// <item><b>Medium</b> never misses a five, an open four or an open three. It searches three
/// moves ahead (its move, your reply, its next), with a little variety between good moves.</item>
/// <item><b>Difficult</b> searches five moves deep, finds wins made of nothing but fours (VCF,
/// 连续冲四) up to ten fours long, and won't play a move that lets you win that way.</item>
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
        var search = new Searcher(g.Board.ToArray(), level, rng);
        return search.Root(GmGame.StoneOf(g.ToMove));
    }

    sealed class Searcher(byte[] board, GmLevel level, Random rng)
    {
        const int Win = 100_000_000;
        int _nodes;
        int _vcfNodes;
        const int VcfBudget = 20_000;
        readonly int _nodeBudget = level == GmLevel.Difficult ? 60_000 : 8_000;

        static byte Opp(byte stone) => (byte)(3 - stone);

        /// <summary>Empty points within two of a stone.</summary>
        List<int> Candidates()
        {
            var result = new List<int>(96);
            for (int cell = 0; cell < GmGame.Cells; cell++)
            {
                if (board[cell] != 0) continue;
                int r = cell / GmGame.Size, c = cell % GmGame.Size;
                bool near = false;
                for (int dr = -2; dr <= 2 && !near; dr++)
                    for (int dc = -2; dc <= 2 && !near; dc++)
                        if (GmGame.OnBoard(r + dr, c + dc) && board[(r + dr) * GmGame.Size + c + dc] != 0) near = true;
                if (near) result.Add(cell);
            }
            return result;
        }

        readonly record struct Point(int Cell, int Mine, int Theirs);

        List<Point> Scored(byte me)
        {
            var list = Candidates();
            var result = new List<Point>(list.Count);
            foreach (var cell in list)
                result.Add(new Point(cell, GmShapes.Score(board, cell, me), GmShapes.Score(board, cell, Opp(me))));
            return result;
        }

        // ------------------------------------------------------------------ root

        public int Root(byte me)
        {
            var points = Scored(me);
            if (points.Count == 0) return Array.IndexOf(board, (byte)0);

            var win = points.Where(p => p.Mine >= GmShapes.FiveScore).ToList();
            if (win.Count > 0) return win[0].Cell;

            var mustBlock = points.Where(p => p.Theirs >= GmShapes.FiveScore).ToList();
            if (level == GmLevel.Beginner) return Beginner(points, mustBlock);
            if (mustBlock.Count > 0) return mustBlock[0].Cell;

            var openFour = points.Where(p => p.Mine >= GmShapes.OpenFourScore).ToList();
            if (openFour.Count > 0) return openFour[0].Cell;

            if (level == GmLevel.Difficult && Vcf(me, 10) is int vcf) return vcf;

            var moves = Moves(points, level == GmLevel.Difficult ? 12 : 8);
            if (level == GmLevel.Difficult) moves = AvoidTheirVcf(me, moves);

            int depth = level == GmLevel.Difficult ? 5 : 3;
            int best = moves[0].Cell, bestValue = int.MinValue;
            foreach (var p in moves)
            {
                board[p.Cell] = me;
                int v = -Negamax(Opp(me), depth - 1, -Win - 1, Win + 1, 1);
                board[p.Cell] = 0;
                // A little variety between near-equal moves (Medium only).
                if (level == GmLevel.Medium) v += rng.Next(0, 120);
                if (v > bestValue) { bestValue = v; best = p.Cell; }
            }
            return best;
        }

        int Beginner(List<Point> points, List<Point> mustBlock)
        {
            if (mustBlock.Count > 0 && rng.NextDouble() < 0.85) return mustBlock[0].Cell;
            return points.MaxBy(p => (p.Mine + 0.5 * p.Theirs) * (0.5 + rng.NextDouble()))!.Cell;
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
            return points.OrderByDescending(p => p.Mine + p.Theirs * 0.9).Take(keep).ToList();
        }

        // ------------------------------------------------------------------ search

        int Negamax(byte me, int depth, int alpha, int beta, int ply)
        {
            _nodes++;
            var points = Scored(me);
            if (points.Count == 0) return 0;
            if (points.Any(p => p.Mine >= GmShapes.FiveScore)) return Win - ply;

            var block = points.Where(p => p.Theirs >= GmShapes.FiveScore).ToList();
            if (block.Count >= 2) return -(Win - ply - 1);
            if (block.Count == 0 && points.Any(p => p.Mine >= GmShapes.OpenFourScore)) return Win - ply - 2;

            if (depth <= 0 || _nodes > _nodeBudget) return Evaluate(points);

            var moves = block.Count == 1 ? block : Moves(points, 8);
            int best = int.MinValue;
            foreach (var p in moves)
            {
                board[p.Cell] = me;
                int v = -Negamax(Opp(me), depth - 1, -beta, -alpha, ply + 1);
                board[p.Cell] = 0;
                if (v > best) best = v;
                if (v > alpha) alpha = v;
                if (alpha >= beta) break;
            }
            return best;
        }

        /// <summary>For the player to move: their best chances less the other player's.</summary>
        static int Evaluate(List<Point> points)
        {
            long mine = 0, theirs = 0;
            foreach (var p in points)
            {
                mine += Math.Min(p.Mine, GmShapes.DoubleThreeScore);
                theirs += Math.Min(p.Theirs, GmShapes.DoubleThreeScore);
            }
            int top = points.Max(p => Math.Min(p.Mine, GmShapes.OpenFourScore));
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
            if (++_vcfNodes > VcfBudget) return null;
            var points = Scored(me);
            if (points.FirstOrDefault(p => p.Mine >= GmShapes.FiveScore) is { Cell: var five, Mine: > 0 }) return five;
            if (points.Any(p => p.Theirs >= GmShapes.FiveScore)) return null;
            if (points.FirstOrDefault(p => p.Mine >= GmShapes.OpenFourScore) is { Mine: > 0 } open) return open.Cell;
            if (depth == 0) return null;

            foreach (var p in points.Where(p => p.Mine >= GmShapes.FourScore && MakesFour(p.Cell, me)).OrderByDescending(p => p.Mine))
            {
                board[p.Cell] = me;
                int? reply = FivePoint(p.Cell, me);
                bool won = false;
                if (reply is int r)
                {
                    board[r] = Opp(me);
                    // Their forced block must not give them a four we then have to answer.
                    if (!ThreatensFive(r, Opp(me))) won = VcfSearch(me, depth - 1) is not null;
                    board[r] = 0;
                }
                board[p.Cell] = 0;
                if (won) return p.Cell;
            }
            return null;
        }

        bool MakesFour(int cell, byte me)
        {
            int r = cell / GmGame.Size, c = cell % GmGame.Size;
            for (int d = 0; d < 4; d++)
                if (GmShapes.ShapeAt(board, r, c, d, me) is GmShape.Four or GmShape.OpenFour) return true;
            return false;
        }

        /// <summary>The point where <paramref name="me"/> would now make five, near a stone just placed.</summary>
        int? FivePoint(int placed, byte me)
        {
            int r0 = placed / GmGame.Size, c0 = placed % GmGame.Size;
            foreach (var (dr, dc) in GmShapes.Directions)
                for (int k = -4; k <= 4; k++)
                {
                    int r = r0 + dr * k, c = c0 + dc * k;
                    if (k == 0 || !GmGame.OnBoard(r, c)) continue;
                    int cell = r * GmGame.Size + c;
                    if (board[cell] == 0 && GmShapes.Score(board, cell, me) >= GmShapes.FiveScore) return cell;
                }
            return null;
        }

        /// <summary>Did this stone give its player a point that makes five?</summary>
        bool ThreatensFive(int placed, byte stone) => FivePoint(placed, stone) is not null;

        /// <summary>Drops moves after which the other player has a win by fours, unless every move allows one.</summary>
        List<Point> AvoidTheirVcf(byte me, List<Point> moves)
        {
            var safe = new List<Point>();
            foreach (var p in moves)
            {
                board[p.Cell] = me;
                bool lost = Vcf(Opp(me), 8) is not null;
                board[p.Cell] = 0;
                if (!lost) safe.Add(p);
            }
            return safe.Count > 0 ? safe : moves;
        }
    }
}
