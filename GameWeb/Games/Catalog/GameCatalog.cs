namespace GameWeb.Games.Catalog;

public enum GameStatus { Playable, InDevelopment }
public enum GameCategory { MahjongAndTile, BoardAndStrategy, Card }

public sealed record GameInfo(
    string Key, string Name, string ChineseName, string SimplifiedName, string Tagline, string Description,
    string Url, string Players, GameStatus Status, string NavName, GameCategory Category);

/// <summary>The games listed on the home page. Text fields are English keys translated in the UI.</summary>
public sealed class GameCatalog
{
    public static IReadOnlyList<(GameCategory Category, string Id, string Name)> Categories { get; } =
    [
        (GameCategory.MahjongAndTile, "tile-games", "Mahjong & Tile"),
        (GameCategory.BoardAndStrategy, "board-games", "Board & Strategy"),
        (GameCategory.Card, "card-games", "Card Games")
    ];

    public IReadOnlyList<GameInfo> Games { get; } =
    [
        new("mahjong", "Hong Kong Mahjong", "廣東麻雀", "广东麻将", "Four players, 136 tiles, one winning hand.",
            "Classic Cantonese rules with faan scoring. Play the computer straight away, or open a private room and send the link to three friends.",
            "mahjong", "4 players", GameStatus.Playable, "Mahjong", GameCategory.MahjongAndTile),
        new("mahjong-solitaire", "Mahjong Solitaire", "上海麻將", "上海麻将", "Match free tiles in a stacked turtle.",
            "Clear the turtle by matching free tiles in Shanghai-style Mahjong Solitaire.",
            "mahjong-solitaire", "1 player", GameStatus.Playable, "Solitaire", GameCategory.MahjongAndTile),
        new("xiangqi", "Xiangqi", "象棋", "象棋", "Chinese chess on the river board.",
            "Two generals, one river. Play a friend or the computer, from beginner level up.",
            "xiangqi", "2 players", GameStatus.Playable, "Xiangqi", GameCategory.BoardAndStrategy),
        new("three-kingdoms", "Three Kingdoms Tycoon", "富甲三國", "富甲三国", "Buy cities, build capitals, collect tolls.",
            "Choose Cao Cao, Liu Bei, Sun Quan or another lord, roll the dice round ancient China and buy its famous cities. Play your stratagems, and become the richest lord in the realm.",
            "three-kingdoms", "2–4 players", GameStatus.Playable, "Three Kingdoms", GameCategory.BoardAndStrategy),
        new("xiangqi-puzzle", "Daily Xiangqi Puzzle", "每日殘局", "每日残局", "Three new checkmate puzzles a day.",
            "Find the checks that force checkmate, however Black replies. Easy, medium and hard, with a daily streak.",
            "xiangqi-puzzle", "1 player", GameStatus.Playable, "Daily Xiangqi Puzzle", GameCategory.BoardAndStrategy),
        new("taiwanese-mahjong", "Taiwanese Mahjong", "台灣麻將", "台湾麻将", "Sixteen tiles, flowers and dealer streaks.",
            "Five sets and a pair instead of four. Flowers count, any finished hand wins, and the stakes grow while the dealer holds on.",
            "taiwanese-mahjong", "4 players", GameStatus.Playable, "Taiwanese", GameCategory.MahjongAndTile),
        new("riichi-mahjong", "Riichi Mahjong", "立直麻將", "立直麻将", "Japanese mahjong: riichi, dora and yaku.",
            "The mahjong played in Japan and in most online games. Declare riichi, collect dora and score with yaku, against the computer at three levels or with friends.",
            "riichi-mahjong", "4 players", GameStatus.Playable, "Riichi", GameCategory.MahjongAndTile),
        new("sichuan", "Sichuan Mahjong", "四川麻將", "四川麻将", "Blood battle: play on until three players win.",
            "108 tiles, no chows and a suit you must throw away. A win doesn't end the hand, so everyone keeps playing for points.",
            "sichuan", "4 players", GameStatus.Playable, "Sichuan", GameCategory.MahjongAndTile),
        new("junqi", "Junqi", "軍棋", "军棋", "Army chess with hidden pieces.",
            "Arrange your army in secret, then attack. Only the referee sees both sides: capture the enemy flag to win.",
            "junqi", "2 players", GameStatus.Playable, "Junqi", GameCategory.BoardAndStrategy),
        new("junqi-4", "Four-player Junqi", "四國軍棋", "四国军棋", "Two teams of partners on a cross-shaped board.",
            "Four armies, hidden pieces and railways round the whole board. Team up with the player opposite and take both enemy flags.",
            "junqi-4", "4 players", GameStatus.Playable, "Four-player Junqi", GameCategory.BoardAndStrategy),
        new("gomoku", "Gomoku", "五子棋", "五子棋", "Five in a row wins.",
            "Take turns placing black and white stones: the first to line up five wins. Quick to learn, with a computer opponent from beginner to strong.",
            "gomoku", "2 players", GameStatus.Playable, "Gomoku", GameCategory.BoardAndStrategy),
        new("go", "Go", "圍棋", "围棋", "Surround more of the board.",
            "The ancient game of stones and territory, on 9×9, 13×13 or 19×19. Capture by surrounding, then count who holds more of the board.",
            "go", "2 players", GameStatus.Playable, "Go", GameCategory.BoardAndStrategy),
        new("dark-chess", "Chinese Dark Chess", "暗棋", "暗棋", "Flip, chase and capture on half a board.",
            "All 32 Xiangqi pieces start face down. Turn them over, find out which side is yours and capture every enemy piece.",
            "dark-chess", "2 players", GameStatus.Playable, "Dark Chess", GameCategory.BoardAndStrategy),
        new("jungle-chess", "Jungle Chess", "鬥獸棋", "斗兽棋", "Lions leap, rats swim, elephants beware.",
            "Eight animals a side on a board with a river, traps and dens. Outrank your opponent, or slip into their den.",
            "jungle-chess", "2 players", GameStatus.Playable, "Jungle Chess", GameCategory.BoardAndStrategy),
        new("chinese-checkers", "Chinese Checkers", "跳棋", "跳棋", "Hop across the star and get home first.",
            "A race for two to six players. Step or jump your ten marbles across the star and fill the point on the far side.",
            "chinese-checkers", "2–6 players", GameStatus.Playable, "Chinese Checkers", GameCategory.BoardAndStrategy),
        new("guandan", "Guandan", "摜蛋", "掼蛋", "Two teams, two packs, wild hearts.",
            "Four players in two teams race to go out first and climb from 2 to A. Play with three friends, or the computer fills the seats.",
            "guandan", "4 players", GameStatus.Playable, "Guandan", GameCategory.Card),
        new("big-two", "Big Two", "鋤大地", "锄大地", "Thirteen cards each, and the 2s are top.",
            "Four players, each for themselves: beat every play with a bigger one and empty your hand first. Play friends or the computer.",
            "big-two", "4 players", GameStatus.Playable, "Big Two", GameCategory.Card),
        new("tien-len", "Tiến lên", "越南十三張", "越南十三张", "Vietnam's race to empty your hand.",
            "Straights of any length, runs of pairs, and bombs that chop the 2s. Sit out once you pass, and don't get frozen.",
            "tien-len", "4 players", GameStatus.Playable, "Tiến lên", GameCategory.Card),
        new("tractor", "Tractor", "拖拉機", "拖拉机", "Two teams, trumps, and the race to A.",
            "Also called 升级 or 80 Points: declare trumps, win tricks with pairs and tractors, collect the 5s, 10s and kings, and climb the levels.",
            "tractor", "4 players", GameStatus.Playable, "Tractor", GameCategory.Card),
        new("run-fast", "Run Fast", "跑得快", "跑得快", "Three players, 16 cards, must beat if you can.",
            "The quick three-player race from southern China: straights, three with two, planes and bombs that score. You may only pass when nothing beats it.",
            "run-fast", "3 players", GameStatus.Playable, "Run Fast", GameCategory.Card),
        new("chinese-poker", "Chinese Poker", "十三張", "十三张", "Thirteen cards, three hands, one showdown.",
            "Split 13 cards into three poker hands, each at least as strong as the one in front. Then everyone compares, row by row.",
            "chinese-poker", "4 players", GameStatus.Playable, "Chinese Poker", GameCategory.Card),
        new("doudizhu", "Dou Dizhu", "鬥地主", "斗地主", "Fight the landlord.",
            "Three players, one landlord. Bid, team up and empty your hand first.",
            "doudizhu", "3 players", GameStatus.Playable, "Dou Dizhu", GameCategory.Card),
    ];

    public GameInfo? Find(string key) => Games.FirstOrDefault(g => g.Key == key);

    public IEnumerable<GameInfo> Playable => Games.Where(g => g.Status == GameStatus.Playable);
}
