using GameWeb.Games.BigTwo;
using GameWeb.Games.Checkers;
using GameWeb.Games.ChinesePoker;
using GameWeb.Games.DarkChess;
using GameWeb.Games.DouDizhu;
using GameWeb.Games.Gomoku;
using GameWeb.Games.Guandan;
using GameWeb.Games.Jungle;
using GameWeb.Games.Mahjong;
using GameWeb.Games.Rooms;
using GameWeb.Games.RunFast;
using GameWeb.Games.Sichuan;
using GameWeb.Games.Taiwanese;
using GameWeb.Games.ThreeKingdoms;
using GameWeb.Games.TienLen;
using GameWeb.Games.Tractor;
using GameWeb.Games.Xiangqi;

namespace GameWeb.Games.NewYear;

/// <summary>A number of people and the games that suit them.</summary>
public sealed record FamilyGroup(int People, string[] Games);

/// <summary>The games the New Year page offers for a family, and a private room for each with its usual settings.</summary>
public static class FamilyGames
{
    /// <summary>Games by the number of people at the table, with catalog keys.</summary>
    public static IReadOnlyList<FamilyGroup> Groups { get; } =
    [
        new(2, ["xiangqi", "jungle-chess", "gomoku", "dark-chess"]),
        new(3, ["doudizhu", "run-fast"]),
        new(4, ["mahjong", "taiwanese-mahjong", "sichuan", "guandan", "big-two", "tractor", "chinese-poker", "tien-len", "three-kingdoms"]),
        new(6, ["chinese-checkers"]),
    ];

    /// <summary>The game chosen to begin with: the one most families think of first.</summary>
    public const string Suggested = "mahjong";

    /// <summary>For a quiet moment alone.</summary>
    public static readonly string[] Alone = ["mahjong-solitaire", "xiangqi-puzzle"];

    /// <summary>How many people a game's room is for, or 0 for a game that isn't offered here.</summary>
    public static int People(string game) => Groups.FirstOrDefault(g => g.Games.Contains(game))?.People ?? 0;

    /// <summary>A private room for the game, set up as its own lobby would by default.</summary>
    public static Room Create(string game, string code) => game switch
    {
        "mahjong" => new MahjongRoom(code, new MjRoomSettings()),
        "taiwanese-mahjong" => new TwRoom(code, new TwRoomSettings()),
        "sichuan" => new ScRoom(code, new ScRoomSettings()),
        "guandan" => new GdRoom(code, new GdRoomSettings()),
        "big-two" => new BtRoom(code, new BtRoomSettings()),
        "tractor" => new TrRoom(code, new TrRoomSettings()),
        "chinese-poker" => new CpRoom(code, new CpRoomSettings()),
        "tien-len" => new TlRoom(code, new TlRoomSettings()),
        "three-kingdoms" => new TkRoom(code, new TkRoomSettings { TurnSeconds = 60 }),
        "doudizhu" => new DdzRoom(code, new DdzRoomSettings()),
        "run-fast" => new RfRoom(code, new RfRoomSettings()),
        "xiangqi" => new XiangqiRoom(code, new XqRoomSettings()),
        "jungle-chess" => new JgRoom(code, new JgRoomSettings()),
        "gomoku" => new GmRoom(code, new GmRoomSettings()),
        "dark-chess" => new DcRoom(code, new DcRoomSettings()),
        "chinese-checkers" => new CcRoom(code, new CcRoomSettings { Players = 6 }),
        _ => throw new ArgumentException($"No family room for {game}.", nameof(game)),
    };
}
