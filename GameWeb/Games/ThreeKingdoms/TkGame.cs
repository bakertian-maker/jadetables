namespace GameWeb.Games.ThreeKingdoms;

public enum TkPhase
{
    /// <summary>The player whose turn it is may play a card and manage cities, then rolls (or gets out of the Dungeon).</summary>
    Roll,
    /// <summary>Sun Quan has rolled and may roll again.</summary>
    Reroll,
    /// <summary>The roll carries the lord past a shortcut: they choose the road.</summary>
    Fork,
    /// <summary>A lord is on the way round the board; <see cref="TkGame.Advance"/> lets them arrive.</summary>
    Moving,
    /// <summary>A 天时 card lies face up; <see cref="TkGame.Advance"/> makes it happen.</summary>
    Event,
    Buy, Upgrade,
    /// <summary>The toll is paid; the city may be won over from its lord (招降).</summary>
    TakeOver,
    /// <summary>A payment is due that a card in hand could answer.</summary>
    Answer,
    /// <summary>The player must find money by selling upgrades and mortgaging.</summary>
    Raise,
    /// <summary>A rival has been offered a deal and says yes or no; then the lord who asked goes on with their turn.</summary>
    Trade,
    /// <summary>Zhuge Liang keeps one of two cards.</summary>
    Choose,
    /// <summary>Four cards in hand: one must go.</summary>
    Discard,
    GameOver,
}

public enum TkActionType { Roll, KeepRoll, Reroll, TakeRoad, Construct, PayBail, PlayCard, Buy, Upgrade, Build, TakeOver, Decline, Pay, Mortgage, Redeem, SellUpgrade, ChooseCard, DiscardCard, OfferTrade, AcceptTrade, RefuseTrade }

/// <param name="A">The road taken (its place in <see cref="TkGame.Roads"/>), the card played, chosen or thrown away, or the space to mortgage, redeem or sell from.</param>
/// <param name="B">The <see cref="TkBuilding"/> to put up, or a card's target: a seat, a space, a number of steps or a province.</param>
/// <param name="Trade">The deal offered.</param>
public readonly record struct TkAction(TkActionType Type, int A = -1, int B = -1, TkTrade? Trade = null);

public enum TkDebt { Toll, Levy, Bail, Plague, Earthquake }

public enum TkLogKind
{
    Salary, Rolled, Bought, Upgraded, Toll, TollFree, Levy, LevyFree, Audience, ToDungeon, LeftDungeon, Bail, DrewCard, PlayedCard,
    Event, Paid, Received, TookOver, Mortgaged, Redeemed, SoldUpgrade, CityLost, Bankrupt, Resigned, StaysInDungeon, Shortcut, Constructed, Markets, MusicCard,
    TradeOffered, Traded, TradeRefused,
}

/// <summary>One thing that happened. What A, B and C mean depends on the kind (see where it is logged).</summary>
public sealed record TkLogEntry(int Round, int Seat, TkLogKind Kind, int A = -1, int B = -1, int C = -1, TkTrade? Trade = null);

public sealed class TkPlayer
{
    public required TkLord Lord { get; init; }
    public int Money { get; internal set; }
    public int Position { get; internal set; }
    public bool Out { get; internal set; }
    public bool InDungeon { get; internal set; }
    public int DungeonTurns { get; internal set; }
    public List<TkCard> Hand { get; } = [];
    /// <summary>The next toll paid to this player is doubled (苦肉计).</summary>
    public bool DoubleNextToll { get; internal set; }
    public bool FreePasses { get; internal set; }
    public bool FreeUpgrade { get; internal set; }
    /// <summary>This player's tolls in this province are 50% higher until their next turn (连环计).</summary>
    public TkProvince? Chained { get; internal set; }
    /// <summary>The round of this player's last offer of a deal, and by space: from which round it makes sense to ask for it again after a no. Only the computer looks at these.</summary>
    public int LastOffer { get; internal set; } = -100;
    public int[] AskAgain { get; } = new int[TkBoard.Size];
    /// <summary>Turns until Sun Quan may roll again.</summary>
    public int RerollWait { get; internal set; }
    /// <summary>By seat: no tolls between the two up to and including this round (桃园结义).</summary>
    public int[] OathUntil { get; } = new int[4];
}

public sealed class TkSettings
{
    /// <summary>Rounds until the richest lord wins; 0 = play until one is left.</summary>
    public int Rounds { get; set; } = 30;
    public bool Powers { get; set; } = true;
    /// <summary>Every lord starts with the city history knows them by.</summary>
    public bool HomeCities { get; set; }
    /// <summary>The money every lord starts with.</summary>
    public int StartMoney { get; set; } = TkGame.StartMoneyChoices[0];
    public required IReadOnlyList<TkLord> Lords { get; init; }
}

/// <summary>
/// 富甲三国 (Three Kingdoms Tycoon): roll, travel round Han-dynasty China, buy cities, upgrade them and collect tolls. The rules
/// only: no timers and no I/O. Movement and event cards wait for <see cref="Advance"/>, so a room can show them first.
/// </summary>
public sealed class TkGame
{
    /// <summary>What the host can choose from; the first is the usual one.</summary>
    public static readonly int[] StartMoneyChoices = [2000, 3000, 4000];
    public const int AudienceMoney = 200, LevyMoney = 100, BailMoney = 50, MaxCapitals = 2, MaxDungeonTurns = 3, RerollEvery = 7, ZhugeCards = 3, LiuBeiDiscount = 25, CaoCaoSalary = 30, YuanShaoMoney = 350, LaterSeatMoney = 40, WarFrom = 30, MaxTakeOverStage = 2, TakeOverPercent = 150, OffersPerTurn = 2;
    /// <summary>Even "to the end" stops here, and the richest lord wins: salaries could keep two careful lords going for ever.</summary>
    public const int LongestGame = 100;

    readonly Random _rng;
    readonly TkPlayer[] _players;
    readonly int[] _owner = Enumerable.Repeat(-1, TkBoard.Size).ToArray();
    readonly int[] _stage = new int[TkBoard.Size];
    readonly TkBuilding[] _building = new TkBuilding[TkBoard.Size];
    readonly bool[] _mortgaged = new bool[TkBoard.Size];
    readonly List<TkCard> _deck, _discards = [];
    readonly List<TkEvent> _events, _usedEvents = [];
    readonly List<TkLogEntry> _log = [];
    readonly List<TkMonth> _months = [];
    Action? _afterDebt;
    bool _lured;
    int _doubles;

