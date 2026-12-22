namespace GameWeb.Games.Jungle;

public enum JgLevel { Beginner, Medium, Difficult }

/// <summary>
/// Computer players for Jungle Chess.
/// <list type="bullet">
/// <item><b>Beginner</b> looks at its own move, and only half the time at your reply.</item>
/// <item><b>Medium</b> looks two moves ahead, with some looseness.</item>
/// <item><b>Difficult</b> searches as deep as a fixed amount of work allows.</item>
/// </list>
/// </summary>
public static class JgBot
{
    public static JgMove ChooseMove(JgGame g, JgLevel level = JgLevel.Medium, Random? rng = null)
    {
        rng ??= Random.Shared;
        var legal = g.LegalMoves();
        if (legal.Count == 0) throw new InvalidOperationException("The game is over");
        return legal.Count == 1 ? legal[0] : new Searcher(g, rng).Root(legal, level);
    }

    /// <summary>What a piece is worth, by rank. The rat threatens the elephant and blocks the river.</summary>
    static readonly int[] Value = [0, 400, 200, 260, 320, 480, 820, 900, 1000];

    /// <summary>Steps from each cell to the den that a side (index 0 Blue, 1 Red) is attacking.</summary>
    static readonly int[][] ToDen = [.. new[] { -1, 1 }.Select(sign => Enumerable.Range(0, JgRules.Cells).Select(c =>
        Math.Abs(JgRules.Row(c) - JgRules.Row(JgRules.DenOf(-sign))) + Math.Abs(JgRules.Col(c) - 3)).ToArray())];

    sealed class Searcher(JgGame game, Random rng)
    {
        const int Win = 1_000_000;
        /// <summary>The limit on work per move, so that a room is never held up for long.</summary>
        const int MaxNodes = 120_000;
        const int MaxPly = 40, TableSize = 1 << 15;
        /// <summary>How far behind the computer must be to prefer a draw.</summary>
        const int DrawDislike = 150;

        enum Bound : byte { None, Exact, Lower, Upper }
        record struct Entry(ulong Key, int Score, sbyte Depth, Bound Bound, JgMove Best);

        readonly sbyte[] _board = game.Board.ToArray();
        readonly int _me = JgRules.Sign(game.ToMove);
        readonly JgMove[][] _moves = [.. Enumerable.Range(0, MaxPly + 1).Select(_ => new JgMove[JgRules.MaxMoves])];
        readonly ulong[] _path = new ulong[MaxPly + 2];
        Entry[] _table = [];
        ulong _hash = JgRules.Hash(game.Board, JgRules.Sign(game.ToMove));
        int _nodes;
        bool _stopped;

        public JgMove Root(List<JgMove> legal, JgLevel level)
        {
            // Never dawdle when the den is open.
            foreach (var m in legal)
                if (m.To == JgRules.DenOf(-_me)) return m;
            _path[0] = _hash;
            var moves = legal.ToArray();
            rng.Shuffle(moves);   // so that equally good moves vary
            if (level == JgLevel.Beginner) return Loose(moves, rng.NextDouble() < 0.5 ? 0 : 1, noise: 160);
            _table = new Entry[TableSize];
            if (level == JgLevel.Medium) return Loose(moves, 2, noise: 60);

            var best = moves[0];
            for (int depth = 1; depth < 30; depth++)
            {
                int top = -2 * Win;
                var choice = best;
                foreach (var m in moves)
                {
                    int v = RootValue(m, depth, -2 * Win, -top);
                    if (_stopped) break;
                    if (v > top) { top = v; choice = m; }
                }
                // The first move tried is the last round's best, so a round cut short is still worth using.
                if (top > -2 * Win) best = choice;
                if (_stopped || Math.Abs(top) > Win / 2) break;
                moves = [best, .. moves.Where(m => m != best)];
            }
            return best;
        }

        /// <summary>The best move after adding a random amount to each score.</summary>
        JgMove Loose(JgMove[] moves, int depth, int noise)
        {
            var best = moves[0];
            double top = double.NegativeInfinity;
            foreach (var m in moves)
            {
                double v = RootValue(m, depth, -2 * Win, 2 * Win) + rng.NextDouble() * noise;
                if (v > top) { top = v; best = m; }
            }
            return best;
        }

        int RootValue(JgMove m, int depth, int alpha, int beta)
        {
            var taken = Make(m, _me);
            // The third time round is a draw, and the second a step towards one.
            int seen = game.TimesSeen(_hash);
            int v = seen >= 2 ? -DrawDislike : -Negamax(-_me, depth, alpha, beta, 1);
            if (seen == 1) v = Math.Min(v, -DrawDislike / 2);
            Unmake(m, taken, _me);
            return v;
        }

        sbyte Make(JgMove m, int side)
        {
            var taken = _board[m.To];
            var piece = _board[m.From];
            if (taken != 0) _hash ^= JgRules.Key(taken, m.To);
            _hash ^= JgRules.Key(piece, m.From) ^ JgRules.Key(piece, m.To) ^ JgRules.BlueToMove;
            _board[m.To] = piece;
            _board[m.From] = 0;
            return taken;
        }

