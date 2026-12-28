namespace GameWeb.Games.ThreeKingdoms;

/// <summary>How the computer lords judge deals, and the ones they offer.</summary>
public static partial class TkBot
{
    /// <summary>A computer lord waits this many rounds between offers, and longer before asking again for a place it was refused.</summary>
    internal const int OfferEvery = 3, AskAgainAfter = 8;

    /// <summary>What a seat's places are worth over the rest of the game if they were owned like this.</summary>
    static double Estate(TkGame g, int seat, Func<int, int> ownerOf)
    {
        var mine = Enumerable.Range(0, TkBoard.Size).Where(i => ownerOf(i) == seat).ToList();
        int passes = mine.Count(i => TkBoard.Spaces[i].Kind == TkKind.Pass), works = mine.Count(i => TkBoard.Spaces[i].Kind == TkKind.Works);
        double stops = g.Rivals(seat).Count() * RollsLeft(g), sum = 0;
        foreach (int i in mine)
        {
            var s = TkBoard.Spaces[i];
            double landings = LandingOdds[i] * stops;
            sum += s.Price;
            if (g.IsMortgaged(i)) sum -= s.RedeemCost;
            if (s.Kind == TkKind.Pass) sum += landings * TkBoard.PassToll[passes];
            else if (s.Kind == TkKind.Works) sum += landings * 7 * (works == 2 ? 10 : 4);
            else
            {
                var cities = TkBoard.CitiesOf(s.Province!.Value);
                int have = cities.Count(c => ownerOf(c) == seat);
                // A city is as good as the stages it can carry; a whole province charges double and may have a capital.
                double tolls = landings * s.CityToll(Math.Max(2, g.StageOf(i)), false) * 0.8;
                sum += g.StageOf(i) * s.UpgradeCost + s.BuildingCost(g.BuildingOf(i))
                    + tolls * (have == cities.Count ? 2 : have == cities.Count - 1 ? 1.15 : 1);
            }
        }
        return sum;
    }

    /// <summary>What a deal brings a seat, in money.</summary>
    static double ValueOf(TkGame g, int seat, TkTrade t) =>
        Estate(g, seat, i => t.OwnerAfter(i, g.OwnerOf(i))) - Estate(g, seat, g.OwnerOf) + t.PaidBy(seat == t.From ? t.To : t.From) - t.PaidBy(seat);

    /// <summary>What a computer lord thinks of a deal it is part of. It has to gain, and not much less than the other side: with few rivals their gain is its loss.</summary>
    public static TkMood Judge(TkGame g, int seat, TkTrade t, TkLevel level)
    {
        int pays = t.PaidBy(seat);
        if (pays > 0 && g.Players[seat].Money - pays < Reserve(g, seat, level) * 0.5) return TkMood.No;
        double mine = ValueOf(g, seat, t), theirs = ValueOf(g, seat == t.From ? t.To : t.From, t);
        double share = level == TkLevel.Beginner ? 0.3 : g.Rivals(seat).Count() switch { 1 => 0.9, 2 => 0.65, _ => 0.5 } + (level == TkLevel.Difficult ? 0.08 : 0);
        double needs = Math.Max(10, theirs * share);
        return mine >= needs ? TkMood.Yes : mine >= needs - 80 ? TkMood.Close : TkMood.No;
    }

    /// <summary>A deal for a city that would finish a province, or for one more pass; what both sides gain is shared evenly.</summary>
    static TkAction? OfferTrade(TkGame g, int seat, TkLevel level, Random rng)
    {
        var me = g.Players[seat];
        if (!g.CanOffer(seat) || g.Round < 3 || g.Round < me.LastOffer + OfferEvery || (level == TkLevel.Beginner && rng.Next(4) != 0)) return null;
        bool Useful(int i) => TkBoard.Spaces[i] is var s && s.IsCity
            ? TkBoard.CitiesOf(s.Province!.Value).All(c => c == i || g.OwnerOf(c) == seat)
            : s.Kind == TkKind.Pass && g.Owned(seat).Count(p => TkBoard.Spaces[p].Kind == TkKind.Pass) >= 2;
        var spare = g.Owned(seat).Where(i => g.CanChangeHands(i) && !(TkBoard.Spaces[i].Province is { } p && g.HasProvince(seat, p))).ToList();
        TkTrade? best = null;
        double bestGain = 0;
        foreach (int r in g.Rivals(seat))
            foreach (int wanted in g.Owned(r).Where(i => g.CanChangeHands(i) && Useful(i) && g.Round >= me.AskAgain[i]))
                foreach (int given in spare.Prepend(-1))
                {
                    if (given >= 0 && TkBoard.Spaces[given].Province is { } own && own == TkBoard.Spaces[wanted].Province) continue;
                    var swap = new TkTrade(seat, r, given < 0 ? [] : [given], [wanted], 0);
                    double theirs = ValueOf(g, r, swap), both = ValueOf(g, seat, swap) + theirs;
                    if (both < 40 || both / 2 <= bestGain) continue;
                    var offer = swap with { Pays = (int)Math.Round((both / 2 - theirs) / 10) * 10 };
                    if (!g.CanTrade(offer) || Judge(g, seat, offer, level) != TkMood.Yes || Judge(g, r, offer, level) != TkMood.Yes) continue;
                    (best, bestGain) = (offer, both / 2);
                }
        return best is null ? null : new(TkActionType.OfferTrade, Trade: best);
    }
}
