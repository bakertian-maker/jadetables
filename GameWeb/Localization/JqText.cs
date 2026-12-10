using GameWeb.Games.Junqi;
using Microsoft.Extensions.Localization;

namespace GameWeb.Localization;

/// <summary>Junqi words in the viewer's language: piece names, sides, battle and end-of-game lines.</summary>
public sealed class JqText(IStringLocalizer<SharedResource> l)
{
    // Indexed by JqType: Flag, Mine, Bomb, Engineer, Platoon, Company, Battalion, Regiment, Brigade, Division, Corps, Marshal.
    static readonly string[] Hans = ["军旗", "地雷", "炸弹", "工兵", "排长", "连长", "营长", "团长", "旅长", "师长", "军长", "司令"];
    static readonly string[] Hant = ["軍旗", "地雷", "炸彈", "工兵", "排長", "連長", "營長", "團長", "旅長", "師長", "軍長", "司令"];
    static readonly string[] English = ["Flag", "Landmine", "Bomb", "Engineer", "Lieutenant", "Captain", "Major", "Colonel", "Brigadier", "Major General", "General", "Field Marshal"];
    static readonly string[] EnglishShort = ["Flag", "Mine", "Bomb", "Engineer", "Lieut.", "Captain", "Major", "Colonel", "Brigadier", "Maj. Gen.", "General", "Marshal"];

    /// <summary>The piece's full name: 司令 / 司令 / Field Marshal.</summary>
    public string PieceName(JqType t) => Languages.Current switch
    {
        Script.Simplified => Hans[(int)t],
        Script.Traditional => Hant[(int)t],
        _ => English[(int)t],
    };

    /// <summary>The word printed on the piece itself.</summary>
    public string PieceLabel(JqType t) => Languages.Current switch
    {
        Script.Simplified => Hans[(int)t],
        Script.Traditional => Hant[(int)t],
        _ => EnglishShort[(int)t],
    };

    /// <summary>The Chinese name to show beside the English one on the rules page.</summary>
    public static string ChineseName(JqType t) => Hans[(int)t];

    public string LevelName(JqLevel level) => level switch
    {
        JqLevel.Beginner => l["Beginner"],
        JqLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    public string SideName(JqSide side) => side == JqSide.Red ? l["Red"] : l["Blue"];

    public string BotName(int index) => index < 0 ? l["Computer"] : Languages.Current switch
    {
        Script.Simplified => "电脑·" + new[] { "林", "陈", "黄", "何", "刘", "张" }[index],
        Script.Traditional => "電腦·" + new[] { "林", "陳", "黃", "何", "劉", "張" }[index],
        _ => "Bot " + GameWeb.Games.Rooms.Room.BotNames[index],
    };

    /// <summary>"Ann's Brigadier", or "Ann's hidden piece" when the viewer doesn't know what it is.</summary>
    string Whose(string owner, JqType? t) => t is JqType type ? l["{0}'s {1}", owner, PieceName(type)] : l["{0}'s hidden piece", owner];

    /// <summary>One line of the game log, from the viewer's point of view.</summary>
    public string LogLine(JqLogView e, Func<JqSide, string> name)
    {
        if (e.Outcome == JqOutcome.None) return l["{0} moved", name(e.Side)];
        var defender = JqBoard.Other(e.Side);
        string result = e.Outcome switch
        {
            JqOutcome.AttackerWins => l["{0} won", name(e.Side)],
            JqOutcome.DefenderWins => l["{0} held", name(defender)],
            JqOutcome.BothRemoved => l["both were removed"],
            _ => l["the flag was captured"],
        };
        return l["{0} attacked {1}: {2}", Whose(name(e.Side), e.Attacker), Whose(name(defender), e.Defender), result];
    }

    public string EndText(JqSide? winner, JqEnd end, Func<JqSide, string> name) => end switch
    {
        JqEnd.FlagCaptured => l["{0} captured the flag.", name(winner!.Value)],
        JqEnd.NoMoves => l["{0} had no pieces left that could move.", name(JqBoard.Other(winner!.Value))],
        JqEnd.Resigned => l["{0} resigned.", name(JqBoard.Other(winner!.Value))],
        JqEnd.NoBattleDraw => l["Draw: {0} moves in a row without a battle.", JqGame.NoBattleLimit],
        _ => l["Draw: the move limit was reached."],
    };
}
