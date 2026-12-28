namespace GameWeb.Games.ThreeKingdoms;

/// <summary>锦囊: kept in hand (at most 3) and played on your turn, or in answer to the moment named.</summary>
public enum TkCard
{
    EmptyFort, BorrowingArrows, RedCliffs, EastWind, GardenOath, SelfWound, ChainedShips,
    LuringTiger, FeintEast, LoneRider, FivePasses, ThreeVisits, WarOfWords, PlumsAhead,
}

/// <summary>天时: drawn and resolved at once.</summary>
public enum TkEvent
{
    YellowTurbans, BumperHarvest, ImperialGift, MilitaryFarms, BirthdayBanquet, CallForTalent, SummonedToCourt,
    MarchOnLuoyang, LostAtHuarong, Plague, Flood, Earthquake, SowingDiscord,
}

/// <summary>What a player has to choose when playing a card.</summary>
public enum TkTarget { None, Rival, RivalCity, Steps, Province }

public enum TkLord { CaoCao, LiuBei, SunQuan, YuanShao, LuBu, ZhugeLiang }

public static class TkCards
{
    public const int HandLimit = 3;

    public static int Copies(TkCard card) => card is TkCard.EmptyFort or TkCard.EastWind ? 2 : 1;
    public static int Copies(TkEvent e) => e == TkEvent.BumperHarvest ? 2 : 1;

    public static List<TkCard> Deck() => Enum.GetValues<TkCard>().SelectMany(c => Enumerable.Repeat(c, Copies(c))).ToList();
    public static List<TkEvent> Events() => Enum.GetValues<TkEvent>().SelectMany(e => Enumerable.Repeat(e, Copies(e))).ToList();

    public static TkTarget TargetOf(TkCard card) => card switch
    {
        TkCard.RedCliffs => TkTarget.RivalCity,
        TkCard.EastWind => TkTarget.Steps,
        TkCard.ChainedShips => TkTarget.Province,
        TkCard.GardenOath or TkCard.LuringTiger or TkCard.FeintEast or TkCard.WarOfWords => TkTarget.Rival,
        _ => TkTarget.None,
    };
}
