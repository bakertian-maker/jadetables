namespace GameWeb.Games.Catalog;

public enum GameStatus { Playable, InDevelopment }

public sealed record GameInfo(
    string Key, string Name, string ChineseName, string SimplifiedName, string Tagline, string Description,
    string Url, string Players, GameStatus Status, string NavName);

/// <summary>The games listed on the home page. Text fields are English keys translated in the UI.</summary>
public sealed class GameCatalog
{
    public IReadOnlyList<GameInfo> Games { get; } =
    [
        new("mahjong", "Hong Kong Mahjong", "廣東麻雀", "广东麻将", "Four players, 136 tiles, one winning hand.",
            "Classic Cantonese rules with faan scoring. Play the computer straight away, or open a private room and send the link to three friends.",
            "mahjong", "4 players", GameStatus.Playable, "Mahjong"),
        new("xiangqi", "Xiangqi", "象棋", "象棋", "Chinese chess on the river board.",
            "Two generals, one river. Play a friend or the computer, from beginner level up.",
            "xiangqi", "2 players", GameStatus.Playable, "Xiangqi"),
        new("sichuan", "Sichuan Mahjong", "四川麻將", "四川麻将", "Blood battle: play on until three players win.",
            "108 tiles, no chows and a suit you must throw away. A win doesn't end the hand, so everyone keeps playing for points.",
            "sichuan", "4 players", GameStatus.Playable, "Sichuan"),
        new("junqi", "Junqi", "軍棋", "军棋", "Army chess with hidden pieces.",
            "Arrange your army in secret, then attack. Only the referee sees both sides: capture the enemy flag to win.",
            "junqi", "2 players", GameStatus.Playable, "Junqi"),
        new("guandan", "Guandan", "摜蛋", "掼蛋", "Two teams, two packs, wild hearts.",
            "Four players in two teams race to go out first and climb from 2 to A. Play with three friends, or the computer fills the seats.",
            "guandan", "4 players", GameStatus.Playable, "Guandan"),
        new("big-two", "Big Two", "鋤大地", "锄大地", "Thirteen cards each, and the 2s are top.",
            "Four players, each for themselves: beat every play with a bigger one and empty your hand first. Play friends or the computer.",
            "big-two", "4 players", GameStatus.Playable, "Big Two"),
        new("doudizhu", "Dou Dizhu", "鬥地主", "斗地主", "Fight the landlord.",
            "Three players, one landlord. Bid, team up and empty your hand first.",
            "doudizhu", "3 players", GameStatus.Playable, "Dou Dizhu"),
    ];

    public GameInfo? Find(string key) => Games.FirstOrDefault(g => g.Key == key);

    public IEnumerable<GameInfo> Playable => Games.Where(g => g.Status == GameStatus.Playable);
}
