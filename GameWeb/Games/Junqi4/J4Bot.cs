using GameWeb.Games.Junqi;

namespace GameWeb.Games.Junqi4;

/// <summary>
/// Computer player for four-player Junqi. Like the two-player one it plays fair: it knows only its own
/// pieces, where every other piece started, whether it has moved, the results of its own battles and
/// any flag that is shown. From that it keeps, for each enemy piece, the types it could still be.
/// Each move is scored by the expected result of any battle, the danger at the destination, progress
/// towards an enemy flag that is still standing, and (Difficult) keeping its own flag safe.
/// It never attacks its partner and doesn't block a partner in its own camp more than needed.
/// </summary>
public static class J4Bot
{
    const int All = (1 << 12) - 1;
    const int Movable = All & ~((1 << (int)JqType.Flag) | (1 << (int)JqType.Mine));
    const int EngineerBit = 1 << (int)JqType.Engineer;

    sealed record Style(double Noise, double DangerWeight, bool UseBattles, bool GuardFlag, bool Balanced = false);

    static Style StyleFor(JqLevel level) => level switch
    {
        JqLevel.Beginner => new(Noise: 1.4, DangerWeight: 0.35, UseBattles: false, GuardFlag: false),
        JqLevel.Medium => new(Noise: 0.4, DangerWeight: 0.8, UseBattles: true, GuardFlag: false),
        _ => new(Noise: 0.15, DangerWeight: 1.0, UseBattles: true, GuardFlag: true, Balanced: true),
    };

    static int Bit(JqType t) => 1 << (int)t;

    /// <summary>For each enemy piece id: the types it could still be, as a bit mask.</summary>
    static Dictionary<int, int> Beliefs(J4Game g, int me, bool useBattles)
    {
        var possible = new Dictionary<int, int>();
        foreach (var p in g.Pieces.Where(p => J4Board.AreEnemies(p.Seat, me)))
        {
            int mask = 0;
            foreach (var t in JqBoard.Types)
                if (J4Board.CanStartAt(t, p.StartCell)) mask |= Bit(t);
            if (p.HasMoved) mask &= Movable;
            possible[p.Id] = mask;
        }
        if (useBattles)
        {
            foreach (var h in g.History)
            {
                if (h.DefenderId < 0 || h.Outcome == JqOutcome.FlagCaptured) continue;
                var attacker = g.Piece(h.AttackerId);
                var defender = g.Piece(h.DefenderId);
                if (defender.Seat == me && possible.ContainsKey(attacker.Id))
                {
                    int allowed = 0;
                    foreach (var t in JqBoard.Types) if (JqGame.Battle(t, defender.Type) == h.Outcome) allowed |= Bit(t);
                    possible[attacker.Id] &= allowed & Movable;
                }
                else if (attacker.Seat == me && possible.ContainsKey(defender.Id))
                {
                    int allowed = 0;
                    foreach (var t in JqBoard.Types) if (JqGame.Battle(attacker.Type, t) == h.Outcome) allowed |= Bit(t);
                    possible[defender.Id] &= allowed;
                }
            }
        }
        for (int s = 0; s < 4; s++)
        {
            if (!g.FlagShown[s] || !J4Board.AreEnemies(s, me)) continue;
            foreach (var id in possible.Keys.ToList())
                if (g.Piece(id).Seat == s) possible[id] &= ~Bit(JqType.Flag);
            int flagCell = g.FlagCell(s);
            if (flagCell >= 0) possible[g.At(flagCell)!.Id] = Bit(JqType.Flag);
        }
        foreach (var id in possible.Keys.ToList()) if (possible[id] == 0) possible[id] = All;
        return possible;
    }

    static double[] Chances(int mask)
    {
        var w = new double[12];
        double sum = 0;
        foreach (var t in JqBoard.Types)
            if ((mask & Bit(t)) != 0) { w[(int)t] = JqBoard.StartCount(t); sum += w[(int)t]; }
        if (sum > 0) for (int i = 0; i < 12; i++) w[i] /= sum;
        return w;
    }

    /// <summary>
    /// Difficult: for each opponent, the guesses for all of their 25 pieces (lost ones included, as far
    /// as known) must add up to the real numbers of each type, so finding one piece informs the rest.
    /// </summary>
    static void Balance(J4Game g, Dictionary<int, double[]> chance)
    {
        foreach (var seatGroup in chance.Keys.GroupBy(id => g.Piece(id).Seat))
        {
            var ws = seatGroup.Select(id => chance[id]).ToList();
            for (int iter = 0; iter < 30; iter++)
            {
                foreach (var w in ws)
                {
                    double sum = w.Sum();
                    if (sum > 0) for (int i = 0; i < 12; i++) w[i] /= sum;
                }
                for (int t = 0; t < 12; t++)
                {
                    double column = ws.Sum(w => w[t]);
                    if (column <= 0) continue;
                    double scale = JqBoard.StartCount((JqType)t) / column;
                    foreach (var w in ws) w[t] *= scale;
                }
            }
            foreach (var w in ws)
            {
                double sum = w.Sum();
                if (sum > 0) for (int i = 0; i < 12; i++) w[i] /= sum;
            }
        }
    }

