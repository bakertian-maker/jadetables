namespace GameWeb.Games.Checkers;

public enum CcLevel { Beginner, Medium, Difficult }

/// <summary>
/// Computer players for Chinese Checkers.
/// <list type="bullet">
/// <item><b>Beginner</b> takes a move that looks good now, rather loosely.</item>
/// <item><b>Medium</b> also plans its own next move.</item>
/// <item><b>Difficult</b> plans further and expects the others to make good moves too.</item>
/// </list>
/// </summary>
public static class CcBot
{
    public static CcMove ChooseMove(CcGame g, CcLevel level = CcLevel.Medium, Random? rng = null)
    {
        if (g.IsOver) throw new InvalidOperationException("The game is over");
        return new Searcher(g, rng ?? Random.Shared).Root(level);
    }

    /// <summary>What it costs to have a marble on each hole, for a player from each point. Stragglers cost extra, and so do marbles off to the side.</summary>
    static readonly int[][] Cost = [.. Enumerable.Range(0, CcBoard.Points).Select(p => Enumerable.Range(0, CcBoard.Cells).Select(c =>
    {
        int d = CcBoard.ToTip[p][c];
        var h = CcBoard.Holes[CcBoard.Turn(c, (CcBoard.Points - p) % CcBoard.Points)];   // seen from point 0
        int side = CcBoard.PointOf[c] == CcBoard.Opposite(p) ? 0 : Math.Abs(h.X - h.Y);
        return 100 * d + 3 * d * d + 8 * side;
    }).ToArray())];

    sealed class Searcher
    {
        const int Win = 1_000_000, MaxDepth = 8;
        /// <summary>The limit on work per move, so that a room is never held up for long.</summary>
        const int MaxNodes = 9_000;
        /// <summary>Only the most promising moves are looked at in depth.</summary>
        const int Beam = 14;

        readonly CcGame _game;
        readonly Random _rng;
        readonly sbyte[] _board;
        readonly int[] _points;
        readonly int _me;
        /// <summary>Where each player's marbles are.</summary>
        readonly int[][] _marbles;
        /// <summary>The running total of <see cref="Cost"/> for each player.</summary>
        readonly int[] _cost;
        int _nodes;
        bool _stopped;

        readonly record struct Scored(CcMove Move, int Marble, int Gain);

        public Searcher(CcGame game, Random rng)
        {
            _game = game;
            _rng = rng;
            _board = game.Board.ToArray();
            _points = game.Points;
            _me = game.ToMove;
            _marbles = [.. Enumerable.Range(1, game.Players).Select(p =>
                Enumerable.Range(0, CcBoard.Cells).Where(c => _board[c] == p).ToArray())];
            _cost = [.. _marbles.Select((m, p) => m.Sum(c => Cost[_points[p]][c]))];
        }

        public CcMove Root(CcLevel level)
        {
            var moves = Moves(_me, int.MaxValue);
            if (moves.Count == 1) return moves[0].Move;
            foreach (var m in moves)
                if (WinsNow(m)) return m.Move;
            if (level == CcLevel.Beginner) return Best(moves, m => m.Gain + Settle(m), noise: 160);
            if (level == CcLevel.Medium) return Best(moves.Take(20), m => Solo(m, 1, 7), noise: 60);
            // Difficult. The more players, the less a long plan of its own survives until the next turn.
            return _game.Players switch
            {
                2 => Duel(moves),
                3 => Best(moves.Take(20), m => Solo(m, 3, 7), noise: 2),
                _ => Best(moves.Take(25), m => Crowd(m, 2, 10), noise: 2),
            };
        }

        CcMove Best(IEnumerable<Scored> moves, Func<Scored, double> score, int noise)
        {
            CcMove best = default;
            double top = double.NegativeInfinity;
            foreach (var m in moves)
            {
                double v = score(m) - Undoes(m.Move) + _rng.NextDouble() * noise;
                if (v > top) { top = v; best = m.Move; }
            }
            return best;
        }

        /// <summary>A penalty for taking back the player's own last move, so nobody shuffles to and fro.</summary>
        int Undoes(CcMove m) => _game.LastMoveBy(_me) is { } last && last.From == m.To && last.To == m.From ? 400 : 0;

        int Settle(Scored m)
        {
            Make(_me, m);
            int v = -Homing(_me);
            Unmake(_me, m);
            return v;
        }

        /// <summary>
        /// How well this move and a few more of the same player's can go, as if nobody else moved. Every position
        /// on the way counts, so that progress now beats the same progress later (plans get disturbed).
        /// </summary>
        int Solo(Scored m, int more, int width)
        {
            Make(_me, m);
            int here = Position(_me), best = here;
            if (IsHome(_me)) best = Win + more;   // the sooner the better
            else if (more > 0)
            {
                best = int.MinValue;
                foreach (var next in Moves(_me, width)) best = Math.Max(best, Solo(next, more - 1, width));
                best = best == int.MinValue ? here * (more + 1) : best > Win / 2 ? best : here + best;
            }
            Unmake(_me, m);
            return best;
        }

