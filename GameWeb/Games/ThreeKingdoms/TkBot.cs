namespace GameWeb.Games.ThreeKingdoms;

public enum TkLevel { Beginner = 1, Medium = 2, Difficult = 3 }

/// <summary>The computer lords. They see only what a player in that seat sees: rivals' cards are counted, never read.</summary>
public static partial class TkBot
{
    /// <summary>How likely a lord is to stop on each space in one roll, in the long run (chance per roll).</summary>
    public static readonly double[] LandingOdds = MeasureLandings();

    static double[] MeasureLandings()
    {
        var rng = new Random(1);
        var hits = new double[TkBoard.Size];
        const int rolls = 200_000;
        int at = 0;
        for (int i = 0; i < rolls; i++)
        {
            var ends = TkBoard.Ends(at, rng.Next(1, 7) + rng.Next(1, 7));
            at = ends[rng.Next(ends.Count)];
            hits[at]++;
            if (at == TkBoard.Huarong) { at = TkBoard.Dungeon; hits[at]++; }
        }
        return hits.Select(h => h / rolls).ToArray();
    }

    /// <summary>The chance of each total with two dice.</summary>
    static double Chance(int total) => (6 - Math.Abs(7 - total)) / 36.0;

    /// <summary>What a seat should do now. Always a legal action.</summary>
    /// <param name="mayTrade">False when it only stands in for a player who is away: their cities are not the computer's to deal with.</param>
    public static TkAction Decide(TkGame g, int seat, TkLevel level, Random rng, bool mayTrade = true)
    {
        var me = g.Players[seat];
        switch (g.Phase)
        {
            case TkPhase.Roll:
                return PlayBeforeRoll(g, seat, level) ?? (mayTrade ? OfferTrade(g, seat, level, rng) : null) ?? Manage(g, seat, level) ?? Build(g, seat, level, rng)
                    ?? (me.InDungeon && WantsOut(g, seat, level) ? new(TkActionType.PayBail) : new(TkActionType.Roll));
            case TkPhase.Reroll:
                return new(Reroll(g, seat, level) ? TkActionType.Reroll : TkActionType.KeepRoll);
            case TkPhase.Fork:
                return new(TkActionType.TakeRoad, Road(g, seat, level, rng));
            case TkPhase.Buy:
                return Buy(g, seat, level, rng);
            case TkPhase.Upgrade:
                return new(Upgrade(g, seat, level, rng) ? TkActionType.Upgrade : TkActionType.Decline);
            case TkPhase.TakeOver:
                return new(TakeOver(g, seat, level) ? TkActionType.TakeOver : TkActionType.Decline);
            case TkPhase.Answer:
                return Answer(g, seat, level);
            case TkPhase.Trade:
                return new(mayTrade && Judge(g, seat, g.OpenTrade!, level) == TkMood.Yes ? TkActionType.AcceptTrade : TkActionType.RefuseTrade);
            case TkPhase.Raise:
                return Raise(g, seat, level);
            case TkPhase.Choose:
                return new(TkActionType.ChooseCard, (int)g.Offer.MaxBy(c => CardValue(g, seat, c)));
            case TkPhase.Discard:
                return new(TkActionType.DiscardCard, (int)me.Hand.MinBy(c => CardValue(g, seat, c)));
            default:
                return new(TkActionType.Decline);
        }
    }

    // ---- Judging the board ----

    static int TollFor(TkGame g, int seat, int space, int dice)
    {
        int owner = g.OwnerOf(space);
        if (owner < 0 || owner == seat || g.Players[seat].OathUntil[owner] >= g.Round) return 0;
        if (g.Players[seat].FreePasses && TkBoard.Spaces[space].Kind == TkKind.Pass) return 0;
        return g.TollOf(space, dice) * (g.Players[owner].DoubleNextToll ? 2 : 1);
    }

    static int DearestToll(TkGame g, int seat) => Enumerable.Range(0, TkBoard.Size).Max(i => TollFor(g, seat, i, 7));