    public TkGame(TkSettings settings, Random? rng = null)
    {
        Settings = settings;
        _rng = rng ?? Random.Shared;
        if (settings.Lords.Count is < 2 or > 4) throw new ArgumentException("2 to 4 lords", nameof(settings));
        _deck = Shuffled(TkCards.Deck());
        _events = Shuffled(TkCards.Events());
        _players = settings.Lords.Select(l => new TkPlayer { Lord = l, Money = settings.StartMoney + (Has(l, TkLord.YuanShao) ? YuanShaoMoney : 0) }).ToArray();
        FirstSeat = Current = _rng.Next(_players.Length);
        // Going first is worth a little, so each later lord starts with a little more.
        for (int i = 1; i < _players.Length; i++) _players[(FirstSeat + i) % _players.Length].Money += LaterSeatMoney * i;
        if (settings.HomeCities)
        {
            for (int s = 0; s < _players.Length; s++)
            {
                var (home, money) = TkBoard.HomeOf(_players[s].Lord);
                _owner[home] = s;
                _players[s].Money += money;
            }
        }
        FromCourt = _players.Sum(p => p.Money);
        foreach (var p in _players)
            for (int i = Has(p.Lord, TkLord.ZhugeLiang) ? ZhugeCards : 1; i > 0; i--) p.Hand.Add(Draw());
        BeginTurn();
    }

    public TkSettings Settings { get; }
    public IReadOnlyList<TkPlayer> Players => _players;
    public TkPhase Phase { get; private set; }
    /// <summary>Whose turn it is.</summary>
    public int Current { get; private set; }
    public int FirstSeat { get; }
    /// <summary>Who has to act now: usually <see cref="Current"/>, but a lured rival acts on the space they were moved to.</summary>
    public int Actor { get; private set; }
    public int Round { get; internal set; } = 1;
    /// <summary>The last roll (0, 0 before any). A move chosen with 借东风 is (steps, 0).</summary>
    public (int A, int B) Dice { get; private set; }
    /// <summary>Goes up with every roll, so the table can animate each one once.</summary>
    public int RollNumber { get; private set; }
    /// <summary>The spaces the moving lord steps on, ending where they arrive.</summary>
    public IReadOnlyList<int> Path { get; private set; } = [];
    /// <summary>At a fork: the ways this roll can go, each a list of the spaces stepped on.</summary>
    public IReadOnlyList<IReadOnlyList<int>> Roads { get; private set; } = [];
    public TkEvent? OpenEvent { get; private set; }
    /// <summary>One card has been played before rolling this turn.</summary>
    public bool CardPlayed { get; private set; }
    /// <summary>One city has been built up, or given a special building, before rolling this turn.</summary>
    public bool Built { get; private set; }
    /// <summary>The deal a rival is thinking about.</summary>
    public TkTrade? OpenTrade { get; private set; }
    /// <summary>Deals offered this turn.</summary>
    public int Offers { get; private set; }
    public int DebtAmount { get; private set; }
    /// <summary>The seat owed, or -1 for the court.</summary>
    public int DebtTo { get; private set; } = -1;
    public TkDebt DebtKind { get; private set; }
    public IReadOnlyList<TkCard> Offer { get; private set; } = [];
    public IReadOnlyList<int> Winners { get; private set; } = [];
    public IReadOnlyList<TkLogEntry> Log => _log;
    /// <summary>Everybody's wealth at the start of each round, and at the end.</summary>
    public IReadOnlyList<TkMonth> Months => _months;
    /// <summary>Changes with every step of the game.</summary>
    public int Version { get; private set; }
    /// <summary>Money the court has paid out, and taken in. Players' money is always the difference.</summary>
    public long FromCourt { get; private set; }
    public long ToCourt { get; private set; }

    public int OwnerOf(int space) => _owner[space];
    public int StageOf(int space) => _stage[space];
    public TkBuilding BuildingOf(int space) => _building[space];
    /// <summary>Whether a city's special building is at work: not while the city is mortgaged.</summary>
    bool Works(int space, TkBuilding building) => _building[space] == building && !_mortgaged[space];
    public bool IsMortgaged(int space) => _mortgaged[space];
    public IEnumerable<int> Owned(int seat) => Enumerable.Range(0, TkBoard.Size).Where(i => _owner[i] == seat);
    public int CityCount(int seat) => Owned(seat).Count(i => TkBoard.Spaces[i].IsCity);
    public int Capitals(int seat) => Owned(seat).Count(i => _stage[i] == TkBoard.Capital);
    public bool HasProvince(int seat, TkProvince province) => TkBoard.CitiesOf(province).All(i => _owner[i] == seat);
    int Alive => _players.Count(p => !p.Out);
    bool Has(TkLord lord, TkLord power) => Settings.Powers && lord == power;
    bool Has(int seat, TkLord power) => Has(_players[seat].Lord, power);

    /// <summary>0 magistrate, 1 governor, 2 provincial lord, 3 king.</summary>
    public int RankOf(int seat) => Capitals(seat) > 0 ? 3 : (CityCount(seat) + Owned(seat).Count(i => Works(i, TkBuilding.Housing))) switch { >= 12 => 3, >= 8 => 2, >= 4 => 1, _ => 0 };

    public static readonly int[] SalaryByRank = [150, 175, 200, 250];
    public int SalaryOf(int seat) => SalaryByRank[RankOf(seat)] + (Has(seat, TkLord.CaoCao) ? CaoCaoSalary : 0);

    /// <summary>Money, cities, upgrades and cards; what decides a game with a round limit.</summary>
    public int WealthOf(int seat) => _players[seat].Out ? 0 : _players[seat].Money + 50 * _players[seat].Hand.Count
        + Owned(seat).Sum(i => _mortgaged[i] ? TkBoard.Spaces[i].Price / 2 : Spent(i));

    /// <summary>What has been spent on a space: its price, its stages and its special building.</summary>
    int Spent(int space) => TkBoard.Spaces[space].Price + _stage[space] * TkBoard.Spaces[space].UpgradeCost + TkBoard.Spaces[space].BuildingCost(_building[space]);

