namespace GameWeb.Games.Junqi;

/// <summary>
/// Computer player for hidden Junqi. It plays fair: it never reads the opponent's piece types, only
/// what a human could know (where each piece started, whether it has moved, which battles it won or
/// lost, and a shown flag), and from that keeps a list of what each hidden piece could still be.
/// Each move is scored by the expected gain of any battle, the danger at the destination, progress
/// towards the enemy's back rows, and a little randomness.
/// </summary>
public static class JqBot
{
    const int All = (1 << 12) - 1;
    const int Movable = All & ~((1 << (int)JqType.Flag) | (1 << (int)JqType.Mine));

    public static double Value(JqType t) => t switch
    {
        JqType.Marshal => 10, JqType.Corps => 8, JqType.Division => 6.5, JqType.Brigade => 5,
        JqType.Regiment => 4, JqType.Battalion => 3, JqType.Company => 2, JqType.Platoon => 1.5,
        JqType.Engineer => 3, JqType.Bomb => 5, JqType.Mine => 2.5, _ => 0,
    };

    static int Bit(JqType t) => 1 << (int)t;

    /// <summary>For each enemy piece id: the types it could still be, as a bit mask.</summary>
    public static Dictionary<int, int> Beliefs(JqGame g, JqSide me)
    {
        var enemy = JqBoard.Other(me);
        var possible = new Dictionary<int, int>();
        foreach (var p in g.Pieces.Where(p => p.Side == enemy))
        {
            int mask = 0;
            foreach (var t in JqBoard.Types)
                if (JqBoard.CanStartAt(t, enemy, p.StartCell)) mask |= Bit(t);
            if (p.HasMoved) mask &= Movable;
            possible[p.Id] = mask;
        }
        foreach (var h in g.History)
        {
            if (h.DefenderId < 0) continue;
            if (h.Side == enemy && h.Outcome == JqOutcome.AttackerWins)
            {
                var ours = g.Piece(h.DefenderId).Type;
                possible[h.AttackerId] &= ours == JqType.Mine ? Bit(JqType.Engineer) : Stronger(ours);
            }
            else if (h.Side == me && h.Outcome == JqOutcome.DefenderWins)
            {
                var ours = g.Piece(h.AttackerId).Type;
                int survivors = Stronger(ours);
                if (ours != JqType.Engineer) survivors |= Bit(JqType.Mine);
                possible[h.DefenderId] &= survivors;
            }
        }
        if (g.FlagShown[(int)enemy])
        {
            int flagCell = g.FlagCell(enemy);
            foreach (var id in possible.Keys.ToList())
                possible[id] &= ~(Bit(JqType.Marshal) | Bit(JqType.Flag));
            if (flagCell >= 0) possible[g.At(flagCell)!.Id] = Bit(JqType.Flag);
        }
        foreach (var id in possible.Keys.ToList())
            if (possible[id] == 0) possible[id] = All;   // should not happen; stay safe
        return possible;
    }

    static int Stronger(JqType t)
    {
        int mask = 0;
        foreach (var x in JqBoard.Types)
            if (JqBoard.Rank(x) > JqBoard.Rank(t)) mask |= Bit(x);
        return mask;
    }

    /// <summary>The chance of each type for a piece with these possibilities, weighted by how many a side starts with.</summary>
    static List<(JqType Type, double P)> Distribution(int mask, int filter = All)
    {
        mask &= filter;
        var list = new List<(JqType, double)>();
        double total = 0;
        foreach (var t in JqBoard.Types)
            if ((mask & Bit(t)) != 0) total += JqBoard.StartCount(t);
        if (total == 0) return list;
        foreach (var t in JqBoard.Types)
            if ((mask & Bit(t)) != 0) list.Add((t, JqBoard.StartCount(t) / total));
        return list;
    }

