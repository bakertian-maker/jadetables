using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.ThreeKingdoms;

public sealed class TkRoomSettings
{
    /// <summary>2 to 4 lords.</summary>
    public int Players { get; set; } = 4;
    /// <summary>Rounds until the richest lord wins; 0 = until one is left.</summary>
    public int Rounds { get; set; } = 30;
    public bool Powers { get; set; } = true;
    /// <summary>Every lord starts with their home city.</summary>
    public bool HomeCities { get; set; }
    /// <summary>The money every lord starts with: one of <see cref="TkGame.StartMoneyChoices"/>.</summary>
    public int StartMoney { get; set; } = TkGame.StartMoneyChoices[0];
    /// <summary>Seconds a player has in quick play.</summary>
    public const int QuickPlaySeconds = 60;
    /// <summary>The most a player has to answer a deal, even without a turn timer: the others are waiting.</summary>
    public const int TradeSeconds = 45;
    /// <summary>Seconds for the decision a player has now; 0 = no limit.</summary>
    public int SecondsFor(TkPhase phase) => phase != TkPhase.Trade ? TurnSeconds : TurnSeconds > 0 ? Math.Min(TurnSeconds, TradeSeconds) : TradeSeconds;
    /// <summary>Seconds a player has for each decision; 0 = no limit. Building, trading and rolling are one decision.</summary>
    public int TurnSeconds { get; set; }
    /// <summary>Fill empty seats with computer lords and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    /// <summary>Shorter rides, cards and waits for the computer. Players still get as long to decide.</summary>
    public bool Fast { get; set; }
    /// <summary>The creator's lord in quick play; null = any.</summary>
    public TkLord? Lord { get; set; }
    public TkLevel BotLevel { get; set; } = TkLevel.Medium;
}

public sealed record TkSeatView(
    int Seat, string Name, bool IsBot, bool Away, TkLord Lord, int Money, int Position, bool Out, bool InDungeon,
    int Rank, int Cities, int CardCount, int Wealth, int Salary, bool DoubleNextToll, bool FreePasses, bool FreeUpgrade, TkProvince? Chained);

/// <summary>A space that can be owned, as everybody sees it.</summary>
public readonly record struct TkHolding(int Owner, int Stage, bool Mortgaged, int Toll, TkBuilding Building);

public sealed class TkView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    /// <summary>The game waits until everyone has the map.</summary>
    public bool MapsLoading { get; init; }
    public required TkRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    /// <summary>Before the game: the lord each seat has asked for.</summary>
    public IReadOnlyList<TkLord?> LobbyLords { get; init; } = [];
    public TkPhase Phase { get; init; }
    public int Current { get; init; } = -1;
    public int Actor { get; init; } = -1;
    public int Round { get; init; }
    public double WarTolls { get; init; } = 1;
    public (int A, int B) Dice { get; init; }
    public int RollNumber { get; init; }
    public IReadOnlyList<TkSeatView> Seats { get; init; } = [];
    public IReadOnlyList<TkHolding> Board { get; init; } = [];
    /// <summary>The space the moving lord has just left; -1 when nobody is on the road.</summary>
    public int RidingFrom { get; init; } = -1;
    public TkEvent? OpenEvent { get; init; }
    public int DebtAmount { get; init; }
    public int DebtTo { get; init; } = -1;
    public TkDebt DebtKind { get; init; }
    public IReadOnlyList<int> Winners { get; init; } = [];
    /// <summary>Once the game is over: a look back at it.</summary>
    public TkSummary? Summary { get; init; }
    public IReadOnlyList<TkLogEntry> Log { get; init; } = [];
    public int LogCount { get; init; }
    public int Version { get; init; }
    public double? SecondsLeft { get; init; }
    /// <summary>The deal somebody is thinking about.</summary>
    public TkTrade? OpenTrade { get; init; }

    // Only for the viewer's own seat.
    public IReadOnlyList<TkCard> Hand { get; init; } = [];
    public IReadOnlyList<TkCard> Offer { get; init; } = [];
    /// <summary>The cards I can play now, with their possible targets.</summary>
    public IReadOnlyDictionary<TkCard, IReadOnlyList<int>> Playable { get; init; } = new Dictionary<TkCard, IReadOnlyList<int>>();
    /// <summary>What each of my cities would cost to build up one stage, wherever the rules allow it (money aside).</summary>
    public IReadOnlyDictionary<int, int> UpgradeCosts { get; init; } = new Dictionary<int, int>();
    /// <summary>For each of my cities that may have a special building: what each kind would cost.</summary>
    public IReadOnlyDictionary<int, IReadOnlyDictionary<TkBuilding, int>> BuildingCosts { get; init; } = new Dictionary<int, IReadOnlyDictionary<TkBuilding, int>>();
    /// <summary>At a fork: the ways I can go.</summary>
    public IReadOnlyList<IReadOnlyList<int>> Roads { get; init; } = [];
    public bool CanBuildNow { get; init; }
    public bool CanManage { get; init; }
    /// <summary>I can offer a rival a deal now.</summary>
    public bool CanTrade { get; init; }
    public int TakeOverCost { get; init; }

    public TkSeatView? Me => MySeat >= 0 && Seats.Count > MySeat ? Seats[MySeat] : null;
    public bool MyMove => MySeat >= 0 && Actor == MySeat && Phase is not (TkPhase.Moving or TkPhase.Event or TkPhase.GameOver);
}