    /// <summary>What a seat's markets pay every month.</summary>
    public int MarketsOf(int seat) => Owned(seat).Where(i => Works(i, TkBuilding.Market)).Sum(i => TkBoard.Spaces[i].MarketIncome);

    /// <summary>乱世: in a game to the end, tolls rise a tenth every round from round 31, so that it does end.</summary>
    public double WarTolls => Settings.Rounds == 0 && Round > WarFrom ? 1 + (Round - WarFrom) * 0.1 : 1;

    /// <summary>What a rival who stops on a space pays now, before their own cards.</summary>
    public int TollOf(int space, int dice)
    {
        int owner = _owner[space];
        if (owner < 0 || _mortgaged[space]) return 0;
        var s = TkBoard.Spaces[space];
        double toll = s.Kind switch
        {
            TkKind.Pass => TkBoard.PassToll[Owned(owner).Count(i => TkBoard.Spaces[i].Kind == TkKind.Pass)],
            TkKind.Works => dice * (Owned(owner).Count(i => TkBoard.Spaces[i].Kind == TkKind.Works) == 2 ? 10 : 4),
            _ => s.CityToll(_stage[space], HasProvince(owner, s.Province!.Value)),
        };
        if (s.IsCity)
        {
            if (_stage[space] >= 3 && Has(owner, TkLord.LuBu)) toll *= 1.3;
            if (_building[space] == TkBuilding.Tavern) toll += s.TavernToll;
            if (_players[owner].Chained == s.Province) toll *= 1.5;
        }
        toll *= WarTolls;
        return s.IsCity || WarTolls > 1 ? TkBoard.Round5(toll) : (int)toll;
    }

    /// <summary>What a rival is paid for a city that is won over: half as much again as was spent on it. 0 if it can't be.</summary>
    public int TakeOverCost(int space)
    {
        var s = TkBoard.Spaces[space];
        return !s.IsCity || _owner[space] < 0 || _mortgaged[space] || _stage[space] > MaxTakeOverStage ? 0
            : TkBoard.Round5(Spent(space) * TakeOverPercent / 100.0);
    }

    public int UpgradeCostFor(int seat, int space)
    {
        if (_players[seat].FreeUpgrade) return 0;
        return Discounted(seat, TkBoard.Spaces[space].UpgradeCost);
    }

    /// <summary>What a special building costs this lord here.</summary>
    public int BuildingCostFor(int seat, int space, TkBuilding building) => Discounted(seat, TkBoard.Spaces[space].BuildingCost(building));

    int Discounted(int seat, int cost)
    {
        return Has(seat, TkLord.LiuBei) ? TkBoard.Round5(cost * (100 - LiuBeiDiscount) / 100.0) : cost;
    }

    /// <summary>Whether the rules let this seat raise a city one stage (money aside).</summary>
    public bool CanUpgrade(int seat, int space)
    {
        var s = TkBoard.Spaces[space];
        if (!s.IsCity || _owner[space] != seat || _mortgaged[space] || _stage[space] >= TkBoard.Capital) return false;
        return _stage[space] + 1 < TkBoard.Capital || (HasProvince(seat, s.Province!.Value) && Capitals(seat) < MaxCapitals);
    }

    /// <summary>Whether the rules let this seat put up or change the special building in a city (money aside): it needs walls first.</summary>
    public bool CanHaveBuilding(int seat, int space) => TkBoard.Spaces[space].IsCity && _owner[space] == seat && !_mortgaged[space] && _stage[space] > 0;

    /// <summary>The most a player could have in hand after selling and mortgaging everything.</summary>
    public int CanRaise(int seat) => _players[seat].Money + Owned(seat).Where(i => !_mortgaged[i])
        .Sum(i => TkBoard.Spaces[i].MortgageValue + _stage[i] * TkBoard.Spaces[i].StageValue);

    // ---- Turns ----

    void NoteWealth() => _months.Add(new TkMonth(Round, Enumerable.Range(0, _players.Length).Select(WealthOf).ToArray()));

    void BeginTurn()
    {
        if (_months.Count == 0 || _months[^1].Round != Round) NoteWealth();
        var p = _players[Current];
        Actor = Current;
        CardPlayed = false;
        Built = false;
        Offers = 0;
        _doubles = 0;
        _lured = false;
        p.Chained = null;
        if (p.RerollWait > 0) p.RerollWait--;
        int salary = SalaryOf(Current);
        CourtPays(Current, salary);
        Say(Current, TkLogKind.Salary, salary, RankOf(Current));
        if (MarketsOf(Current) is var income and > 0)
        {
            CourtPays(Current, income);
            Say(Current, TkLogKind.Markets, income);
        }
        Phase = TkPhase.Roll;
        Version++;
    }

    void NextTurn()
    {
        if (Alive <= 1) { Finish(); return; }
        do
        {
            Current = (Current + 1) % _players.Length;
            if (Current == FirstSeat) Round++;
        } while (_players[Current].Out);
        if (Round > (Settings.Rounds > 0 ? Settings.Rounds : LongestGame)) { Round--; Finish(); return; }
        BeginTurn();
    }

    void Finish()
    {
        int best = Enumerable.Range(0, _players.Length).Where(s => !_players[s].Out).Max(WealthOf);
        Winners = Enumerable.Range(0, _players.Length).Where(s => !_players[s].Out && WealthOf(s) == best).ToList();
        NoteWealth();
        Phase = TkPhase.GameOver;
        Actor = -1;
        Version++;
    }

    /// <summary>The lord who moved has done everything on their space.</summary>
    void LandingDone()
    {
        OpenEvent = null;
        if (Alive <= 1) { Finish(); return; }
        Actor = Current;
        if (_lured)
        {
            // It was a rival who acted; the player who lured them still has to roll.
            _lured = false;
            Phase = TkPhase.Roll;
            Version++;
            return;
        }
        var p = _players[Current];
        if (!p.Out && !p.InDungeon && _doubles > 0 && Dice.A == Dice.B)
        {
            Phase = TkPhase.Roll;
            Version++;
        }
        else NextTurn();
    }