    public static J4Move? ChooseMove(J4Game g, int me, JqLevel level, Random? rng = null)
    {
        rng ??= Random.Shared;
        var style = StyleFor(level);
        var moves = g.LegalMoves(me).ToList();
        if (moves.Count == 0) return null;
        var masks = Beliefs(g, me, style.UseBattles);
        var chance = masks.ToDictionary(kv => kv.Key, kv => Chances(kv.Value));
        if (style.Balanced) Balance(g, chance);
        double P(int id, int filter)
        {
            double p = 0;
            for (int t = 0; t < 12; t++) if ((filter & (1 << t)) != 0) p += chance[id][t];
            return p;
        }

        // Which enemy pieces could reach each post next turn (straight moves only; engineers rarely matter here).
        var threats = new Dictionary<int, List<int>>();
        foreach (var c in J4Board.AllPosts)
        {
            if (g.At(c) is not { } e || !J4Board.AreEnemies(e.Seat, me) || J4Board.IsHq(c) || (masks[e.Id] & Movable) == 0) continue;
            foreach (var to in g.Destinations(c))
            {
                if (!threats.TryGetValue(to, out var list)) threats[to] = list = [];
                list.Add(e.Id);
            }
        }

        // Where enemy flags may be: headquarters of opponents still in, whose piece there could be the flag.
        var flagTargets = J4Board.AllPosts
            .Where(c => J4Board.IsHq(c) && g.At(c) is { } p && J4Board.AreEnemies(p.Seat, me) && (masks[p.Id] & Bit(JqType.Flag)) != 0)
            .ToList();
        var toFlag = flagTargets.Count > 0 ? J4Board.DistancesFrom(flagTargets) : null;
        // Enemy arms still in play: push towards them.
        var enemyArms = J4Board.AllPosts.Where(c => J4Board.ArmOf(c) is int a && a >= 0 && J4Board.AreEnemies(a, me) && !g.Out[a]).ToList();
        var toEnemy = enemyArms.Count > 0 ? J4Board.DistancesFrom(enemyArms) : null;
        int ourFlag = g.FlagCell(me);
        var flagGuards = ourFlag < 0 ? new HashSet<int>() : J4Board.Roads(ourFlag).Append(ourFlag).ToHashSet();
        var flagThreats = new HashSet<int>();
        foreach (var cell in flagGuards) if (threats.TryGetValue(cell, out var ids)) flagThreats.UnionWith(ids);
        var mineSuspects = J4Board.AllPosts.Where(c => g.At(c) is { } p && J4Board.AreEnemies(p.Seat, me) && (masks[p.Id] & Bit(JqType.Mine)) != 0).ToList();
        var toMines = mineSuspects.Count > 0 ? J4Board.DistancesFrom(mineSuspects) : null;

        double Danger(int cell, JqType ours)
        {
            if (J4Board.IsCamp(cell) || !threats.TryGetValue(cell, out var ids)) return 0;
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
                        JqOutcome.AttackerWins => p * JqBot.Value(ours),
                        JqOutcome.BothRemoved => p * Math.Max(0, JqBot.Value(ours) - JqBot.Value((JqType)t)),
                        _ => 0,
                    };
                }
                worst = Math.Max(worst, loss);
            }
            return worst;
        }

        double push = 1 + g.MovesSinceBattle / 16.0;
        var last = g.History.LastOrDefault(h => h.Seat == me);
        J4Move best = moves[0];
        double bestScore = double.MinValue;
        foreach (var m in moves)
        {
            var ours = g.At(m.From)!.Type;
            double score = 0;
            if (g.At(m.To) is { } target)
            {
                double win = 0;
                for (int t = 0; t < 12; t++)
                {
                    double p = chance[target.Id][t];
                    if (p == 0) continue;
                    var o = JqGame.Battle(ours, (JqType)t);
                    score += o switch
                    {
                        JqOutcome.FlagCaptured => p * 1000,
                        JqOutcome.AttackerWins => p * JqBot.Value((JqType)t),
                        JqOutcome.DefenderWins => -p * JqBot.Value(ours),
                        _ => p * (JqBot.Value((JqType)t) - JqBot.Value(ours)),
                    };
                    if (o is JqOutcome.AttackerWins or JqOutcome.FlagCaptured) win += p;
                }
                score -= win * Danger(m.To, ours) * 0.7 * style.DangerWeight;
                if (flagThreats.Contains(target.Id)) score += 6;
                score += 0.15 * (push - 1);
            }
            else
            {
                double drive = ours switch
                {
                    JqType.Marshal => 0.12, JqType.Corps or JqType.Division => 0.22,
                    JqType.Bomb or JqType.Engineer => 0.15, _ => 0.3,
                };
                if (toEnemy is not null && toEnemy[m.From] != int.MaxValue && toEnemy[m.To] != int.MaxValue)
                    score += drive * push * (toEnemy[m.From] - toEnemy[m.To]);
                if (toFlag is not null && ours is not (JqType.Marshal or JqType.Corps) && toFlag[m.From] != int.MaxValue && toFlag[m.To] != int.MaxValue)
                    score += 0.18 * push * (toFlag[m.From] - toFlag[m.To]);
                score += style.DangerWeight * (Danger(m.From, ours) - Danger(m.To, ours));
                if (J4Board.IsCamp(m.To) && J4Board.ArmOf(m.To) is int arm && arm >= 0 && J4Board.AreEnemies(arm, me)) score += 0.3;
                if (ours == JqType.Engineer && toMines is not null && toMines[m.From] != int.MaxValue && toMines[m.To] != int.MaxValue)
                    score += 0.12 * (toMines[m.From] - toMines[m.To]);
                if (flagThreats.Count > 0 && flagGuards.Contains(m.From)) score -= 1.5;
                if (style.GuardFlag && ourFlag >= 0 && flagGuards.Contains(m.To) && flagThreats.Count > 0) score += 0.8;
            }
            if (last is not null && last.From == m.To && last.To == m.From) score -= 1.2;
            score += rng.NextDouble() * style.Noise;
            if (score > bestScore) { bestScore = score; best = m; }
        }
        return best;
    }
}