    /// <summary>Where a piece on this cell could move if it were an ordinary piece (board occupancy only).</summary>
    static IEnumerable<int> Reach(JqGame g, int from)
    {
        var side = g.At(from)!.Side;
        foreach (var n in JqBoard.Roads(from))
            if (g.At(n) is not { } q || q.Side != side) yield return n;
        if (!JqBoard.IsRail(from)) yield break;
        foreach (var (dr, dc) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
        {
            int c = from;
            while (true)
            {
                int r = JqBoard.Row(c) + dr, col = JqBoard.Col(c) + dc;
                if (r is < 0 or >= JqBoard.Rows || col is < 0 or >= JqBoard.Cols) break;
                int n = JqBoard.Cell(r, col);
                if (!JqBoard.Rails(c).Contains(n)) break;
                if (g.At(n) is { } q) { if (q.Side != side) yield return n; break; }
                yield return n;
                c = n;
            }
        }
    }

    public static JqMove? ChooseMove(JqGame g, JqSide me, Random? rng = null)
    {
        rng ??= Random.Shared;
        var moves = g.LegalMoves(me).ToList();
        if (moves.Count == 0) return null;
        var enemy = JqBoard.Other(me);
        var beliefs = Beliefs(g, me);

        // Which enemy pieces could reach each cell next turn.
        var threats = new Dictionary<int, List<int>>();
        for (int c = 0; c < JqBoard.Cells; c++)
            if (g.At(c) is { } p && p.Side == enemy && !JqBoard.IsHq(c) && (beliefs[p.Id] & Movable) != 0)
                foreach (var to in Reach(g, c))
                {
                    if (!threats.TryGetValue(to, out var list)) threats[to] = list = [];
                    list.Add(p.Id);
                }

        int ourFlag = g.FlagCell(me);
        var flagGuards = ourFlag < 0 ? [] : JqBoard.Roads(ourFlag).Append(ourFlag).ToHashSet();
        var flagThreats = new HashSet<int>();
        foreach (var cell in flagGuards)
            if (threats.TryGetValue(cell, out var ids)) flagThreats.UnionWith(ids);

        var last = g.History.LastOrDefault(h => h.Side == me);
        // Enemy pieces that have never moved in their back two rows may be mines: engineers go after them.
        var mineSuspects = Enumerable.Range(0, JqBoard.Cells)
            .Where(c => g.At(c) is { } p && p.Side == enemy && (beliefs[p.Id] & Bit(JqType.Mine)) != 0).ToList();

        double Danger(int cell, JqType ours)
        {
            if (JqBoard.IsCamp(cell) || !threats.TryGetValue(cell, out var ids)) return 0;
            double worst = 0;
            foreach (var id in ids)
            {
                double loss = 0;
                foreach (var (t, p) in Distribution(beliefs[id], Movable))
                    loss += JqGame.Battle(t, ours) switch
                    {
                        JqOutcome.AttackerWins => p * Value(ours),
                        JqOutcome.BothRemoved => p * Math.Max(0, Value(ours) - Value(t)),
                        _ => 0,
                    };
                worst = Math.Max(worst, loss);
            }
            return worst;
        }

        int Depth(int cell) => me == JqSide.Red ? 11 - JqBoard.Row(cell) : JqBoard.Row(cell);
        int Dist(int a, int b) => Math.Abs(JqBoard.Row(a) - JqBoard.Row(b)) + Math.Abs(JqBoard.Col(a) - JqBoard.Col(b));

        // The longer nothing happens, the harder it pushes, so games don't fizzle out.
        double push = 1 + g.MovesSinceBattle / 12.0;
        // The enemy flag is in one of its headquarters.
        var flagTargets = Enumerable.Range(0, JqBoard.Cells)
            .Where(c => JqBoard.IsHq(c) && g.At(c) is { } p && p.Side == enemy && (beliefs[p.Id] & Bit(JqType.Flag)) != 0).ToList();

        JqMove best = moves[0];
        double bestScore = double.MinValue;
        foreach (var m in moves)
        {
            var piece = g.At(m.From)!;
            var ours = piece.Type;
            double score = 0;
            if (g.At(m.To) is { } target)
            {
                double win = 0;
                foreach (var (t, p) in Distribution(beliefs[target.Id]))
                {
                    var o = JqGame.Battle(ours, t);
                    score += o switch
                    {
                        JqOutcome.FlagCaptured => p * 1000,
                        JqOutcome.AttackerWins => p * Value(t),
                        JqOutcome.DefenderWins => -p * Value(ours),
                        _ => p * (Value(t) - Value(ours)),
                    };
                    if (o is JqOutcome.AttackerWins) win += p;
                }
                score -= win * Danger(m.To, ours) * 0.7;
                if (flagThreats.Contains(target.Id)) score += 6;
                score += 0.15 * (push - 1);
            }
            else
            {
                double drive = ours switch
                {
                    JqType.Marshal => 0.12, JqType.Corps or JqType.Division => 0.22,
                    JqType.Bomb or JqType.Engineer => 0.15, _ => 0.35,
                };
                score += drive * push * (Depth(m.To) - Depth(m.From));
                if (flagTargets.Count > 0 && ours is not (JqType.Marshal or JqType.Corps))
                    score += 0.2 * push * (flagTargets.Min(c => Dist(m.From, c)) - flagTargets.Min(c => Dist(m.To, c)));
                score += 0.8 * (Danger(m.From, ours) - Danger(m.To, ours));
                if (JqBoard.IsCamp(m.To) && JqBoard.HalfOf(m.To) == enemy) score += 0.3;
                if (ours == JqType.Engineer && mineSuspects.Count > 0)
                {
                    score += 0.15 * (mineSuspects.Min(c => Dist(m.From, c)) - mineSuspects.Min(c => Dist(m.To, c)));
                }
                // Keep a guard near our own flag when it is threatened.
                if (flagThreats.Count > 0 && flagGuards.Contains(m.From)) score -= 1.5;
            }
            if (last is not null && last.From == m.To && last.To == m.From) score -= 1.2;
            score += rng.NextDouble() * 0.4;
            if (score > bestScore) { bestScore = score; best = m; }
        }
        return best;
    }
}