    /// <summary>Lets a moving lord arrive, or an open event happen. The room calls it once everyone has seen it.</summary>
    public bool Advance()
    {
        if (Phase == TkPhase.Moving)
        {
            _players[Actor].Position = Path[^1];
            Path = [];
            Land();
        }
        else if (Phase == TkPhase.Event) Happen(OpenEvent!.Value);
        else return false;
        return true;
    }

    // ---- Actions ----

    /// <summary>Does what a player asks, if the rules allow it now.</summary>
    public bool Apply(int seat, TkAction a)
    {
        if (Phase is TkPhase.GameOver or TkPhase.Moving or TkPhase.Event || seat != Actor) return false;
        bool ok = a.Type switch
        {
            TkActionType.Mortgage => Mortgage(seat, a.A),
            TkActionType.SellUpgrade => SellUpgrade(seat, a.A),
            TkActionType.Redeem => Redeem(seat, a.A),
            TkActionType.PlayCard => PlayCard(seat, a.A, a.B),
            TkActionType.Roll => Phase == TkPhase.Roll && Roll(),
            TkActionType.PayBail => PayBail(seat),
            TkActionType.KeepRoll => Phase == TkPhase.Reroll && Go(),
            TkActionType.Reroll => Phase == TkPhase.Reroll && RollAgain(),
            TkActionType.TakeRoad => TakeRoad(seat, a.A),
            TkActionType.Buy => Phase == TkPhase.Buy && Buy(seat, TkBoard.Spaces[_players[seat].Position].Price),
            TkActionType.Upgrade => Phase == TkPhase.Upgrade && Raise(seat, _players[seat].Position) && Done(),
            TkActionType.Build => CanBuild(seat, a.A) && Raise(seat, a.A) && (Built = true),
            TkActionType.Construct => Construct(seat, a.A, (TkBuilding)a.B),
            TkActionType.TakeOver => Phase == TkPhase.TakeOver && TakeOver(seat),
            TkActionType.Decline => Phase is TkPhase.Buy or TkPhase.Upgrade or TkPhase.TakeOver && Done(),
            TkActionType.Pay => Phase == TkPhase.Answer && Settle(),
            TkActionType.ChooseCard => Choose(seat, a.A),
            TkActionType.DiscardCard => Discard(seat, a.A),
            TkActionType.OfferTrade => a.Trade is { } offer && offer.From == seat && OfferTrade(offer),
            TkActionType.AcceptTrade => Phase == TkPhase.Trade && AnswerTrade(true),
            TkActionType.RefuseTrade => Phase == TkPhase.Trade && AnswerTrade(false),
            _ => false,
        };
        if (ok) Version++;
        return ok;
    }

    bool Done()
    {
        LandingDone();
        return true;
    }

    bool Roll()
    {
        ThrowDice();
        // Not in the age of war: with the high tolls a second roll won him a third of the long games.
        if (Has(Current, TkLord.SunQuan) && _players[Current].RerollWait == 0 && WarTolls <= 1)
        {
            Phase = TkPhase.Reroll;
            return true;
        }
        return Go();
    }

    bool RollAgain()
    {
        _players[Current].RerollWait = RerollEvery;
        ThrowDice();
        return Go();
    }

    void ThrowDice()
    {
        Dice = (_rng.Next(1, 7), _rng.Next(1, 7));
        RollNumber++;
        Say(Current, TkLogKind.Rolled, Dice.A, Dice.B);
    }

    /// <summary>Acts on the roll that stands.</summary>
    bool Go()
    {
        var p = _players[Current];
        bool isDouble = Dice.A == Dice.B;
        int steps = Dice.A + Dice.B;
        if (p.InDungeon)
        {
            _doubles = 0;   // a double that opens the door doesn't also give another roll
            if (isDouble) Release(Current);
            else if (++p.DungeonTurns < MaxDungeonTurns)
            {
                Say(Current, TkLogKind.StaysInDungeon, p.DungeonTurns);
                NextTurn();
                return true;
            }
            else
            {
                Owe(Current, -1, BailMoney, TkDebt.Bail, () => { Release(Current); StartMove(Current, steps); });
                return true;
            }
        }
        else if (isDouble && ++_doubles == 3)
        {
            _doubles = 0;
            SendToDungeon(Current);
            LandingDone();
            return true;
        }
        else if (!isDouble) _doubles = 0;
        StartMove(Current, steps);
        return true;
    }

    void StartMove(int seat, int steps)
    {
        Roads = TkBoard.Roads(_players[seat].Position, steps);
        Actor = seat;
        if (Roads.Count == 1) { TakeRoad(seat, 0); return; }
        Phase = TkPhase.Fork;
        Version++;
    }

    bool TakeRoad(int seat, int road)
    {
        if (road < 0 || road >= Roads.Count) return false;
        var path = Roads[road];
        Roads = [];
        foreach (var s in TkBoard.ShortcutsOn(_players[seat].Position, path)) Say(seat, TkLogKind.Shortcut, s.From);
        MoveAlong(seat, path);
        return true;
    }

    /// <summary>Along the main road, without a choice: cards and events that move a lord. Fewer than 0 steps goes back.</summary>
    void March(int seat, int steps)
    {
        int from = _players[seat].Position, dir = Math.Sign(steps);
        MoveAlong(seat, Enumerable.Range(1, Math.Abs(steps)).Select(i => (from + dir * i + TkBoard.Size) % TkBoard.Size).ToList());
    }

    void MoveAlong(int seat, IReadOnlyList<int> path)
    {
        Actor = seat;
        Path = path;
        Phase = TkPhase.Moving;
        Version++;
        if (path.Contains(TkBoard.Court)) _players[seat].FreePasses = false;
    }

