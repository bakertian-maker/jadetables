using GameWeb.Games.Xiangqi;

namespace GameWeb.Games.DarkChess;

public enum DcLevel { Beginner, Medium, Difficult }

/// <summary>
/// Computer players for Dark Chess. They play fair: they see the face-up board and know which pieces
/// haven't been turned over yet (anyone can count them), never where those are.
/// <list type="bullet">
/// <item><b>Beginner</b> plays loosely, and half the time forgets to look at your reply.</item>
/// <item><b>Medium</b> looks at your reply too.</item>
/// <item><b>Difficult</b> searches as deep as a fixed amount of work allows.</item>
/// </list>
/// Turning a piece over is judged by the average over everything it could be.
/// </summary>
public static class DcBot
{
    public static DcMove ChooseMove(DcGame g, DcLevel level = DcLevel.Medium, Random? rng = null)
    {
        rng ??= Random.Shared;
        var legal = g.LegalMoves();
        if (legal.Count == 0) throw new InvalidOperationException("The game is over");
        if (g.ColourOf(g.ToMove) is not XqSide colour) return legal[rng.Next(legal.Count)];   // the first flip: all alike
        return new Searcher(g, colour == XqSide.Red ? 1 : -1, level, rng).Root(legal);
    }

    /// <summary>What a piece is worth, by type. A cannon can take anything, so it is worth more than its rank.</summary>
    static readonly int[] Value = [0, 600, 340, 170, 60, 100, 160, 30];

    /// <summary>Steps between two squares.</summary>
    static readonly int[] Distance = Enumerable.Range(0, DcRules.Cells * DcRules.Cells).Select(n =>
    {
        int a = n / DcRules.Cells, b = n % DcRules.Cells;
        return Math.Abs(DcRules.Row(a) - DcRules.Row(b)) + Math.Abs(DcRules.Col(a) - DcRules.Col(b));
    }).ToArray();

    sealed class Searcher(DcGame game, int me, DcLevel level, Random rng)
    {
        const int Win = 1_000_000;
        /// <summary>The limit on work per move, so that a room is never held up for long.</summary>
        const int MaxNodes = 25_000;
        const int MaxPly = 40;
        /// <summary>How far behind a player must be to prefer a draw: about a chariot and an elephant.</summary>
        const int DrawDislike = 270;
        readonly sbyte[] _board = game.VisibleBoard();
        /// <summary>Pieces not turned over yet, by piece + 7.</summary>
        readonly int[] _unseen = CountUnseen(game);
        /// <summary>Pieces still in the game, by piece + 7: face up or not. Only captures change this.</summary>
        readonly int[] _alive = CountAlive(game);
        readonly DcMove[][] _moves = Enumerable.Range(0, MaxPly + 1).Select(_ => new DcMove[DcRules.MaxMoves]).ToArray();
        /// <summary>Beginner, when it forgets to look at the reply.</summary>
        bool _careless;
        int _hidden;
        int _nodes;

        static int[] CountAlive(DcGame game)
        {
            var alive = new int[15];
            for (int t = 1; t <= 7; t++) alive[7 + t] = alive[7 - t] = DcRules.StartCount[t];
            foreach (var p in game.Captured) alive[p + 7]--;
            return alive;
        }

        static int[] CountUnseen(DcGame game)
        {
            var left = new int[15];
            for (int t = 1; t <= 7; t++) left[7 + t] = left[7 - t] = DcRules.StartCount[t];
            foreach (var p in game.VisibleBoard())
                if (p != 0 && p != DcRules.Hidden) left[p + 7]--;
            foreach (var p in game.Captured) left[p + 7]--;
            return left;
        }

        public DcMove Root(List<DcMove> legal)
        {
            _hidden = _board.Count(p => p == DcRules.Hidden);
            if (level == DcLevel.Beginner)
            {
                _careless = rng.NextDouble() < 0.5;
                return Pick(legal, Scores(legal, 0, 0), noise: 90);
            }
            if (level == DcLevel.Medium) return Pick(legal, Scores(legal, 1, 0), noise: 70);

            var best = Scores(legal, 1, 0);
            for (int depth = 2; depth <= 12 && _nodes < MaxNodes; depth++)
            {
                // Best moves first, so that a search cut short has still looked at the ones that matter.
                var order = Enumerable.Range(0, legal.Count).OrderByDescending(i => best[i]).ToList();
                legal = order.Select(i => legal[i]).ToList();
                best = order.Select(i => best[i]).ToArray();
                // Flips are averaged over many pieces, so they are searched less deeply.
                var next = Scores(legal, depth, Math.Min(depth - 2, 2));
                if (_nodes >= MaxNodes) break;
                best = next;
                if (Math.Abs(best.Max()) > Win / 2) break;
            }
            return Pick(legal, best, noise: 3);
        }

        DcMove Pick(List<DcMove> legal, double[] scores, double noise)
        {
            int best = 0;
            double top = double.NegativeInfinity;
            for (int i = 0; i < legal.Count; i++)
            {
                double s = scores[i] + rng.NextDouble() * noise;
                if (s > top) { top = s; best = i; }
            }
            return legal[best];
        }

        double[] Scores(List<DcMove> legal, int depth, int flipDepth)
        {
            var scores = new double[legal.Count];
            for (int i = 0; i < legal.Count && _nodes < MaxNodes; i++)
                scores[i] = legal[i].IsFlip ? FlipValue(legal[i].From, flipDepth) : MoveValue(legal[i], depth);
            return scores;
        }

