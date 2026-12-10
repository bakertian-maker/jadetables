namespace GameWeb.Games.Junqi;

public enum JqLevel { Beginner, Medium, Difficult }

/// <summary>
/// Computer player for hidden Junqi. It plays fair: it never reads the opponent's piece types, only
/// what a human could know (where each piece started, whether it has moved, how each of its battles
/// ended, and a shown flag), and from that keeps a list of what each hidden piece could still be.
/// Each move is scored by the expected gain of any battle, the danger at the destination, progress
/// towards the enemy's back rows, and some randomness.
///
/// Beginner forgets what battles showed, barely looks for danger and plays loosely. Medium uses
/// everything it has seen. Difficult also balances its guesses against how many of each piece the
/// opponent has (so finding their marshal tells it about every other piece), and checks that no
/// move lets an enemy piece through to its flag.
/// </summary>
public static class JqBot
{
    const int All = (1 << 12) - 1;
    const int Movable = All & ~((1 << (int)JqType.Flag) | (1 << (int)JqType.Mine));
    const int EngineerBit = 1 << (int)JqType.Engineer;

    sealed record Style(double Noise, double DangerWeight, bool UseBattles, bool Balanced, bool GuardFlag);

    static Style StyleFor(JqLevel level) => level switch
    {
        JqLevel.Beginner => new(Noise: 1.4, DangerWeight: 0.35, UseBattles: false, Balanced: false, GuardFlag: false),
        JqLevel.Medium => new(Noise: 0.4, DangerWeight: 0.8, UseBattles: true, Balanced: false, GuardFlag: false),
        _ => new(Noise: 0.15, DangerWeight: 1.0, UseBattles: true, Balanced: true, GuardFlag: true),
    };

    public static double Value(JqType t) => t switch
    {
        JqType.Marshal => 10, JqType.Corps => 8, JqType.Division => 6.5, JqType.Brigade => 5,
        JqType.Regiment => 4, JqType.Battalion => 3, JqType.Company => 2, JqType.Platoon => 1.5,
        JqType.Engineer => 3, JqType.Bomb => 5, JqType.Mine => 2.5, _ => 0,
    };

    static int Bit(JqType t) => 1 << (int)t;