    void Land()
    {
        int seat = Actor;
        var p = _players[seat];
        var s = TkBoard.Spaces[p.Position];
        Version++;
        switch (s.Kind)
        {
            case TkKind.Court:
                CourtPays(seat, AudienceMoney);
                Say(seat, TkLogKind.Audience, AudienceMoney);
                LandingDone();
                break;
            case TkKind.City or TkKind.Pass or TkKind.Works:
                int owner = _owner[s.Index];
                if (owner < 0)
                {
                    if (CanRaise(seat) >= s.Price || CanUseThreeVisits(seat, s)) Phase = TkPhase.Buy;
                    else LandingDone();
                }
                else if (owner == seat)
                {
                    if (CanUpgrade(seat, s.Index) && CanRaise(seat) >= UpgradeCostFor(seat, s.Index)) Phase = TkPhase.Upgrade;
                    else LandingDone();
                }
                else
                {
                    if (Works(s.Index, TkBuilding.MusicHouse)) MusicCard(owner);
                    PayToll(seat, owner, s);
                }
                break;
            case TkKind.Levy:
                Owe(seat, -1, LevyMoney, TkDebt.Levy, LandingDone);
                break;
            case TkKind.Stratagem or TkKind.Garden:
                DrawFor(seat);
                break;
            case TkKind.Fortune:
                if (_events.Count == 0) { _events.AddRange(Shuffled(_usedEvents)); _usedEvents.Clear(); }
                OpenEvent = _events[^1];
                _events.RemoveAt(_events.Count - 1);
                _usedEvents.Add(OpenEvent.Value);
                Say(seat, TkLogKind.Event, (int)OpenEvent.Value);
                Phase = TkPhase.Event;
                break;
            case TkKind.Huarong:
                SendToDungeon(seat);
                LandingDone();
                break;
            default:
                LandingDone();
                break;
        }
    }

    bool CanUseThreeVisits(int seat, TkSpace s) => s.IsCity && _players[seat].Hand.Contains(TkCard.ThreeVisits) && _players[seat].Money >= s.VisitPrice;

    void PayToll(int seat, int owner, TkSpace s)
    {
        var p = _players[seat];
        int toll = TollOf(s.Index, Dice.A + Dice.B);
        if (toll == 0) { LandingDone(); return; }
        if (p.OathUntil[owner] >= Round || (s.Kind == TkKind.Pass && p.FreePasses))
        {
            Say(seat, TkLogKind.TollFree, owner, s.Index);
            LandingDone();
            return;
        }
        if (_players[owner].DoubleNextToll) toll *= 2;
        Owe(seat, owner, toll, TkDebt.Toll, () => OfferTakeOver(seat));
    }

    // ---- Paying ----

    void CourtPays(int seat, int money)
    {
        _players[seat].Money += money;
        FromCourt += money;
    }

    void PayCourt(int seat, int money)
    {
        _players[seat].Money -= money;
        ToCourt += money;
    }

    void Owe(int seat, int to, int amount, TkDebt kind, Action then)
    {
        Actor = seat;
        DebtTo = to;
        DebtAmount = amount;
        DebtKind = kind;
        _afterDebt = then;
        bool canAnswer = (kind == TkDebt.Toll && _players[seat].Hand.Contains(TkCard.EmptyFort))
            || (kind == TkDebt.Levy && _players[seat].Hand.Contains(TkCard.PlumsAhead));
        if (canAnswer) Phase = TkPhase.Answer;
        else Settle();
    }

    /// <summary>Pays the open debt, or asks the player to raise the money, or puts them out of the game.</summary>
    bool Settle()
    {
        var p = _players[Actor];
        if (p.Money < DebtAmount)
        {
            if (CanRaise(Actor) >= DebtAmount) Phase = TkPhase.Raise;
            else GoBankrupt(Actor, DebtTo);
            Version++;
            return true;
        }
        if (DebtTo >= 0)
        {
            p.Money -= DebtAmount;
            _players[DebtTo].Money += DebtAmount;
            if (DebtKind == TkDebt.Toll) _players[DebtTo].DoubleNextToll = false;
        }
        else PayCourt(Actor, DebtAmount);
        Say(Actor, DebtKind switch
        {
            TkDebt.Toll => TkLogKind.Toll,
            TkDebt.Levy => TkLogKind.Levy,
            TkDebt.Bail => TkLogKind.Bail,
            _ => TkLogKind.Paid,
        }, DebtTo, p.Position, DebtAmount);
        CloseDebt();
        return true;
    }

    void CloseDebt()
    {
        var then = _afterDebt!;
        _afterDebt = null;
        DebtAmount = 0;
        DebtTo = -1;
        then();
    }

    /// <summary>A gift from a rival; one who is short gives what they have, and is never ruined by it.</summary>
    int Give(int from, int to, int money)
    {
        money = Math.Min(money, _players[from].Money);
        _players[from].Money -= money;
        _players[to].Money += money;
        return money;
    }

    int TakeFromRivals(int seat, int each) => Rivals(seat).Sum(r => Give(r, seat, each));

    public IEnumerable<int> Rivals(int seat) => Enumerable.Range(0, _players.Length).Where(s => s != seat && !_players[s].Out);

    void GoBankrupt(int seat, int creditor)
    {
        if (creditor >= 0) Give(seat, creditor, _players[seat].Money);
        Say(seat, TkLogKind.Bankrupt, creditor);
        Remove(seat);
    }

    /// <summary>Takes a player out: money and cities go back to the court, and the game goes on without them.</summary>
    void Remove(int seat)
    {
        var p = _players[seat];
        PayCourt(seat, p.Money);
        p.Out = true;
        p.InDungeon = false;
        _discards.AddRange(p.Hand);
        p.Hand.Clear();
        foreach (int i in Owned(seat).ToList())
        {
            _owner[i] = -1;
            _stage[i] = 0;
            _building[i] = TkBuilding.None;
            _mortgaged[i] = false;
        }
        if (DebtTo == seat) DebtTo = -1;
        var trade = OpenTrade;
        if (trade?.From == seat || trade?.To == seat) OpenTrade = null;
        if (Alive <= 1) { Finish(); return; }
        if (trade?.To == seat)
        {
            // Nobody is left to answer: the lord who asked goes on.
            BackToRoll();
            return;
        }
        if (Actor != seat && Current != seat)
        {
            // The city on offer was theirs.
            if (Phase == TkPhase.TakeOver && _owner[_players[Actor].Position] < 0) LandingDone();
            return;
        }
        _discards.AddRange(Offer);
        Offer = [];
        Path = [];
        Roads = [];
        OpenEvent = null;
        _afterDebt = null;
        DebtAmount = 0;
        DebtTo = -1;
        if (Current == seat) NextTurn();
        else LandingDone();
    }