        double MoveValue(DcMove m, int depth)
        {
            if (level != DcLevel.Beginner)
            {
                // The third time round is a draw, and the second a step towards one. Going round in circles makes a
                // dull game, so only a player who is clearly losing should want it.
                int seen = game.TimesSeenAfter(m);
                if (seen >= 2) return -DrawDislike;
                if (seen == 1) return Math.Min(Search(m, depth) - DrawDislike / 2.0, -DrawDislike / 2.0);
            }
            return Search(m, depth);
        }

        int Search(DcMove m, int depth)
        {
            var taken = Make(m);
            int v = _careless ? Evaluate(me) : -Negamax(-me, depth, -Win * 2, Win * 2, 1);
            Unmake(m, taken);
            return v;
        }

        /// <summary>The average result of turning this piece over, weighted by how many of each piece are unseen.</summary>
        double FlipValue(int cell, int depth)
        {
            double sum = 0;
            int count = 0;
            _hidden--;
            for (int i = 0; i < _unseen.Length; i++)
            {
                int n = _unseen[i];
                if (n == 0) continue;
                _board[cell] = (sbyte)(i - 7);
                _unseen[i]--;
                sum += n * (double)(_careless ? Evaluate(me) : -Negamax(-me, depth, -Win * 2, Win * 2, 1));
                _unseen[i]++;
                count += n;
            }
            _board[cell] = DcRules.Hidden;
            _hidden++;
            return sum / count;
        }

        sbyte Make(DcMove m)
        {
            var taken = _board[m.To];
            _board[m.To] = _board[m.From];
            _board[m.From] = 0;
            if (taken != 0) _alive[taken + 7]--;
            return taken;
        }

        void Unmake(DcMove m, sbyte taken)
        {
            _board[m.From] = _board[m.To];
            _board[m.To] = taken;
            if (taken != 0) _alive[taken + 7]++;
        }

        int Negamax(int side, int depth, int alpha, int beta, int ply)
        {
            _nodes++;
            bool quiet = depth <= 0;
            var moves = _moves[ply];
            int count = DcRules.SideMoves(_board, side, moves, capturesOnly: quiet);
            // With pieces still face down a player can always turn one over instead, which changes little on average.
            int best = -Win + ply;
            if (quiet || _hidden > 0)
            {
                best = quiet && _hidden == 0 && !HasPieces(side) ? -Win + ply : Evaluate(side);
                if (best >= beta || ply >= MaxPly || (quiet && ply > 16)) return best;
                alpha = Math.Max(alpha, best);
            }
            if (count == 0) return best;
            if (_nodes >= MaxNodes) return Evaluate(side);

            Span<int> gains = stackalloc int[count];
            for (int i = 0; i < count; i++) gains[i] = Gain(moves[i]);
            for (int i = 0; i < count; i++)
            {
                // The best capture that is left (quiet moves keep their order).
                int pick = i;
                for (int j = i + 1; j < count; j++)
                    if (gains[j] > gains[pick]) pick = j;
                (moves[i], moves[pick]) = (moves[pick], moves[i]);
                (gains[i], gains[pick]) = (gains[pick], gains[i]);
                var m = moves[i];
                var taken = Make(m);
                int v = -Negamax(-side, depth - 1, -beta, -alpha, ply + 1);
                Unmake(m, taken);
                if (v > best) best = v;
                if (v > alpha) alpha = v;
                if (alpha >= beta) break;
            }
            return best;
        }

        int Gain(DcMove m) => _board[m.To] == 0 ? 0 : Value[Pieces.Type(_board[m.To])] * 8 - Value[Pieces.Type(_board[m.From])] / 8 + 1;

        bool HasPieces(int side)
        {
            foreach (var p in _board)
                if (p != 0 && p != DcRules.Hidden && p > 0 == side > 0) return true;
            return false;
        }

        int Evaluate(int side)
        {
            int score = 0;
            for (int t = 1; t <= 7; t++) score += Value[t] * (_alive[7 + t] - _alive[7 - t]);
            // A general is only as safe as the enemy's soldiers are few.
            score -= 45 * (_alive[7 + Pieces.General] * _alive[7 - Pieces.Soldier] - _alive[7 - Pieces.General] * _alive[7 + Pieces.Soldier]);
            if (_hidden <= 8) score += 3 * (Closeness(1) - Closeness(-1));
            return score * side;
        }

        /// <summary>Rewards pieces for being near something they can take, so a winning side goes and gets it.</summary>
        int Closeness(int side)
        {
            int sum = 0;
            for (int i = 0; i < DcRules.Cells; i++)
            {
                int a = _board[i];
                if (a == 0 || a == DcRules.Hidden || a > 0 != side > 0) continue;
                int type = Pieces.Type(a), nearest = 11;
                for (int j = 0; j < DcRules.Cells; j++)
                {
                    int d = _board[j];
                    if (d == 0 || d == DcRules.Hidden || d > 0 == side > 0) continue;
                    if (type != Pieces.Cannon && !DcRules.TakesAdjacent(type, Pieces.Type(d))) continue;
                    nearest = Math.Min(nearest, Distance[i * DcRules.Cells + j]);
                }
                sum += 11 - nearest;
            }
            return sum;
        }
    }
}