    /// <summary>For each enemy piece id (alive or not): the types it could still be, as a bit mask.</summary>
    public static Dictionary<int, int> Beliefs(JqGame g, JqSide me, bool useBattles = true)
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
        if (useBattles)
        {
            // Every battle tells us which types would have given that result against our known piece.
            foreach (var h in g.History)
            {
                if (h.DefenderId < 0 || h.Outcome == JqOutcome.FlagCaptured) continue;
                if (h.Side == enemy)
                {
                    var ours = g.Piece(h.DefenderId).Type;
                    int allowed = 0;
                    foreach (var t in JqBoard.Types)
                        if (JqGame.Battle(t, ours) == h.Outcome) allowed |= Bit(t);
                    possible[h.AttackerId] &= allowed & Movable;
                }
                else
                {
                    var ours = g.Piece(h.AttackerId).Type;
                    int allowed = 0;
                    foreach (var t in JqBoard.Types)
                        if (JqGame.Battle(ours, t) == h.Outcome) allowed |= Bit(t);
                    possible[h.DefenderId] &= allowed;
                }
            }
        }
        if (g.FlagShown[(int)enemy])
        {
            int flagCell = g.FlagCell(enemy);
            foreach (var id in possible.Keys.ToList())
                possible[id] &= ~Bit(JqType.Flag);
            // The marshal is gone: the piece that took it out is known to be dead, but which one it was
            // may be unclear, so only the flag is pinned down.
            if (flagCell >= 0) possible[g.At(flagCell)!.Id] = Bit(JqType.Flag);
        }
        foreach (var id in possible.Keys.ToList())
            if (possible[id] == 0) possible[id] = All;   // should not happen; stay safe
        return possible;
    }

    /// <summary>
    /// How likely each type is for each enemy piece. Simple: each piece on its own, weighted by how many
    /// of each type a side has. Balanced: the guesses for all 25 pieces together must add up to the
    /// real numbers of each type (iterative scaling), so what is known about one piece informs the rest.
    /// </summary>
    static Dictionary<int, double[]> Chances(Dictionary<int, int> masks, bool balanced)
    {
        var result = new Dictionary<int, double[]>();
        foreach (var (id, mask) in masks)
        {
            var w = new double[12];
            foreach (var t in JqBoard.Types)
                if ((mask & Bit(t)) != 0) w[(int)t] = JqBoard.StartCount(t);
            result[id] = w;
        }
        if (balanced)
        {
            for (int iter = 0; iter < 40; iter++)
            {
                foreach (var w in result.Values) Normalize(w);
                for (int t = 0; t < 12; t++)
                {
                    double column = result.Values.Sum(w => w[t]);
                    if (column <= 0) continue;
                    double scale = JqBoard.StartCount((JqType)t) / column;
                    foreach (var w in result.Values) w[t] *= scale;
                }
            }
        }
        foreach (var w in result.Values) Normalize(w);
        return result;
    }

    static void Normalize(double[] w)
    {
        double sum = w.Sum();
        if (sum <= 0) return;
        for (int i = 0; i < w.Length; i++) w[i] /= sum;
    }

    /// <summary>Cells an ordinary piece on <paramref name="from"/> could reach, given who stands where.</summary>
    static IEnumerable<int> Reach(int?[] side, int from, bool engineer)
    {
        var mine = side[from];
        foreach (var n in JqBoard.Roads(from))
            if (side[n] != mine) yield return n;
        if (!JqBoard.IsRail(from)) yield break;
        if (engineer)
        {
            var seen = new HashSet<int> { from };
            var queue = new Queue<int>([from]);
            while (queue.Count > 0)
            {
                int c = queue.Dequeue();
                foreach (var n in JqBoard.Rails(c))
                {
                    if (!seen.Add(n)) continue;
                    if (side[n] is null) { yield return n; queue.Enqueue(n); }
                    else if (side[n] != mine) yield return n;
                }
            }
            yield break;
        }
        foreach (var (dr, dc) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
        {
            int c = from;
            while (true)
            {
                int r = JqBoard.Row(c) + dr, col = JqBoard.Col(c) + dc;
                if (r is < 0 or >= JqBoard.Rows || col is < 0 or >= JqBoard.Cols) break;
                int n = JqBoard.Cell(r, col);
                if (!JqBoard.Rails(c).Contains(n)) break;
                if (side[n] is { } s) { if (s != mine) yield return n; break; }
                yield return n;
                c = n;
            }
        }
    }

    public static JqMove? ChooseMove(JqGame g, JqSide me, Random? rng = null) => ChooseMove(g, me, JqLevel.Medium, rng);

    public static JqMove? ChooseMove(JqGame g, JqSide me, JqLevel level, Random? rng = null)
    {
        rng ??= Random.Shared;
        var style = StyleFor(level);
        var moves = g.LegalMoves(me).ToList();
        if (moves.Count == 0) return null;
        var enemy = JqBoard.Other(me);
        var masks = Beliefs(g, me, style.UseBattles);
        var chance = Chances(masks, style.Balanced);

        double P(int id, int filter)
        {
            double p = 0;
            for (int t = 0; t < 12; t++) if ((filter & (1 << t)) != 0) p += chance[id][t];
            return p;
        }

        // Who stands where (side only: what anyone can see).
        var sides = new int?[JqBoard.Cells];
        for (int c = 0; c < JqBoard.Cells; c++) sides[c] = g.At(c) is { } q ? (int)q.Side : null;

        // Which enemy pieces could reach each cell next turn.
        var threats = new Dictionary<int, List<int>>();
        for (int c = 0; c < JqBoard.Cells; c++)
            if (g.At(c) is { } p && p.Side == enemy && !JqBoard.IsHq(c) && (masks[p.Id] & Movable) != 0)
                foreach (var to in Reach(sides, c, engineer: false))
                {
                    if (!threats.TryGetValue(to, out var list)) threats[to] = list = [];
                    list.Add(p.Id);
                }

        int ourFlag = g.FlagCell(me);
        var flagGuards = ourFlag < 0 ? [] : JqBoard.Roads(ourFlag).Append(ourFlag).ToHashSet();
        var flagThreats = new HashSet<int>();
        foreach (var cell in flagGuards)
            if (threats.TryGetValue(cell, out var ids)) flagThreats.UnionWith(ids);

        // The chance that some enemy piece could move straight onto our flag, with the board as given.
        double FlagRisk(int?[] board, int skipEnemyAt = -1)
        {
            if (ourFlag < 0) return 0;
            double worst = 0;
            for (int c = 0; c < JqBoard.Cells; c++)
            {
                if (board[c] != (int)enemy || c == skipEnemyAt || JqBoard.IsHq(c) || g.At(c) is not { } e || e.Side != enemy) continue;
                double risk = 0;
                if (Reach(board, c, engineer: false).Contains(ourFlag)) risk = P(e.Id, Movable);
                else if (Reach(board, c, engineer: true).Contains(ourFlag)) risk = P(e.Id, EngineerBit);
                worst = Math.Max(worst, risk);
            }
            return worst;
        }
        double riskNow = style.GuardFlag ? FlagRisk(sides) : 0;

        var last = g.History.LastOrDefault(h => h.Side == me);
        // Enemy pieces that may be mines: engineers go after them.
        var mineSuspects = Enumerable.Range(0, JqBoard.Cells)
            .Where(c => g.At(c) is { } p && p.Side == enemy && (masks[p.Id] & Bit(JqType.Mine)) != 0).ToList();
        // The enemy flag is in one of its headquarters.
        var flagTargets = Enumerable.Range(0, JqBoard.Cells)
            .Where(c => JqBoard.IsHq(c) && g.At(c) is { } p && p.Side == enemy && (masks[p.Id] & Bit(JqType.Flag)) != 0).ToList();

        double Danger(int cell, JqType ours)
        {
            if (JqBoard.IsCamp(cell) || !threats.TryGetValue(cell, out var ids)) return 0;
            double worst = 0;
            foreach (var id in ids)
            {
                double loss = 0, movable = P(id, Movable);
                if (movable <= 0) continue;
                for (int t = 0; t < 12; t++)
                {
                    if ((Movable & (1 << t)) == 0 || chance[id][t] == 0) continue;
                    double p = chance[id][t] / movable;
                    loss += JqGame.Battle((JqType)t, ours) switch
                    {
                        JqOutcome.AttackerWins => p * Value(ours),
                        JqOutcome.BothRemoved => p * Math.Max(0, Value(ours) - Value((JqType)t)),
                        _ => 0,
                    };
                }
                worst = Math.Max(worst, loss);
            }
            return worst;
        }

        int Depth(int cell) => me == JqSide.Red ? 11 - JqBoard.Row(cell) : JqBoard.Row(cell);
        int Dist(int a, int b) => Math.Abs(JqBoard.Row(a) - JqBoard.Row(b)) + Math.Abs(JqBoard.Col(a) - JqBoard.Col(b));
        // The longer nothing happens, the harder it pushes, so games don't fizzle out.
        double push = 1 + g.MovesSinceBattle / 12.0;

        JqMove best = moves[0];
        double bestScore = double.MinValue;
        foreach (var m in moves)
        {
            var ours = g.At(m.From)!.Type;
            double score = 0;
            if (g.At(m.To) is { } target)
            {
                double win = 0, lose = 0;
                for (int t = 0; t < 12; t++)
                {
                    double p = chance[target.Id][t];
                    if (p == 0) continue;
                    var o = JqGame.Battle(ours, (JqType)t);
                    score += o switch
                    {
                        JqOutcome.FlagCaptured => p * 1000,
                        JqOutcome.AttackerWins => p * Value((JqType)t),
                        JqOutcome.DefenderWins => -p * Value(ours),
                        _ => p * (Value((JqType)t) - Value(ours)),
                    };
                    if (o is JqOutcome.AttackerWins or JqOutcome.FlagCaptured) win += p;
                    else if (o == JqOutcome.DefenderWins) lose += p;
                }
                score -= win * Danger(m.To, ours) * 0.7 * style.DangerWeight;
                if (flagThreats.Contains(target.Id)) score += 6;
                score += 0.15 * (push - 1);
                if (style.GuardFlag)
                {
                    // If it wins, the attacker clears that threat; if it loses, the post it left is open.
                    var after = (int?[])sides.Clone();
                    after[m.From] = null;
                    after[m.To] = (int)me;
                    double riskWin = FlagRisk(after);
                    after[m.To] = (int)enemy;
                    double riskLose = FlagRisk(after);
                    after[m.To] = null;
                    double riskBoth = FlagRisk(after);
                    double expected = win * riskWin + lose * riskLose + (1 - win - lose) * riskBoth;
                    score += 40 * (riskNow - expected);
                }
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
                score += style.DangerWeight * (Danger(m.From, ours) - Danger(m.To, ours));
                if (JqBoard.IsCamp(m.To) && JqBoard.HalfOf(m.To) == enemy) score += 0.3;
                if (ours == JqType.Engineer && mineSuspects.Count > 0)
                    score += 0.15 * (mineSuspects.Min(c => Dist(m.From, c)) - mineSuspects.Min(c => Dist(m.To, c)));
                if (flagThreats.Count > 0 && flagGuards.Contains(m.From)) score -= 1.5;
                if (style.GuardFlag)
                {
                    var after = (int?[])sides.Clone();
                    after[m.From] = null;
                    after[m.To] = (int)me;
                    score += 40 * (riskNow - FlagRisk(after));
                }
            }
            if (last is not null && last.From == m.To && last.To == m.From) score -= 1.2;
            score += rng.NextDouble() * style.Noise;
            if (score > bestScore) { bestScore = score; best = m; }
        }
        return best;
    }
}