    public bool Resign(int seat)
    {
        if (Phase == TkPhase.GameOver || _players[seat].Out) return false;
        Say(seat, TkLogKind.Resigned);
        Remove(seat);
        Version++;
        return true;
    }

    // ---- Cities ----

    bool Buy(int seat, int price)
    {
        int at = _players[seat].Position;
        if (_players[seat].Money < price) return false;
        PayCourt(seat, price);
        _owner[at] = seat;
        Say(seat, TkLogKind.Bought, at, price);
        return Done();
    }

    /// <summary>Before rolling, a lord may build up one of their cities, wherever they are.</summary>
    public bool CanBuild(int seat, int space) => Phase == TkPhase.Roll && seat == Actor && !Built && space is >= 0 and < TkBoard.Size
        && CanUpgrade(seat, space) && _players[seat].Money >= UpgradeCostFor(seat, space);

    bool Raise(int seat, int space)
    {
        int cost = UpgradeCostFor(seat, space);
        if (!CanUpgrade(seat, space) || _players[seat].Money < cost) return false;
        PayCourt(seat, cost);
        _players[seat].FreeUpgrade = false;
        _stage[space]++;
        Say(seat, TkLogKind.Upgraded, space, _stage[space], cost);
        return true;
    }

    bool Construct(int seat, int space, TkBuilding building)
    {
        if (Phase != TkPhase.Roll || Built || space is < 0 or >= TkBoard.Size || building is < TkBuilding.Market or > TkBuilding.Housing) return false;
        int cost = BuildingCostFor(seat, space, building);
        if (!CanHaveBuilding(seat, space) || _building[space] == building || _players[seat].Money < cost) return false;
        PayCourt(seat, cost);
        _building[space] = building;
        Built = true;
        Say(seat, TkLogKind.Constructed, space, (int)building, cost);
        return true;
    }

    /// <summary>A rival has stopped at a music house: its lord hears something useful, if there is room in their hand.</summary>
    void MusicCard(int owner)
    {
        if (_players[owner].Hand.Count >= TkCards.HandLimit || _deck.Count + _discards.Count == 0) return;
        _players[owner].Hand.Add(Draw());
        Say(owner, TkLogKind.MusicCard, _players[Actor].Position);
    }

    void OfferTakeOver(int seat)
    {
        int cost = TakeOverCost(_players[seat].Position);
        if (cost > 0 && CanRaise(seat) >= cost) Phase = TkPhase.TakeOver;
        else LandingDone();
    }

    bool TakeOver(int seat)
    {
        int at = _players[seat].Position, cost = TakeOverCost(at), from = _owner[at];
        if (cost == 0 || _players[seat].Money < cost) return false;
        Give(seat, from, cost);
        _owner[at] = seat;
        Say(seat, TkLogKind.TookOver, at, from, cost);
        return Done();
    }

    // ---- Deals ----

    /// <summary>What can be traded: any place without a governor's hall or a capital, as with winning a city over.</summary>
    public bool CanChangeHands(int space) => space is >= 0 and < TkBoard.Size && _owner[space] >= 0 && _stage[space] <= MaxTakeOverStage;

    /// <summary>Before rolling, a lord may offer rivals a deal, twice a turn at most.</summary>
    public bool CanOffer(int seat) => Phase == TkPhase.Roll && seat == Actor && seat == Current && Offers < OffersPerTurn && Alive > 1;

    /// <summary>Whether a deal is allowed: both sides give something, at least one place changes hands, and whoever pays has the money.</summary>
    public bool CanTrade(TkTrade t)
    {
        if (!CanOffer(t.From) || t.To < 0 || t.To >= _players.Length || t.To == t.From || _players[t.To].Out) return false;
        if (t.Gives.Count + t.Gets.Count == 0 || (t.Gives.Count == 0 && t.Pays <= 0) || (t.Gets.Count == 0 && t.Pays >= 0)) return false;
        if (t.Gives.Distinct().Count() != t.Gives.Count || t.Gets.Distinct().Count() != t.Gets.Count) return false;
        return t.Gives.All(i => CanChangeHands(i) && _owner[i] == t.From) && t.Gets.All(i => CanChangeHands(i) && _owner[i] == t.To)
            && t.Pays <= _players[t.From].Money && t.Pays >= -_players[t.To].Money;
    }

    bool OfferTrade(TkTrade t)
    {
        // A copy, so that nobody can change it while it is being thought about.
        t = t with { Gives = [.. t.Gives.Order()], Gets = [.. t.Gets.Order()] };
        if (!CanTrade(t)) return false;
        Offers++;
        _players[t.From].LastOffer = Round;
        OpenTrade = t;
        _log.Add(new TkLogEntry(Round, t.From, TkLogKind.TradeOffered, t.To, Trade: t));
        Actor = t.To;
        Phase = TkPhase.Trade;
        return true;
    }

    bool AnswerTrade(bool yes)
    {
        var t = OpenTrade!;
        if (yes)
        {
            foreach (int i in t.Gives) _owner[i] = t.To;
            foreach (int i in t.Gets) _owner[i] = t.From;
            Give(t.From, t.To, t.PaidBy(t.From));
            Give(t.To, t.From, t.PaidBy(t.To));
        }
        else
            foreach (int i in t.Gets) _players[t.From].AskAgain[i] = Round + TkBot.AskAgainAfter;
        _log.Add(new TkLogEntry(Round, t.To, yes ? TkLogKind.Traded : TkLogKind.TradeRefused, t.From, Trade: t));
        BackToRoll();
        return true;
    }

    void BackToRoll()
    {
        OpenTrade = null;
        Actor = Current;
        Phase = TkPhase.Roll;
        Version++;
    }

    bool Owns(int seat, int space) => space is >= 0 and < TkBoard.Size && _owner[space] == seat;
    bool CanManage => Phase is TkPhase.Roll or TkPhase.Buy or TkPhase.Upgrade or TkPhase.TakeOver or TkPhase.Answer or TkPhase.Raise;

    public bool CanMortgage(int seat, int space) => CanManage && Owns(seat, space) && !_mortgaged[space] && _stage[space] == 0;
    public bool CanSellUpgrade(int seat, int space) => CanManage && Owns(seat, space) && _stage[space] > 0;
    public bool CanRedeem(int seat, int space) => CanManage && Phase != TkPhase.Raise && Owns(seat, space) && _mortgaged[space]
        && _players[seat].Money >= TkBoard.Spaces[space].RedeemCost;