        void Unmake(JgMove m, sbyte taken, int side)
        {
            var piece = _board[m.To];
            if (taken != 0) _hash ^= JgRules.Key(taken, m.To);
            _hash ^= JgRules.Key(piece, m.From) ^ JgRules.Key(piece, m.To) ^ JgRules.BlueToMove;
            _board[m.From] = piece;
            _board[m.To] = taken;
        }

        int Negamax(int side, int depth, int alpha, int beta, int ply)
        {
            if (++_nodes >= MaxNodes) _stopped = true;
            if (_stopped) return 0;
            if (_board[JgRules.DenOf(side)] != 0) return -Win + ply;   // the enemy is in the den

            bool quiet = depth <= 0;
            _path[ply] = _hash;
            if (!quiet)
            {
                for (int i = ply - 2; i >= 0; i -= 2)
                    if (_path[i] == _hash) return side == _me ? -DrawDislike : DrawDislike;
            }

            ref var entry = ref _none;
            JgMove first = default;
            if (!quiet && _table.Length > 0)
            {
                entry = ref _table[(int)(_hash & (TableSize - 1))];
                if (entry.Key == _hash && entry.Bound != Bound.None)
                {
                    first = entry.Best;
                    int s = entry.Score;
                    if (entry.Depth >= depth && Math.Abs(s) < Win / 2
                        && (entry.Bound == Bound.Exact || (entry.Bound == Bound.Lower && s >= beta) || (entry.Bound == Bound.Upper && s <= alpha)))
                        return s;
                }
            }

            int best = -Win + ply, original = alpha;
            if (quiet || ply >= MaxPly)
            {
                best = Evaluate(side);
                if (best >= beta || ply >= MaxPly) return best;
                alpha = Math.Max(alpha, best);
            }
            var moves = _moves[ply];
            int count = JgRules.SideMoves(_board, side, moves, forcingOnly: quiet);
            if (count == 0) return best;

            Span<int> order = stackalloc int[count];
            var attack = ToDen[side > 0 ? 1 : 0];
            for (int i = 0; i < count; i++)
            {
                var m = moves[i];
                int target = Math.Abs(_board[m.To]);
                order[i] = m == first ? 1_000_000
                    : m.To == JgRules.DenOf(-side) ? 900_000
                    : target != 0 ? 10_000 + Value[target] * 8 - Value[Math.Abs(_board[m.From])] / 8
                    : (attack[m.From] - attack[m.To]) * 10 - attack[m.To];
            }
            JgMove bestMove = default;
            for (int i = 0; i < count; i++)
            {
                int pick = i;
                for (int j = i + 1; j < count; j++)
                    if (order[j] > order[pick]) pick = j;
                (moves[i], moves[pick]) = (moves[pick], moves[i]);
                (order[i], order[pick]) = (order[pick], order[i]);
                var m = moves[i];
                var taken = Make(m, side);
                int v = -Negamax(-side, depth - 1, -beta, -alpha, ply + 1);
                Unmake(m, taken, side);
                if (_stopped) return 0;
                if (v > best) { best = v; bestMove = m; }
                if (v > alpha) alpha = v;
                if (alpha >= beta) break;
            }
            if (!quiet && _table.Length > 0)
                entry = new(_hash, best, (sbyte)depth, best >= beta ? Bound.Lower : best > original ? Bound.Exact : Bound.Upper, bestMove);
            return best;
        }

        Entry _none;

        int Evaluate(int side)
        {
            int score = 0, redNearest = 20, blueNearest = 20;
            bool redElephant = false, blueElephant = false, redRat = false, blueRat = false;
            for (int c = 0; c < JgRules.Cells; c++)
            {
                int p = _board[c];
                if (p == 0) continue;
                int type = Math.Abs(p), dist = ToDen[p > 0 ? 1 : 0][c];
                // Strong pieces should press forward; anything close to the den is a threat.
                int v = Value[type] + (type >= (int)JgAnimal.Leopard ? 9 : 5) * (12 - dist);
                if (p > 0)
                {
                    score += v;
                    redNearest = Math.Min(redNearest, dist);
                    redElephant |= type == 8;
                    redRat |= type == 1;
                }
                else
                {
                    score -= v;
                    blueNearest = Math.Min(blueNearest, dist);
                    blueElephant |= type == 8;
                    blueRat |= type == 1;
                }
            }
            score += Threat(redNearest) - Threat(blueNearest);
            // With no elephant to hunt a rat is worth less; with no rat to fear an elephant is worth more.
            if (redRat && !blueElephant) score -= 150;
            if (blueRat && !redElephant) score += 150;
            if (redElephant && !blueRat) score += 120;
            if (blueElephant && !redRat) score -= 120;
            return score * side;
        }

        static int Threat(int distance) => distance switch { <= 2 => 120, 3 => 60, 4 => 25, _ => 0 };
    }
}