    /// <summary>The cash to keep in hand.</summary>
    static int Reserve(TkGame g, int seat, TkLevel level)
    {
        if (level == TkLevel.Beginner) return 150;
        if (level == TkLevel.Medium) return Math.Max(100, DearestToll(g, seat) / 2);
        // Difficult looks at the spaces it could really reach with its next rolls.
        double worst = 0, expected = 0;
        for (int d = 2; d <= 12; d++)
        {
            int toll = TkBoard.Ends(g.Players[seat].Position, d).Min(i => TollFor(g, seat, i, d));
            expected += Chance(d) * toll;
            if (Chance(d) >= 2 / 36.0) worst = Math.Max(worst, toll);
        }
        bool safe = g.Players[seat].Hand.Contains(TkCard.EmptyFort);
        return (int)Math.Max(50, safe ? expected : Math.Max(worst * 0.35, expected * 1.5));
    }

    static int RollsLeft(TkGame g) => Math.Clamp((g.Settings.Rounds > 0 ? g.Settings.Rounds - g.Round : 25), 0, 25);

    /// <summary>What owning a space is worth to a seat over the rest of the game, in money.</summary>
    static double Worth(TkGame g, int seat, int space)
    {
        var s = TkBoard.Spaces[space];
        double landings = LandingOdds[space] * g.Rivals(seat).Count() * RollsLeft(g);
        if (s.Kind == TkKind.Pass)
        {
            int mine = g.Owned(seat).Count(i => i != space && TkBoard.Spaces[i].Kind == TkKind.Pass);
            return s.Price * 0.7 + landings * TkBoard.PassToll[Math.Min(4, mine + 1)] * (1 + mine);
        }
        if (s.Kind == TkKind.Works) return s.Price * 0.7 + landings * 35;
        var province = TkBoard.CitiesOf(s.Province!.Value);
        int have = province.Count(i => i != space && g.OwnerOf(i) == seat);
        int rivalHas = province.Where(i => i != space && g.OwnerOf(i) >= 0 && g.OwnerOf(i) != seat)
            .GroupBy(g.OwnerOf).Select(x => x.Count()).DefaultIfEmpty(0).Max();
        // A city is as good as the upgrades it can carry: judge it at the barracks stage.
        double worth = s.Price * 0.8 + landings * s.CityToll(2, false) * 0.8;
        if (have == province.Count - 1) worth *= 1.5;
        else if (rivalHas == province.Count - 1) worth *= 1.3;
        return worth;
    }

    // ---- Buying and upgrading ----

    static TkAction Buy(TkGame g, int seat, TkLevel level, Random rng)
    {
        var me = g.Players[seat];
        var s = TkBoard.Spaces[me.Position];
        bool cheap = g.CanPlay(seat, TkCard.ThreeVisits);
        int price = cheap ? s.VisitPrice : s.Price;
        int left = me.Money - price;
        var buy = cheap ? new TkAction(TkActionType.PlayCard, (int)TkCard.ThreeVisits) : new TkAction(TkActionType.Buy);
        if (left < 0) return new(TkActionType.Decline);
        if (level == TkLevel.Beginner) return left >= 150 && rng.Next(4) != 0 ? buy : new(TkActionType.Decline);
        double worth = Worth(g, seat, s.Index);
        if (worth < price * 0.95) return new(TkActionType.Decline);
        // The better the bargain, the further into the reserve it goes.
        double keep = Reserve(g, seat, level) * Math.Clamp(1.6 - worth / price * 0.6, 0.15, 1);
        return left >= keep ? buy : new(TkActionType.Decline);
    }

    static bool Upgrade(TkGame g, int seat, TkLevel level, Random rng)
    {
        var me = g.Players[seat];
        int at = me.Position, cost = g.UpgradeCostFor(seat, at), left = me.Money - cost;
        if (left < 0 || !g.CanUpgrade(seat, at)) return false;
        if (cost == 0) return true;
        if (level == TkLevel.Beginner) return left >= 150 && rng.Next(2) == 0;
        return left >= Reserve(g, seat, level) * (Gain(g, seat, at) > cost ? 0.6 : 1);
    }

    /// <summary>What one more stage brings in tolls over the rest of the game.</summary>
    static double Gain(TkGame g, int seat, int space)
    {
        var s = TkBoard.Spaces[space];
        int now = g.StageOf(space);
        double more = s.CityToll(now + 1, false) - s.CityToll(now, g.HasProvince(seat, s.Province!.Value));
        return more * LandingOdds[space] * g.Rivals(seat).Count() * RollsLeft(g);
    }