        /// <summary>
        /// Like <see cref="Solo"/>, but everyone else makes their biggest move in between, and what this move
        /// opens up for them counts against it.
        /// </summary>
        double Crowd(Scored m, int more, int width)
        {
            Make(_me, m);
            double value = Position(_me);
            if (IsHome(_me)) value = Win * (1 + more);   // the sooner the better
            else if (more > 0)
            {
                var replies = new List<(int Player, Scored Move)>();
                for (int i = 1; i < _game.Players; i++)
                {
                    int other = (_me + i) % _game.Players;
                    if (Moves(other, 1) is not [var reply]) continue;
                    value -= 0.3 * reply.Gain;
                    Make(other, reply);
                    replies.Add((other, reply));
                }
                double next = double.NegativeInfinity;
                foreach (var mine in Moves(_me, width)) next = Math.Max(next, Crowd(mine, more - 1, width));
                if (next > Win / 2) value = next;
                else if (next > double.NegativeInfinity) value = (value + next) / 2;
                for (int i = replies.Count - 1; i >= 0; i--) Unmake(replies[i].Player, replies[i].Move);
            }
            Unmake(_me, m);
            return value;
        }

        CcMove Duel(List<Scored> all)
        {
            var moves = all.Take(Beam + 6).ToList();
            var best = moves[0].Move;
            for (int depth = 1; depth <= MaxDepth; depth++)
            {
                int top = -2 * Win;
                Scored choice = moves[0];
                foreach (var m in moves)
                {
                    Make(_me, m);
                    int v = IsHome(_me) ? Win : -Negamax(1 - _me, depth, -2 * Win, -top, 1);
                    Unmake(_me, m);
                    if (_stopped) break;
                    v -= Undoes(m.Move);
                    if (v > top) { top = v; choice = m; }
                }
                if (top > -2 * Win) best = choice.Move;   // the last round's best is tried first, so a round cut short still counts
                if (_stopped || Math.Abs(top) > Win / 2) break;
                moves.Remove(choice);
                moves.Insert(0, choice);
            }
            return best;
        }

        int Negamax(int player, int depth, int alpha, int beta, int ply)
        {
            if (++_nodes >= MaxNodes) _stopped = true;
            if (_stopped) return 0;
            if (IsHome(1 - player)) return -Win + ply;
            if (depth == 0) return Position(player) - Position(1 - player);
            int best = -2 * Win;
            foreach (var m in Moves(player, Beam))
            {
                Make(player, m);
                int v = IsHome(player) ? Win - ply : -Negamax(1 - player, depth - 1, -beta, -alpha, ply + 1);
                Unmake(player, m);
                if (_stopped) return 0;
                if (v > best) best = v;
                if (v > alpha) alpha = v;
                if (alpha >= beta) break;
            }
            return best == -2 * Win ? Position(player) - Position(1 - player) : best;
        }

        /// <summary>A player's moves, the biggest gains first, at most <paramref name="width"/> of them.</summary>
        List<Scored> Moves(int player, int width)
        {
            var list = new List<Scored>(64);
            Span<int> found = stackalloc int[CcBoard.Cells + 6];
            var cost = Cost[_points[player]];
            var marbles = _marbles[player];
            for (int i = 0; i < marbles.Length; i++)
            {
                int from = marbles[i], n = CcBoard.Destinations(_board, _points[player], from, found);
                for (int j = 0; j < n; j++) list.Add(new(new(from, found[j]), i, cost[from] - cost[found[j]]));
            }
            if (player == _me && width == int.MaxValue) Shuffle(list);
            list.Sort((a, b) => b.Gain.CompareTo(a.Gain));
            if (list.Count > width) list.RemoveRange(width, list.Count - width);
            return list;
        }

        void Shuffle(List<Scored> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        void Make(int player, Scored m)
        {
            _board[m.Move.From] = 0;
            _board[m.Move.To] = (sbyte)(player + 1);
            _marbles[player][m.Marble] = m.Move.To;
            _cost[player] -= m.Gain;
        }

        void Unmake(int player, Scored m)
        {
            _board[m.Move.To] = 0;
            _board[m.Move.From] = (sbyte)(player + 1);
            _marbles[player][m.Marble] = m.Move.From;
            _cost[player] += m.Gain;
        }

        bool WinsNow(Scored m)
        {
            Make(_me, m);
            bool wins = IsHome(_me);
            Unmake(_me, m);
            return wins;
        }

        bool IsHome(int player)
        {
            bool mine = false;
            foreach (var c in CcBoard.PointCells[CcBoard.Opposite(_points[player])])
            {
                if (_board[c] == 0) return false;
                mine |= _board[c] == player + 1;
            }
            return mine;
        }

        int Position(int player) => -_cost[player] - Homing(player);

        /// <summary>Near the end, the last marbles must find the holes that are still open, which may be round a corner.</summary>
        int Homing(int player)
        {
            int goal = CcBoard.Opposite(_points[player]), outside = 0;
            foreach (var c in _marbles[player])
                if (CcBoard.PointOf[c] != goal) outside++;
            if (outside is 0 or > 4) return 0;
            int sum = 0;
            foreach (var c in _marbles[player])
            {
                if (CcBoard.PointOf[c] == goal) continue;
                int nearest = 20;
                foreach (var hole in CcBoard.PointCells[goal])
                    if (_board[hole] == 0) nearest = Math.Min(nearest, CcBoard.Distance(c, hole));
                sum += 60 * nearest;
            }
            return sum;
        }
    }
}