    bool Mortgage(int seat, int space)
    {
        if (!CanMortgage(seat, space)) return false;
        _mortgaged[space] = true;
        CourtPays(seat, TkBoard.Spaces[space].MortgageValue);
        Say(seat, TkLogKind.Mortgaged, space, TkBoard.Spaces[space].MortgageValue);
        return Raised();
    }

    bool SellUpgrade(int seat, int space)
    {
        if (!CanSellUpgrade(seat, space)) return false;
        _stage[space]--;
        CourtPays(seat, TkBoard.Spaces[space].StageValue);
        Say(seat, TkLogKind.SoldUpgrade, space, TkBoard.Spaces[space].StageValue);
        return Raised();
    }

    bool Redeem(int seat, int space)
    {
        if (!CanRedeem(seat, space)) return false;
        _mortgaged[space] = false;
        PayCourt(seat, TkBoard.Spaces[space].RedeemCost);
        Say(seat, TkLogKind.Redeemed, space, TkBoard.Spaces[space].RedeemCost);
        return true;
    }

    /// <summary>After raising money: pays the debt as soon as there is enough.</summary>
    bool Raised()
    {
        if (Phase == TkPhase.Raise && _players[Actor].Money >= DebtAmount) return Settle();
        // Selling the province's stages while an upgrade is on offer can take the offer away.
        if (Phase == TkPhase.Upgrade && !CanUpgrade(Actor, _players[Actor].Position)) LandingDone();
        return true;
    }

    // ---- The Dungeon ----

    void SendToDungeon(int seat)
    {
        var p = _players[seat];
        p.Position = TkBoard.Dungeon;
        p.InDungeon = true;
        p.DungeonTurns = 0;
        Say(seat, TkLogKind.ToDungeon);
    }

    void Release(int seat)
    {
        _players[seat].InDungeon = false;
        _players[seat].DungeonTurns = 0;
        Say(seat, TkLogKind.LeftDungeon);
    }

    bool PayBail(int seat)
    {
        if (Phase != TkPhase.Roll || !_players[seat].InDungeon || _players[seat].Money < BailMoney) return false;
        PayCourt(seat, BailMoney);
        Say(seat, TkLogKind.Bail, -1, TkBoard.Dungeon, BailMoney);
        Release(seat);
        return true;
    }

    // ---- Cards ----

    TkCard Draw()
    {
        if (_deck.Count == 0) { _deck.AddRange(Shuffled(_discards)); _discards.Clear(); }
        var card = _deck[^1];
        _deck.RemoveAt(_deck.Count - 1);
        return card;
    }

    void DrawFor(int seat)
    {
        // With every card in somebody's hand there may be nothing left to draw.
        if (_deck.Count + _discards.Count == 0) { LandingDone(); return; }
        Say(seat, TkLogKind.DrewCard);
        if (Has(seat, TkLord.ZhugeLiang) && _deck.Count + _discards.Count >= 2)
        {
            Offer = [Draw(), Draw()];
            Phase = TkPhase.Choose;
            return;
        }
        Keep(seat, Draw());
    }

    void Keep(int seat, TkCard card)
    {
        _players[seat].Hand.Add(card);
        if (_players[seat].Hand.Count > TkCards.HandLimit) Phase = TkPhase.Discard;
        else LandingDone();
    }

    bool Choose(int seat, int card)
    {
        if (Phase != TkPhase.Choose || !Offer.Contains((TkCard)card)) return false;
        var rest = Offer.ToList();
        rest.Remove((TkCard)card);
        _discards.AddRange(rest);
        Offer = [];
        Keep(seat, (TkCard)card);
        return true;
    }

    bool Discard(int seat, int card)
    {
        if (Phase != TkPhase.Discard || !_players[seat].Hand.Remove((TkCard)card)) return false;
        _discards.Add((TkCard)card);
        return Done();
    }

    /// <summary>Whether a card in hand can be played now, for some target.</summary>
    public bool CanPlay(int seat, TkCard card) => TargetsFor(seat, card).Any();

    /// <summary>The targets a card can be played on now (a single -1 when it needs none); empty when it can't be played.</summary>
    public IReadOnlyList<int> TargetsFor(int seat, TkCard card)
    {
        if (seat != Actor || !_players[seat].Hand.Contains(card)) return [];
        var p = _players[seat];
        int[] self = [-1];
        switch (card)
        {
            case TkCard.EmptyFort: return Phase == TkPhase.Answer && DebtKind == TkDebt.Toll ? self : [];
            case TkCard.PlumsAhead: return Phase == TkPhase.Answer && DebtKind == TkDebt.Levy ? self : [];
            case TkCard.ThreeVisits: return Phase == TkPhase.Buy && CanUseThreeVisits(seat, TkBoard.Spaces[p.Position]) ? self : [];
        }
        if (Phase != TkPhase.Roll || CardPlayed) return [];
        return card switch
        {
            TkCard.LoneRider => p.InDungeon ? self : [],
            TkCard.EastWind => p.InDungeon ? [] : [1, 2, 3, 4, 5, 6],
            TkCard.SelfWound => p.Money >= 100 && !p.DoubleNextToll ? self : [],
            TkCard.FivePasses => p.FreePasses ? [] : self,
            TkCard.BorrowingArrows => self,
            TkCard.RedCliffs => Enumerable.Range(0, TkBoard.Size).Where(i => _owner[i] >= 0 && _owner[i] != seat && _stage[i] is > 0 and < TkBoard.Capital).ToList(),
            TkCard.ChainedShips => Enum.GetValues<TkProvince>().Where(v => TkBoard.CitiesOf(v).Any(i => _owner[i] == seat)).Select(v => (int)v).ToList(),
            TkCard.GardenOath => Rivals(seat).ToList(),
            TkCard.WarOfWords => Rivals(seat).Where(r => _players[r].Hand.Count > 0).ToList(),
            TkCard.LuringTiger => Rivals(seat).Where(r => !_players[r].InDungeon).ToList(),
            TkCard.FeintEast => p.InDungeon ? [] : Rivals(seat).Where(r => !_players[r].InDungeon && _players[r].Position != p.Position).ToList(),
            _ => [],
        };
    }