    /// <summary>One city a turn can be built up from afar.</summary>
    static TkAction? Build(TkGame g, int seat, TkLevel level, Random rng)
    {
        if (g.Built) return null;
        var me = g.Players[seat];
        var open = g.Owned(seat).Where(i => g.CanBuild(seat, i)).ToList();
        if (level == TkLevel.Beginner && rng.Next(8) == 0
            && g.Owned(seat).Where(i => g.CanHaveBuilding(seat, i) && g.BuildingOf(i) == TkBuilding.None && me.Money - g.BuildingCostFor(seat, i, TkBuilding.Market) >= 250).ToList() is { Count: > 0 } plots)
            return new(TkActionType.Construct, plots[rng.Next(plots.Count)], (int)Kinds[rng.Next(Kinds.Length)]);
        var (plot, kind, gain) = level == TkLevel.Beginner ? default : BestBuilding(g, seat);
        if (open.Count == 0 && kind == TkBuilding.None) return null;
        if (level == TkLevel.Beginner)
        {
            int pick = open[rng.Next(open.Count)];
            return me.Money - g.UpgradeCostFor(seat, pick) >= 250 && rng.Next(3) == 0 ? new(TkActionType.Build, pick) : null;
        }
        double Soon(int i)
        {
            if (level != TkLevel.Difficult) return 1;
            // Difficult builds where rivals are about to stop.
            double near = g.Rivals(seat).Sum(r => Enumerable.Range(2, 11).Sum(d => Chance(d) * Share(g.Players[r].Position, d, i)));
            return 1 + near * 3;
        }
        // While there are cities to buy, keep the money for them.
        int unowned = TkBoard.Spaces.Count(s => s.CanOwn && g.OwnerOf(s.Index) < 0);
        double keep = Reserve(g, seat, level) + (level == TkLevel.Difficult ? 4 : 8) * unowned;
        double Pays(double brings, int price) => brings / Math.Max(10, price);
        int best = open.Count == 0 ? -1 : open.MaxBy(i => Gain(g, seat, i) * Soon(i) / Math.Max(10, g.UpgradeCostFor(seat, i)));
        if (kind != TkBuilding.None && !me.FreeUpgrade)
        {
            int price = g.BuildingCostFor(seat, plot, kind);
            if ((best < 0 || Pays(gain, price) > Pays(Gain(g, seat, best) * Soon(best), g.UpgradeCostFor(seat, best)))
                && me.Money - price >= keep && gain > price * (level == TkLevel.Difficult ? 0.02 : 0.3))
                return new(TkActionType.Construct, plot, (int)kind);
        }
        if (best < 0) return null;
        int cost = g.UpgradeCostFor(seat, best);
        if (cost == 0) return new(TkActionType.Build, open.MaxBy(i => TkBoard.Spaces[i].Price));
        bool pays = Gain(g, seat, best) * Soon(best) > cost * (level == TkLevel.Difficult ? 0.02 : 0.3);
        return pays && me.Money - cost >= keep ? new(TkActionType.Build, best) : null;
    }

    const double TavernTrust = 0.45;
    static readonly TkBuilding[] Kinds = [TkBuilding.Market, TkBuilding.Tavern, TkBuilding.MusicHouse, TkBuilding.Housing];

    /// <summary>The empty plot and the building that pay best for what they cost. None if there is no plot.</summary>
    static (int Space, TkBuilding Kind, double Gain) BestBuilding(TkGame g, int seat)
    {
        (int, TkBuilding, double) best = (-1, TkBuilding.None, 0);
        double bestRate = 0;
        foreach (int i in g.Owned(seat).Where(i => g.CanHaveBuilding(seat, i) && g.BuildingOf(i) == TkBuilding.None))
            foreach (var kind in Kinds)
            {
                double gain = Brings(g, seat, i, kind), rate = gain / Math.Max(10, g.BuildingCostFor(seat, i, kind));
                if (rate > bestRate) (best, bestRate) = ((i, kind, gain), rate);
            }
        return best;
    }

