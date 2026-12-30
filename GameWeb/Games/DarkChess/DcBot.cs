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
        const int MaxPly = 40, MaxDepth = 24;
        /// <summary>How far behind a player must be to prefer a draw: about a chariot and an elephant.</summary>
        const int DrawDislike = 270;
        const int TableSize = 1 << 14;

        enum Bound : byte { None, Exact, Lower, Upper }
        record struct Entry(ulong Key, int Score, sbyte Depth, Bound Bound, DcMove Best);

        /// <summary>A random number for each piece (+ 7, face down last) on each square.</summary>
        static readonly ulong[] Keys = MakeKeys();
        const int HiddenKey = 15;
        const ulong OtherToMove = 0x9E3779B97F4A7C15;

        static ulong[] MakeKeys()
        {
            var keys = new ulong[16 * DcRules.Cells];
            var random = new Random(20260101);
            for (int i = 0; i < keys.Length; i++) keys[i] = (ulong)random.NextInt64() << 1 ^ (ulong)random.NextInt64();
            return keys;
        }

        static ulong Key(int piece, int cell) => Keys[(piece == DcRules.Hidden ? HiddenKey : piece + 7) * DcRules.Cells + cell];

        static ulong HashOf(DcGame game)
        {
            ulong hash = 0;
            var board = game.VisibleBoard();
            for (int c = 0; c < board.Length; c++)
                if (board[c] != 0) hash ^= Key(board[c], c);
            return hash;
        }

        readonly sbyte[] _board = game.VisibleBoard();
        /// <summary>Pieces not turned over yet, by piece + 7.</summary>
        readonly int[] _unseen = CountUnseen(game);
        /// <summary>Pieces still in the game, by piece + 7: face up or not. Only captures change this.</summary>
        readonly int[] _alive = CountAlive(game);
        /// <summary>Half-moves since a capture or a flip, on the way to the draw limit.</summary>
        int _since = game.SinceProgress;
        ulong _hash = HashOf(game);
        /// <summary>The positions on the way to the one being searched, to notice going round in circles.</summary>
        readonly ulong[] _path = new ulong[MaxPly + 2];
        readonly Entry[] _table = new Entry[level == DcLevel.Difficult ? TableSize : 0];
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

            _path[0] = _hash;
            var moves = legal.Where(m => !m.IsFlip).ToArray();
            rng.Shuffle(moves);   // so that equally good moves vary
            var flips = legal.Where(m => m.IsFlip).ToArray();
            rng.Shuffle(flips);
            // Turning over is averaged over many pieces, so it is searched less deeply, and first of all.
            var (flip, flipTop) = BestFlip(flips, 0);
            var best = moves.Length > 0 ? moves[0] : flip;
            for (int depth = 1; depth <= MaxDepth; depth++)
            {
                if (flips.Length > 0 && depth is 3 or 4)
                {
                    var (better, top2) = BestFlip(flips, depth - 2);
                    if (_nodes < MaxNodes) (flip, flipTop) = (better, top2);
                }
                double top = flipTop;
                var choice = flip;
                foreach (var m in moves)
                {
                    double v = MoveValue(m, depth, (int)Math.Max(top, -2 * Win));
                    if (_nodes >= MaxNodes) break;
                    if (v > top) { top = v; choice = m; }
                    // The first move tried is the last round's best, so a round cut short is still worth using.
                    best = choice;
                }
                if (moves.Length == 0) best = flip;
                if (_nodes >= MaxNodes || Math.Abs(top) > Win / 2) break;
                if (!choice.IsFlip) moves = [choice, .. moves.Where(m => m != choice)];
            }
            return best;
        }

        (DcMove Flip, double Value) BestFlip(DcMove[] flips, int depth)
        {
            DcMove best = default;
            double top = -2 * Win;
            foreach (var f in flips)
            {
                double v = FlipValue(f.From, depth);
                if (_nodes >= MaxNodes) break;
                if (v > top) { top = v; best = f; }
            }
            return (best, top);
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

        double MoveValue(DcMove m, int depth, int alpha = -2 * Win)
        {
            if (level != DcLevel.Beginner)
            {
                // The third time round is a draw, and the second a step towards one. Going round in circles makes a
                // dull game, so only a player who is clearly losing should want it.
                int seen = game.TimesSeenAfter(m);
                if (seen >= 2) return -DrawDislike;
                if (seen == 1) return Math.Min(Search(m, depth, alpha) - DrawDislike / 2.0, -DrawDislike / 2.0);
            }
            return Search(m, depth, alpha);
        }

        int Search(DcMove m, int depth, int alpha)
        {
            int since = _since;
            var taken = Make(m);
            int v = _careless ? Evaluate(me) : -Negamax(-me, depth, -Win * 2, -alpha, 1);
            Unmake(m, taken, since);
            return v;
        }

        /// <summary>The average result of turning this piece over, weighted by how many of each piece are unseen.</summary>
        double FlipValue(int cell, int depth)
        {
            double sum = 0;
            int count = 0, since = _since;
            _since = 0;
            _hidden--;
            _hash ^= Key(DcRules.Hidden, cell) ^ OtherToMove;
            for (int i = 0; i < _unseen.Length; i++)
            {
                int n = _unseen[i];
                if (n == 0) continue;
                _board[cell] = (sbyte)(i - 7);
                _hash ^= Key(i - 7, cell);
                _unseen[i]--;
                sum += n * (double)(_careless ? Evaluate(me) : -Negamax(-me, depth, -Win * 2, Win * 2, 1));
                _unseen[i]++;
                _hash ^= Key(i - 7, cell);
                count += n;
            }
            _board[cell] = DcRules.Hidden;
            _hidden++;
            _hash ^= Key(DcRules.Hidden, cell) ^ OtherToMove;
            _since = since;
            return sum / count;
        }

        sbyte Make(DcMove m)
        {
            var taken = _board[m.To];
            var piece = _board[m.From];
            _board[m.To] = piece;
            _board[m.From] = 0;
            _hash ^= Key(piece, m.From) ^ Key(piece, m.To) ^ OtherToMove;
            _since++;
            if (taken != 0)
            {
                _alive[taken + 7]--;
                _hash ^= Key(taken, m.To);
                _since = 0;
            }
            return taken;
        }

        void Unmake(DcMove m, sbyte taken, int since)
        {
            var piece = _board[m.To];
            _board[m.From] = piece;
            _board[m.To] = taken;
            _hash ^= Key(piece, m.From) ^ Key(piece, m.To) ^ OtherToMove;
            _since = since;
            if (taken != 0)
            {
                _alive[taken + 7]++;
                _hash ^= Key(taken, m.To);
            }
        }

        int Negamax(int side, int depth, int alpha, int beta, int ply)
        {
            _nodes++;
            bool quiet = depth <= 0;
            _path[ply] = _hash;
            ref var entry = ref _none;
            DcMove first = default;
            if (!quiet && _table.Length > 0)
            {
                int draw = side == me ? -DrawDislike : DrawDislike;
                if (_since >= DcGame.NoProgressLimit) return draw;
                for (int i = ply - 2; i >= 0 && ply - i <= _since; i -= 2)
                    if (_path[i] == _hash) return draw;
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
            int original = alpha;
            DcMove bestMove = default;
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
            for (int i = 0; i < count; i++) gains[i] = moves[i] == first && first != default ? int.MaxValue : Gain(moves[i]);
            for (int i = 0; i < count; i++)
            {
                // The best capture that is left (quiet moves keep their order).
                int pick = i;
                for (int j = i + 1; j < count; j++)
                    if (gains[j] > gains[pick]) pick = j;
                (moves[i], moves[pick]) = (moves[pick], moves[i]);
                (gains[i], gains[pick]) = (gains[pick], gains[i]);
                var m = moves[i];
                int since = _since;
                var taken = Make(m);
                int v = -Negamax(-side, depth - 1, -beta, -alpha, ply + 1);
                Unmake(m, taken, since);
                if (_nodes >= MaxNodes && _table.Length > 0) return best;
                if (v > best) { best = v; bestMove = m; }
                if (v > alpha) alpha = v;
                if (alpha >= beta) break;
            }
            if (!quiet && _table.Length > 0)
                entry = new(_hash, best, (sbyte)depth, best >= beta ? Bound.Lower : best > original ? Bound.Exact : Bound.Upper, bestMove);
            return best;
        }

        Entry _none;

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
            Span<int> targets = stackalloc int[16], types = stackalloc int[16];
            int count = 0, sum = 0;
            for (int j = 0; j < DcRules.Cells; j++)
            {
                int d = _board[j];
                if (d == 0 || d == DcRules.Hidden || d > 0 == side > 0) continue;
                targets[count] = j;
                types[count++] = Pieces.Type(d);
            }
            for (int i = 0; i < DcRules.Cells; i++)
            {
                int a = _board[i];
                if (a == 0 || a == DcRules.Hidden || a > 0 != side > 0) continue;
                int type = Pieces.Type(a), nearest = 11;
                for (int j = 0; j < count; j++)
                    if (type == Pieces.Cannon || DcRules.TakesAdjacent(type, types[j]))
                        nearest = Math.Min(nearest, Distance[i * DcRules.Cells + targets[j]]);
                sum += 11 - nearest;
            }
            return sum;
        }
    }
}