    bool PlayCard(int seat, int cardNumber, int target)
    {
        var card = (TkCard)cardNumber;
        if (!TargetsFor(seat, card).Contains(target)) return false;
        var p = _players[seat];
        p.Hand.Remove(card);
        _discards.Add(card);
        Say(seat, TkLogKind.PlayedCard, cardNumber, target);
        if (Phase == TkPhase.Roll) CardPlayed = true;
        switch (card)
        {
            case TkCard.EmptyFort:
                Say(seat, TkLogKind.TollFree, DebtTo, p.Position);
                _afterDebt = LandingDone;
                CloseDebt();
                break;
            case TkCard.PlumsAhead:
                Say(seat, TkLogKind.LevyFree);
                CloseDebt();
                break;
            case TkCard.ThreeVisits:
                return Buy(seat, TkBoard.Spaces[p.Position].VisitPrice);
            case TkCard.LoneRider: Release(seat); break;
            case TkCard.EastWind:
                Dice = (target, 0);
                _doubles = 0;
                StartMove(seat, target);
                break;
            case TkCard.SelfWound:
                PayCourt(seat, 100);
                p.DoubleNextToll = true;
                break;
            case TkCard.FivePasses: p.FreePasses = true; break;
            case TkCard.BorrowingArrows: Say(seat, TkLogKind.Received, TakeFromRivals(seat, 50)); break;
            case TkCard.RedCliffs:
                _stage[target]--;
                Say(_owner[target], TkLogKind.CityLost, target, _stage[target]);
                break;
            case TkCard.ChainedShips: p.Chained = (TkProvince)target; break;
            case TkCard.GardenOath: p.OathUntil[target] = _players[target].OathUntil[seat] = Round + 2; break;
            case TkCard.WarOfWords:
                var theirs = _players[target].Hand;
                int pick = _rng.Next(theirs.Count);
                p.Hand.Add(theirs[pick]);
                theirs.RemoveAt(pick);
                break;
            case TkCard.LuringTiger:
                _lured = true;
                March(target, -3);
                break;
            case TkCard.FeintEast:
                (p.Position, _players[target].Position) = (_players[target].Position, p.Position);
                break;
        }
        return true;
    }

    // ---- 天时 ----

    void Happen(TkEvent e)
    {
        int seat = Actor;
        var p = _players[seat];
        int Stages(int s) => Owned(s).Sum(i => _stage[i]);
        Version++;
        switch (e)
        {
            case TkEvent.YellowTurbans:
                // Like a gift: a lord who is short pays what they have.
                foreach (int s in Enumerable.Range(0, _players.Length).Where(s => !_players[s].Out && Stages(s) > 0))
                {
                    int pays = Math.Min(_players[s].Money, 25 * Stages(s));
                    PayCourt(s, pays);
                    Say(s, TkLogKind.Paid, -1, p.Position, pays);
                }
                break;
            case TkEvent.BumperHarvest: Get(100); break;
            case TkEvent.ImperialGift: Get(150); break;
            case TkEvent.MilitaryFarms: Get(20 * CityCount(seat)); break;
            case TkEvent.BirthdayBanquet: Say(seat, TkLogKind.Received, TakeFromRivals(seat, 30)); break;
            case TkEvent.SowingDiscord:
                if (Rivals(seat).OrderByDescending(r => _players[r].Money).FirstOrDefault(-1) is var rich and >= 0)
                    Say(seat, TkLogKind.Received, Give(rich, seat, 100));
                break;
            case TkEvent.CallForTalent: p.FreeUpgrade = true; break;
            case TkEvent.SummonedToCourt: TravelTo(TkBoard.Court); return;
            case TkEvent.MarchOnLuoyang: TravelTo(TkBoard.Luoyang); return;
            case TkEvent.LostAtHuarong: SendToDungeon(seat); break;
            case TkEvent.Flood:
                if (Owned(seat).Where(i => _stage[i] > 0).OrderByDescending(i => _stage[i]).ThenByDescending(i => TkBoard.Spaces[i].Price).FirstOrDefault(-1) is var city and >= 0)
                {
                    _stage[city]--;
                    Say(seat, TkLogKind.CityLost, city, _stage[city]);
                }
                break;
            case TkEvent.Plague:
                Owe(seat, -1, 50, TkDebt.Plague, LandingDone);
                return;
            case TkEvent.Earthquake when Stages(seat) > 0:
                Owe(seat, -1, 15 * Stages(seat), TkDebt.Earthquake, LandingDone);
                return;
        }
        LandingDone();

        void Get(int money)
        {
            CourtPays(seat, money);
            Say(seat, TkLogKind.Received, money);
        }
        void TravelTo(int space)
        {
            OpenEvent = null;
            March(seat, (space - p.Position + TkBoard.Size) % TkBoard.Size);
        }
    }

    // ---- Helpers ----

    void Say(int seat, TkLogKind kind, int a = -1, int b = -1, int c = -1) => _log.Add(new TkLogEntry(Round, seat, kind, a, b, c));

    List<T> Shuffled<T>(IEnumerable<T> items)
    {
        var list = items.ToList();
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = _rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }

    // ---- For tests ----

    internal void Give(int space, int seat, int stage = 0, bool mortgaged = false) =>
        (_owner[space], _stage[space], _mortgaged[space]) = (seat, stage, mortgaged);

    internal void PutUp(int space, TkBuilding building) => _building[space] = building;

    internal void SetMoney(int seat, int money)
    {
        FromCourt += money - _players[seat].Money;
        _players[seat].Money = money;
    }

    internal void SetHand(int seat, params TkCard[] cards)
    {
        _players[seat].Hand.Clear();
        _players[seat].Hand.AddRange(cards);
    }

    /// <summary>Puts a lord on a space as if they had just walked there with this roll.</summary>
    internal void LandOn(int seat, int space, int a = 1, int b = 2)
    {
        Dice = (a, b);
        MoveAlong(seat, [space]);
        Advance();
    }

    internal void NextEvent(TkEvent e) => _events.Add(e);
    internal void NextCard(TkCard c) => _deck.Add(c);
    internal void NextRoll(int a, int b)
    {
        Dice = (a, b);
        RollNumber++;
        Go();
        Version++;
    }
}