    /// <summary>What a special building brings in over the rest of the game.</summary>
    static double Brings(TkGame g, int seat, int space, TkBuilding kind)
    {
        var s = TkBoard.Spaces[space];
        double stops = LandingOdds[space] * g.Rivals(seat).Count() * RollsLeft(g);
        switch (kind)
        {
            case TkBuilding.Market: return s.MarketIncome * RollsLeft(g);
            // Uncertain money, and a rival who is ruined pays no more: worth less than a market's steady pay.
            case TkBuilding.Tavern: return s.TavernToll * stops * TavernTrust;
            // A card is worth 50 in hand and more when played, but a full hand draws nothing.
            case TkBuilding.MusicHouse: return stops * (g.Players[seat].Hand.Count >= TkCards.HandLimit ? 25 : 70);
            default:
                int rank = g.RankOf(seat);
                if (rank == 3) return 0;
                int counts = g.CityCount(seat) + g.Owned(seat).Count(i => g.BuildingOf(i) == TkBuilding.Housing);
                int need = (rank + 1) * 4 - counts;
                return (TkGame.SalaryByRank[rank + 1] - TkGame.SalaryByRank[rank]) / (double)Math.Max(1, need) * RollsLeft(g) * (need <= 2 ? 0.7 : 0.3);
        }
    }

    /// <summary>Winning a city over costs half as much again, so it has to finish a province, or break a rival's.</summary>
    static bool TakeOver(TkGame g, int seat, TkLevel level)
    {
        int at = g.Players[seat].Position, cost = g.TakeOverCost(at), left = g.Players[seat].Money - cost;
        if (cost == 0 || left < 0) return false;
        if (level == TkLevel.Beginner) return left >= 600;
        var others = TkBoard.CitiesOf(TkBoard.Spaces[at].Province!.Value).Where(i => i != at).ToList();
        int owner = g.OwnerOf(at);
        bool finishes = others.All(i => g.OwnerOf(i) == seat), breaks = others.All(i => g.OwnerOf(i) == owner);
        double premium = cost / 3.0, gain = LandingOdds[at] * g.Rivals(seat).Count() * RollsLeft(g) * g.TollOf(at, 7);
        if (finishes) gain += premium * 0.8;
        if (breaks) gain += premium * 0.4;
        if (others.Any(i => g.OwnerOf(i) == seat)) gain += premium * 0.3;
        return gain > premium && left >= Reserve(g, seat, level);
    }

    // ---- Paying ----

    static TkAction Answer(TkGame g, int seat, TkLevel level)
    {
        var me = g.Players[seat];
        if (g.CanPlay(seat, TkCard.PlumsAhead)) return new(TkActionType.PlayCard, (int)TkCard.PlumsAhead);
        // A card in hand counts 50 at the end; Difficult keeps the Empty Fort for a toll that hurts.
        int worthIt = level switch { TkLevel.Beginner => 1, TkLevel.Medium => 80, _ => Math.Clamp(DearestToll(g, seat) / 2, 60, 250) };
        bool last = g.Settings.Rounds > 0 && g.Round >= g.Settings.Rounds - 1;
        if (g.DebtAmount >= worthIt || g.DebtAmount > me.Money || (last && g.DebtAmount > 50))
            return new(TkActionType.PlayCard, (int)TkCard.EmptyFort);
        return new(TkActionType.Pay);
    }

    /// <summary>Mortgages what earns least; upgrades are sold only when nothing is left to mortgage.</summary>
    static TkAction Raise(TkGame g, int seat, TkLevel level)
    {
        var plain = g.Owned(seat).Where(i => g.CanMortgage(seat, i)).ToList();
        if (plain.Count > 0)
            return new(TkActionType.Mortgage, level == TkLevel.Beginner ? plain[0] : plain.MinBy(i => Worth(g, seat, i) / TkBoard.Spaces[i].Price));
        var built = g.Owned(seat).Where(i => g.StageOf(i) > 0);
        return new(TkActionType.SellUpgrade, level == TkLevel.Beginner ? built.First()
            : built.MinBy(i => LandingOdds[i] * (TkBoard.Spaces[i].CityToll(g.StageOf(i), false) - TkBoard.Spaces[i].CityToll(g.StageOf(i) - 1, false)) / TkBoard.Spaces[i].UpgradeCost));
    }

    static TkAction? Manage(TkGame g, int seat, TkLevel level)
    {
        int spare = g.Players[seat].Money - Math.Max(200, level == TkLevel.Beginner ? 400 : Reserve(g, seat, level));
        var back = g.Owned(seat).Where(i => g.CanRedeem(seat, i) && TkBoard.Spaces[i].RedeemCost <= spare).ToList();
        return back.Count > 0 ? new(TkActionType.Redeem, back.MaxBy(i => Worth(g, seat, i))) : null;
    }