/// <summary>A room for 2 to 4 lords. It paces the game: dice, steps and event cards take the same time for everyone watching.</summary>
public sealed class TkRoom : Room
{
    // The room looks at the clock five times a second, so these are best in steps of 200 ms. The page's own movements (threekingdoms.css) go with them.
    TimeSpan BotDelay => Time(900, 400);
    /// <summary>A computer lord thinks a deal over, so that everyone can see what was offered.</summary>
    TimeSpan TradeTime => Time(2000, 1200);
    TimeSpan DiceTime => Time(900, 600);
    TimeSpan StepTime => Time(600, 400);
    /// <summary>The boat trip on the Yangtze shortcut takes longer, so it can be seen.</summary>
    TimeSpan BoatTime => Time(1400, 800);
    TimeSpan SeaTime => Time(3600, 2200);
    TimeSpan ArriveTime => Time(600, 200);
    TimeSpan EventTime => Time(2600, 1800);
    TimeSpan Time(int normal, int fast) => TimeSpan.FromMilliseconds(Settings.Fast ? fast : normal);

    readonly Dictionary<string, TkLord> _wishes = [];
    readonly Random _rng;
    TkGame? _game;
    int _lastVersion = -1, _lastRoll, _steps;
    /// <summary>The way of the lord who is moving.</summary>
    IReadOnlyList<int>? _path;
    bool _rolled;
    DateTime _phaseStart = DateTime.UtcNow;
    /// <summary>When the player's time began. Building and mortgaging before a roll don't start it again.</summary>
    DateTime _decisionStart = DateTime.UtcNow;
    (TkPhase Phase, int Actor, int Roll) _decision = (TkPhase.GameOver, -1, -1);
    DateTime _startedAt;
    bool _archived;
    TkSummary? _summary;

    public TkRoom(string code, TkRoomSettings settings, Random? rng = null) : base(code, Math.Clamp(settings.Players, 2, 4))
    {
        Settings = settings;
        _rng = rng ?? Random.Shared;
    }