    static bool WantsOut(TkGame g, int seat, TkLevel level)
    {
        if (g.Players[seat].Money < TkGame.BailMoney + 50) return false;
        if (level == TkLevel.Beginner) return false;
        // Early on there are cities to buy; later the Dungeon is a safe place to collect tolls from.
        int free = TkBoard.Spaces.Count(s => s.CanOwn && g.OwnerOf(s.Index) < 0);
        return free >= 6 || Expected(g, seat) > -10;
    }

    /// <summary>What stopping on a space is worth right now.</summary>
    static double SpaceValue(TkGame g, int seat, int space, int dice)
    {
        var s = TkBoard.Spaces[space];
        var me = g.Players[seat];
        switch (s.Kind)
        {
            case TkKind.Court: return 200;
            case TkKind.Levy: return me.Hand.Contains(TkCard.PlumsAhead) ? 0 : -100;
            case TkKind.Huarong: return -80;
            case TkKind.Garden or TkKind.Stratagem: return 50;
            case TkKind.Fortune: return 25;
            case TkKind.Dungeon: return 0;
        }
        int owner = g.OwnerOf(space);
        if (owner < 0) return me.Money - s.Price >= 100 ? Math.Max(0, Worth(g, seat, space) - s.Price) * 0.5 : 0;
        if (owner == seat) return g.CanUpgrade(seat, space) && me.Money >= g.UpgradeCostFor(seat, space) + 100 ? s.UpgradeCost * 0.4 : 0;
        return -TollFor(g, seat, space, dice);
    }

    /// <summary>The best a roll can bring, taking the better road at a fork.</summary>
    static double BestEnd(TkGame g, int seat, int from, int dice) => TkBoard.Ends(from, dice).Max(i => SpaceValue(g, seat, i, dice));

    /// <summary>How likely a lord is to end on a space with this roll, if they take any road as gladly as another.</summary>
    static double Share(int from, int dice, int space)
    {
        var ends = TkBoard.Ends(from, dice);
        return ends.Contains(space) ? 1.0 / ends.Count : 0;
    }

    static int Road(TkGame g, int seat, TkLevel level, Random rng)
    {
        // Beginners look where they are going only half the time.
        if (level == TkLevel.Beginner && rng.Next(2) == 0) return rng.Next(g.Roads.Count);
        int dice = g.Dice.A + g.Dice.B;
        // Difficult also looks at where the next roll would go from there.
        double Value(int road)
        {
            int end = g.Roads[road][^1];
            double value = SpaceValue(g, seat, end, dice);
            if (level == TkLevel.Difficult && end != TkBoard.Huarong)
                value += 0.5 * Enumerable.Range(2, 11).Sum(d => Chance(d) * BestEnd(g, seat, end, d));
            return value;
        }
        return Enumerable.Range(0, g.Roads.Count).MaxBy(Value);
    }

    static double Expected(TkGame g, int seat) =>
        Enumerable.Range(2, 11).Sum(d => Chance(d) * BestEnd(g, seat, g.Players[seat].Position, d));

    static bool Reroll(TkGame g, int seat, TkLevel level)
    {
        int d = g.Dice.A + g.Dice.B;
        if (g.Players[seat].InDungeon) return g.Dice.A != g.Dice.B && level != TkLevel.Beginner;
        double here = BestEnd(g, seat, g.Players[seat].Position, d);
        return level == TkLevel.Beginner ? here <= -100 : here < Expected(g, seat) - 30;
    }

    // ---- 锦囊 ----

    static double CardValue(TkGame g, int seat, TkCard card) => card switch
    {
        TkCard.EmptyFort => 200,
        TkCard.BorrowingArrows => 150,
        TkCard.RedCliffs => 110,
        TkCard.WarOfWords => 100,
        TkCard.GardenOath => 95,
        TkCard.LuringTiger => 90,
        TkCard.EastWind => 85,
        TkCard.ChainedShips => 80,
        TkCard.SelfWound => 60,
        TkCard.ThreeVisits => 60,
        TkCard.FivePasses => 50,
        TkCard.PlumsAhead => 55,
        TkCard.LoneRider => g.Players[seat].InDungeon ? 120 : 45,
        _ => 40,
    };

    static TkAction? PlayBeforeRoll(TkGame g, int seat, TkLevel level)
    {
        if (g.CardPlayed) return null;
        var me = g.Players[seat];
        TkAction? best = null;
        double bestGain = 0;
        foreach (var card in me.Hand.Distinct())
            foreach (int target in g.TargetsFor(seat, card))
            {
                double gain = Gain(g, seat, card, target, level);
                if (gain > bestGain) (best, bestGain) = (new(TkActionType.PlayCard, (int)card, target), gain);
            }
        return best;
    }