    public override string GameKey => "three-kingdoms";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public TkRoomSettings Settings { get; }
    internal TkGame? Game => _game;
    protected override bool IsOut(int seat) => _game?.Players[seat].Out == true;

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { Phase: TkPhase.GameOver }; }
    }

    protected override void OnPlayerSeated(int seat)
    {
        if (!Settings.QuickPlay || Started) return;
        if (Settings.Lord is { } lord) _wishes[Seats[seat].PlayerId!] = lord;
        StartLocked();
    }

    /// <summary>Asks for a lord before the game starts (null = any). Two players can't have the same one.</summary>
    public bool ChooseLord(string playerId, TkLord? lord)
    {
        lock (Sync)
        {
            if (Started || !Seats.Any(s => s.PlayerId == playerId)) return false;
            if (lord is { } wanted)
            {
                if (!Enum.IsDefined(wanted) || Seats.Any(s => s.PlayerId is { } p && p != playerId && _wishes.TryGetValue(p, out var taken) && taken == wanted)) return false;
                _wishes[playerId] = wanted;
            }
            else _wishes.Remove(playerId);
        }
        NotifyChanged();
        return true;
    }

    /// <summary>The longest the first roll waits for somebody's map.</summary>
    public static readonly TimeSpan LoadingTime = TimeSpan.FromSeconds(25);
    readonly HashSet<string> _loading = [];

    /// <summary>This player's browser is still fetching the map. Before the first roll of a game, its clock waits for them.</summary>
    public void MapLoading(string playerId)
    {
        lock (Sync)
        {
            if (_game is not { RollNumber: 0, Round: <= 1 } || Clock() - _startedAt > LoadingTime || !Seats.Any(s => s.PlayerId == playerId)) return;
            _loading.Add(playerId);
        }
        NotifyChanged();
    }

    public void MapLoaded(string playerId)
    {
        lock (Sync)
        {
            if (!_loading.Remove(playerId)) return;
            if (_loading.Count == 0) _phaseStart = _decisionStart = Clock();
        }
        NotifyChanged();
    }

    public override bool Start(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (Started || playerId != HostId) return false;
            StartLocked();
        }
        NotifyChanged();
        return true;
    }

    void StartLocked()
    {
        FillEmptySeatsWithBots();
        NewGame();
        Started = true;
    }

    void NewGame()
    {
        var lords = new TkLord?[Seats.Length];
        for (int s = 0; s < lords.Length; s++)
            if (Seats[s].PlayerId is { } p && _wishes.TryGetValue(p, out var wish) && !lords.Contains(wish)) lords[s] = wish;
        var free = Enum.GetValues<TkLord>().Where(l => !lords.Contains(l)).OrderBy(_ => _rng.Next()).ToList();
        for (int s = 0; s < lords.Length; s++)
            if (lords[s] is null) { lords[s] = free[^1]; free.RemoveAt(free.Count - 1); }
        _game = new TkGame(new TkSettings { Rounds = Settings.Rounds, Powers = Settings.Powers, HomeCities = Settings.HomeCities, StartMoney = TkGame.StartMoneyChoices.Contains(Settings.StartMoney) ? Settings.StartMoney : TkGame.StartMoneyChoices[0], Lords = lords.Select(l => l!.Value).ToList() }, _rng);
        _startedAt = Clock();
        _loading.Clear();
        CountMatch();
        _archived = false;
        _summary = null;
        _lastVersion = -1;
        _decision = (TkPhase.GameOver, -1, -1);
        _lastRoll = 0;
        _steps = 0;
    }

    /// <summary>Queues the game for saving the first time it is seen finished. Call under the lock.</summary>
    void ArchiveIfOver()
    {
        if (_game is not { Phase: TkPhase.GameOver } g || _archived) return;
        _archived = true;
        var players = Enumerable.Range(0, Seats.Length).Select(seat => new FinishedPlayer(
            seat, null, Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, g.WealthOf(seat))).ToList();
        string details = JsonSerializer.Serialize(new
        {
            lords = g.Players.Select(p => p.Lord.ToString()), rounds = Settings.Rounds, powers = Settings.Powers, homeCities = Settings.HomeCities, startMoney = g.Settings.StartMoney, level = Settings.BotLevel.ToString(),
        });
        Archive.Save(new FinishedGame(GameType.ThreeKingdoms, Code, _startedAt, DateTime.UtcNow,
            Result: 0, Reason: 0, g.Round, Moves: null, details, players, BookMoves: []));
    }

    public bool PlayAgain(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { Phase: TkPhase.GameOver } || !Seats.Any(s => s.PlayerId == playerId)) return false;
            NewGame();
        }
        NotifyChanged();
        return true;
    }

    /// <summary>The host can change the speed at any time.</summary>
    public bool SetFast(string playerId, bool fast)
    {
        lock (Sync)
        {
            if (playerId != HostId || Settings.Fast == fast) return false;
            Settings.Fast = fast;
        }
        NotifyChanged();
        return true;
    }

    public bool Act(string playerId, TkAction action) => Do(playerId, (g, seat) => g.Apply(seat, action));

    /// <summary>What a computer lord would say to a deal this player could offer now; null if it isn't allowed, or if the other lord is a person.</summary>
    public TkMood? Judge(string playerId, TkTrade trade)
    {
        lock (Sync)
        {
            int seat = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            if (_game is not { } g || seat < 0 || trade.From != seat || !g.CanTrade(trade) || !Seats[trade.To].IsBot) return null;
            return TkBot.Judge(g, trade.To, trade, Settings.BotLevel);
        }
    }

    public bool Resign(string playerId) => Do(playerId, (g, seat) => g.Resign(seat) && NoteResign(playerId));

    bool Do(string playerId, Func<TkGame, int, bool> act)
    {
        bool ok;
        lock (Sync)
        {
            int seat = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            if (_game is null || seat < 0) return false;
            ok = act(_game, seat);
            if (ok)
            {
                SyncClock(_game, Clock());
                ArchiveIfOver();
            }
        }
        if (ok) NotifyChanged();
        return ok;
    }

    protected override void Paused(TimeSpan pause)
    {
        _phaseStart += pause;
        _decisionStart += pause;
    }

    protected override bool Tick(DateTime now)
    {
        if (_game is not { } g || g.Phase == TkPhase.GameOver) return false;
        SyncClock(g, now);
        if (_loading.Count > 0)
        {
            _phaseStart = _decisionStart = now;
            if (now - _startedAt <= LoadingTime) return false;
            _loading.Clear();
            return true;
        }
        var elapsed = now - _phaseStart;
        bool changed = false;
        switch (g.Phase)
        {
            case TkPhase.Moving:
            {
                ComputerActs();
                var walking = elapsed - (_rolled ? DiceTime : TimeSpan.Zero);
                // When the lord sets off for each space; the first after one step's wait.
                int steps = 0;
                var next = StepTime;
                while (steps < g.Path.Count && walking >= next)
                {
                    steps++;
                    var (from, to) = (steps == 1 ? g.Players[g.Actor].Position : g.Path[steps - 2], g.Path[steps - 1]);
                    next += TkBoard.IsSeaTrip(from, to) ? SeaTime : TkBoard.IsBoatTrip(from, to) ? BoatTime : StepTime;
                }
                steps = Math.Max(steps, _steps); // never back, if the speed was changed on the way
                if (steps != _steps) { _steps = steps; changed = true; }
                if (steps == g.Path.Count && walking >= next - StepTime + ArriveTime) changed = g.Advance();
                break;
            }
            case TkPhase.Event:
                ComputerActs();
                if (elapsed >= EventTime) changed = g.Advance();
                break;
            default:
            {
                int s = g.Actor;
                bool bot = IsBotControlled(s, now);
                // Let everyone see a roll before a computer lord decides whether to keep it.
                var wait = g.Phase is TkPhase.Reroll or TkPhase.Fork ? DiceTime + BotDelay : g.Phase == TkPhase.Trade ? TradeTime : BotDelay;
                int limit = Settings.SecondsFor(g.Phase);
                if (bot ? elapsed >= wait : limit > 0 && (now - _decisionStart).TotalSeconds >= limit)
                    // Out of time before a roll: just roll, and spend none of the player's money. Nor does the computer make deals for a player.
                    changed = g.Apply(s, !bot && g.Phase == TkPhase.Roll ? new TkAction(TkActionType.Roll)
                        : TkBot.Decide(g, s, bot ? Settings.BotLevel : TkLevel.Medium, _rng, mayTrade: Seats[s].IsBot));
                break;
            }
        }
        if (changed)
        {
            SyncClock(g, now);
            ArchiveIfOver();
        }
        return changed;
    }

    /// <summary>Restarts the clock whenever the game has moved on.</summary>
    void SyncClock(TkGame g, DateTime now)
    {
        if (g.Version == _lastVersion) return;
        _lastVersion = g.Version;
        // Someone else gave up while a lord is on the road: the lord rides on, not once more from the start.
        if (g.Phase == TkPhase.Moving && ReferenceEquals(g.Path, _path)) return;
        _path = g.Phase == TkPhase.Moving ? g.Path : null;
        _phaseStart = now;
        var decision = (g.Phase, g.Actor, g.RollNumber);
        if (g.Phase != TkPhase.Roll || decision != _decision) _decisionStart = now;
        _decision = decision;
        _steps = 0;
        // After a second look at a roll (Sun Quan) the dice have already been shown.
        _rolled = g.RollNumber != _lastRoll;
        _lastRoll = g.RollNumber;
    }

    int RidingFrom(TkGame g) => g.Phase != TkPhase.Moving || _steps == 0 || g.Path.Count == 0 ? -1
        : _steps == 1 ? g.Players[g.Actor].Position : g.Path[Math.Min(_steps, g.Path.Count) - 2];

    public TkView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            var lobbySeats = SeatSnapshot();
            if (_game is not { } g)
                return new TkView
                {
                    Code = Code, MySeat = me, IsHost = playerId == HostId, Settings = Settings, LobbySeats = lobbySeats,
                    LobbyLords = Seats.Select(s => s.PlayerId is { } p && _wishes.TryGetValue(p, out var w) ? w : (TkLord?)null).ToList(),
                };

            var now = Clock();
            SyncClock(g, now);
            var seats = g.Players.Select((p, s) => new TkSeatView(
                s, Seats[s].Name, Seats[s].IsBot, IsAway(s), p.Lord, p.Money,
                g.Phase == TkPhase.Moving && s == g.Actor && _steps > 0 ? g.Path[Math.Min(_steps, g.Path.Count) - 1] : p.Position,
                p.Out, p.InDungeon, g.RankOf(s), g.CityCount(s), p.Hand.Count, g.WealthOf(s), g.SalaryOf(s),
                p.DoubleNextToll, p.FreePasses, p.FreeUpgrade, p.Chained)).ToList();
            // Works charge by the dice; 7 is the usual roll.
            int dice = g.Dice.A + g.Dice.B is var d and > 0 ? d : 7;
            var board = TkBoard.Spaces.Select(s => new TkHolding(g.OwnerOf(s.Index), g.StageOf(s.Index), g.IsMortgaged(s.Index), g.TollOf(s.Index, dice), g.BuildingOf(s.Index))).ToList();
            bool myMove = me >= 0 && g.Actor == me && g.Phase is not (TkPhase.Moving or TkPhase.Event or TkPhase.GameOver);
            bool manage = myMove && g.Phase is TkPhase.Roll or TkPhase.Buy or TkPhase.Upgrade or TkPhase.TakeOver or TkPhase.Answer or TkPhase.Raise;

            return new TkView
            {
                Code = Code, MySeat = me, IsHost = playerId == HostId, Started = true, MapsLoading = _loading.Count > 0, Settings = Settings, LobbySeats = lobbySeats,
                Phase = g.Phase, Current = g.Current, Actor = g.Actor, Round = g.Round, WarTolls = g.WarTolls,
                Dice = g.Dice, RollNumber = g.RollNumber, Seats = seats, Board = board, RidingFrom = RidingFrom(g), OpenEvent = g.OpenEvent,
                DebtAmount = g.DebtAmount, DebtTo = g.DebtTo, DebtKind = g.DebtKind, Winners = g.Winners,
                Summary = g.Phase == TkPhase.GameOver ? _summary ??= TkSummary.Of(g) : null,
                Log = g.Log.TakeLast(40).ToList(), LogCount = g.Log.Count, Version = g.Version,
                SecondsLeft = myMove && Settings.SecondsFor(g.Phase) is var limit and > 0 ? Math.Max(0, limit - (now - _decisionStart).TotalSeconds) : null,
                Hand = me >= 0 ? g.Players[me].Hand.ToList() : [],
                Offer = myMove ? g.Offer.ToList() : [],
                Roads = myMove ? g.Roads : [],
                Playable = myMove ? g.Players[me].Hand.Distinct().Select(c => (c, t: g.TargetsFor(me, c))).Where(x => x.t.Count > 0).ToDictionary(x => x.c, x => x.t)
                    : new Dictionary<TkCard, IReadOnlyList<int>>(),
                UpgradeCosts = me >= 0 ? g.Owned(me).Where(i => g.CanUpgrade(me, i)).ToDictionary(i => i, i => g.UpgradeCostFor(me, i)) : new Dictionary<int, int>(),
                BuildingCosts = me >= 0
                    ? g.Owned(me).Where(i => g.CanHaveBuilding(me, i)).ToDictionary(i => i, i => (IReadOnlyDictionary<TkBuilding, int>)
                        Enum.GetValues<TkBuilding>().Where(b => b != TkBuilding.None && b != g.BuildingOf(i)).ToDictionary(b => b, b => g.BuildingCostFor(me, i, b)))
                    : new Dictionary<int, IReadOnlyDictionary<TkBuilding, int>>(),
                CanBuildNow = myMove && g.Phase == TkPhase.Roll && !g.Built,
                CanManage = manage && myMove,
                CanTrade = me >= 0 && g.CanOffer(me),
                OpenTrade = g.OpenTrade,
                TakeOverCost = myMove && g.Phase == TkPhase.TakeOver ? g.TakeOverCost(g.Players[me].Position) : 0,
            };
        }
    }
}