    /// <summary>What playing a card now brings, less the 50 money it is worth in hand.</summary>
    static double Gain(TkGame g, int seat, TkCard card, int target, TkLevel level)
    {
        // Beginners play a card as soon as it does something.
        double keep = level == TkLevel.Beginner ? 1 : 50;
        double Rent(int i) => LandingOdds[i] * g.TollOf(i, 7);
        switch (card)
        {
            case TkCard.BorrowingArrows:
                return g.Rivals(seat).Sum(r => Math.Min(50, g.Players[r].Money)) - keep;
            case TkCard.RedCliffs:
            {
                var s = TkBoard.Spaces[target];
                int st = g.StageOf(target);
                double hurt = s.UpgradeCost + (s.CityToll(st, false) - s.CityToll(st - 1, false)) * LandingOdds[target] * RollsLeft(g);
                // The leader is the one worth burning.
                if (level == TkLevel.Difficult && g.OwnerOf(target) == g.Rivals(seat).MaxBy(g.WealthOf)) hurt *= 1.4;
                return hurt - keep - (level == TkLevel.Beginner || RollsLeft(g) < 4 ? 0 : 60);
            }
            case TkCard.EastWind:
            {
                double here = BestEnd(g, seat, g.Players[seat].Position, target);
                return here - (level == TkLevel.Beginner ? 20 : Expected(g, seat)) - keep;
            }
            case TkCard.GardenOath:
            {
                double saved = g.Owned(target).Sum(Rent) - g.Owned(seat).Sum(Rent);
                return saved * 3.3 - (level == TkLevel.Beginner ? -5 : keep);
            }
            case TkCard.SelfWound:
            {
                // The next toll has to be big enough to pay for the wound.
                double typical = g.Owned(seat).Sum(i => Rent(i) * g.TollOf(i, 7)) / Math.Max(1e-6, g.Owned(seat).Sum(Rent));
                return RollsLeft(g) < 3 || g.Players[seat].Money < 250 ? -1 : typical - 100 - keep;
            }
            case TkCard.ChainedShips:
            {
                double extra = 0;
                foreach (int r in g.Rivals(seat))
                    for (int d = 2; d <= 12; d++)
                    {
                        var ends = TkBoard.Ends(g.Players[r].Position, d);
                        foreach (int at in ends.Where(i => g.OwnerOf(i) == seat && (int?)TkBoard.Spaces[i].Province == target))
                            extra += Chance(d) * g.TollOf(at, d) * 0.5 / ends.Count;
                    }
                return extra - (level == TkLevel.Beginner ? 5 : 30);
            }
            case TkCard.LuringTiger:
            {
                int at = (g.Players[target].Position - 3 + TkBoard.Size) % TkBoard.Size;
                if (g.OwnerOf(at) == seat) return TollFor(g, target, at, 7) - keep;
                return TkBoard.Spaces[at].Kind is TkKind.Huarong or TkKind.Levy ? 65 - keep : -1;
            }
            case TkCard.FeintEast:
            {
                double Ahead(int s, int from) => Enumerable.Range(2, 11).Sum(d => Chance(d) * BestEnd(g, s, from, d));
                int mine = g.Players[seat].Position, theirs = g.Players[target].Position;
                double gain = Ahead(seat, theirs) - Ahead(seat, mine);
                if (level == TkLevel.Difficult) gain += (Ahead(target, theirs) - Ahead(target, mine)) * 0.4;
                return gain - keep;
            }
            case TkCard.WarOfWords:
                return level == TkLevel.Beginner ? 10 : 20 + g.Players[target].Hand.Count + (g.WealthOf(target) / 1000.0);
            case TkCard.FivePasses:
            {
                double saved = Enumerable.Range(2, 11).Sum(d => TkBoard.Spaces.Where(s => s.Kind == TkKind.Pass && s.Index > g.Players[seat].Position)
                    .Sum(s => TollFor(g, seat, s.Index, d) / 11.0 / 7));
                return saved - (level == TkLevel.Beginner ? 5 : 40);
            }
            case TkCard.LoneRider:
                return level == TkLevel.Beginner || WantsOut(g, seat, level) ? 20 : -1;
            default:
                return -1;
        }
    }
}
