using GameWeb.Games.ThreeKingdoms;

namespace GameWeb.Localization;

/// <summary>A text in the site's three languages.</summary>
public readonly record struct Tri(string En, string Hans, string Hant)
{
    public string Current => Languages.Current switch { Script.Traditional => Hant, Script.Simplified => Hans, _ => En };
    /// <summary>The Chinese form, also for English readers.</summary>
    public string Chinese => Languages.IsTraditional ? Hant : Hans;
}

/// <summary>富甲三国's own names and texts: lords, cards, provinces and a line of history for every place.</summary>
public static class TkContent
{
    public static readonly IReadOnlyDictionary<TkLord, (Tri Name, Tri Power, Tri Effect)> Lords = new Dictionary<TkLord, (Tri, Tri, Tri)>
    {
        [TkLord.CaoCao] = (new("Cao Cao", "曹操", "曹操"), new("In the Emperor's Name", "挟天子以令诸侯", "挾天子以令諸侯"),
            new("Salary is 1 silver 5 copper higher every turn.", "每回合俸禄多1银5铜。", "每回合俸祿多1銀5銅。")),
        [TkLord.LiuBei] = (new("Liu Bei", "刘备", "劉備"), new("Benevolence", "仁德", "仁德"),
            new("Upgrades cost a quarter less.", "升级城池便宜四分之一。", "升級城池便宜四分之一。")),
        [TkLord.SunQuan] = (new("Sun Quan", "孙权", "孫權"), new("Balance", "制衡", "制衡"),
            new("May roll the dice again, once every seven turns, until the age of war.", "每七回合可重掷一次骰子，进入乱世后不能再用。", "每七回合可重擲一次骰子，進入亂世後不能再用。")),
        [TkLord.YuanShao] = (new("Yuan Shao", "袁绍", "袁紹"), new("Four Generations of Ministers", "四世三公", "四世三公"),
            new("Starts with 3 gold 5 silver more.", "开局多3金5银。", "開局多3金5銀。")),
        [TkLord.LuBu] = (new("Lü Bu", "吕布", "呂布"), new("Matchless", "无双", "無雙"),
            new("Tolls are 30% higher in his cities with a governor's hall or a capital.", "太守府和都城的过路费多三成。", "太守府和都城的過路費多三成。")),
        [TkLord.ZhugeLiang] = (new("Zhuge Liang", "诸葛亮", "諸葛亮"), new("Divine Strategy", "神机妙算", "神機妙算"),
            new("Starts with three stratagem cards. When drawing one, sees two and keeps one.", "开局有三张锦囊；抽锦囊时看两张、留一张。", "開局有三張錦囊；抽錦囊時看兩張、留一張。")),
    };

    public static readonly IReadOnlyDictionary<TkCard, (Tri Name, Tri Effect)> Cards = new Dictionary<TkCard, (Tri, Tri)>
    {
        [TkCard.EmptyFort] = (new("Empty Fort", "空城计", "空城計"), new("When you must pay a toll: pay nothing.", "要付过路费时使用：分文不付。", "要付過路費時使用：分文不付。")),
        [TkCard.BorrowingArrows] = (new("Borrowing Arrows", "草船借箭", "草船借箭"), new("Every rival gives you 5 silver.", "每个对手给你5银。", "每個對手給你5銀。")),
        [TkCard.RedCliffs] = (new("Fire at Red Cliffs", "火烧赤壁", "火燒赤壁"), new("Lower one rival city by one stage (not a capital).", "一座对手城池降一级（都城除外）。", "一座對手城池降一級（都城除外）。")),
        [TkCard.EastWind] = (new("Borrowing the East Wind", "借东风", "借東風"), new("Instead of rolling, choose your move: 1 to 6 spaces.", "不掷骰子，自选走1至6格。", "不擲骰子，自選走1至6格。")),
        [TkCard.GardenOath] = (new("Oath of the Peach Garden", "桃园结义", "桃園結義"), new("Pick a rival: for three rounds neither of you pays the other tolls.", "选一个对手：三轮内互不付过路费。", "選一個對手：三輪內互不付過路費。")),
        [TkCard.SelfWound] = (new("Self-inflicted Wound", "苦肉计", "苦肉計"), new("Pay 1 gold now; the next toll paid to you is doubled.", "先付1金；你收的下一笔过路费加倍。", "先付1金；你收的下一筆過路費加倍。")),
        [TkCard.ChainedShips] = (new("Chained Ships", "连环计", "連環計"), new("Until your next turn, your tolls in one province are 50% higher.", "到你下回合前，你在一个州的过路费多五成。", "到你下回合前，你在一個州的過路費多五成。")),
        [TkCard.LuringTiger] = (new("Luring the Tiger", "调虎离山", "調虎離山"), new("Move a rival 3 spaces back; they act on the space they reach.", "让一个对手后退3格，并按所到之处行事。", "讓一個對手後退3格，並按所到之處行事。")),
        [TkCard.FeintEast] = (new("Feint East, Strike West", "声东击西", "聲東擊西"), new("Swap places with a rival. Neither of you acts on the new space.", "与一个对手互换位置，双方都不触发新格子。", "與一個對手互換位置，雙方都不觸發新格子。")),
        [TkCard.LoneRider] = (new("Lone Rider", "单骑救主", "單騎救主"), new("Leave the Dungeon at once, free.", "立即离开天牢，不用付钱。", "立即離開天牢，不用付錢。")),
        [TkCard.FivePasses] = (new("Five Passes", "过五关斩六将", "過五關斬六將"), new("Pay no pass tolls until you next reach the Court.", "再次经过朝堂之前，过关隘不付钱。", "再次經過朝堂之前，過關隘不付錢。")),
        [TkCard.ThreeVisits] = (new("Three Visits", "三顾茅庐", "三顧茅廬"), new("Buy the city you are on for 20% less.", "以八折买下你所在的城池。", "以八折買下你所在的城池。")),
        [TkCard.WarOfWords] = (new("War of Words", "舌战群儒", "舌戰群儒"), new("Take one stratagem card at random from a rival.", "随机拿走一个对手的一张锦囊。", "隨機拿走一個對手的一張錦囊。")),
        [TkCard.PlumsAhead] = (new("Plums Ahead", "望梅止渴", "望梅止渴"), new("When the levy is due: don't pay it.", "要交征兵钱时使用：不用交。", "要交徵兵錢時使用：不用交。")),
    };

    public static readonly IReadOnlyDictionary<TkEvent, (Tri Name, Tri Effect)> Events = new Dictionary<TkEvent, (Tri, Tri)>
    {
        [TkEvent.YellowTurbans] = (new("Yellow Turban Rising", "黄巾起义", "黃巾起義"), new("Every lord pays 2 silver 5 copper per stage they have built.", "每位主公按已建级数，每级付2银5铜。", "每位主公按已建級數，每級付2銀5銅。")),
        [TkEvent.BumperHarvest] = (new("Bumper Harvest", "丰年", "豐年"), new("Collect 1 gold.", "得1金。", "得1金。")),
        [TkEvent.ImperialGift] = (new("Imperial Gift", "天子赏赐", "天子賞賜"), new("Collect 1 gold 5 silver.", "得1金5银。", "得1金5銀。")),
        [TkEvent.MilitaryFarms] = (new("Military Farms", "屯田", "屯田"), new("Collect 2 silver for each city you own.", "每拥有一座城池得2银。", "每擁有一座城池得2銀。")),
        [TkEvent.BirthdayBanquet] = (new("Birthday Banquet", "寿宴", "壽宴"), new("Every rival gives you 3 silver.", "每个对手送你3银。", "每個對手送你3銀。")),
        [TkEvent.CallForTalent] = (new("Call for Talent", "招贤令", "招賢令"), new("Your next upgrade is free.", "你的下一次升级免费。", "你的下一次升級免費。")),
        [TkEvent.SummonedToCourt] = (new("Summoned to Court", "进京面圣", "進京面聖"), new("Go to the Court and collect 2 gold.", "前往朝堂，得2金。", "前往朝堂，得2金。")),
        [TkEvent.MarchOnLuoyang] = (new("March on Luoyang", "进军洛阳", "進軍洛陽"), new("Go to Luoyang: buy it, or pay its toll as usual.", "前往洛阳：照常买下或付过路费。", "前往洛陽：照常買下或付過路費。")),
        [TkEvent.LostAtHuarong] = (new("Lost at Huarong", "失路华容", "失路華容"), new("Go to the Dungeon.", "进天牢。", "進天牢。")),
        [TkEvent.Plague] = (new("Plague", "瘟疫", "瘟疫"), new("Pay 5 silver.", "付5银。", "付5銀。")),
        [TkEvent.Flood] = (new("Flood", "水淹七军", "水淹七軍"), new("Your most developed city drops one stage.", "你级数最高的城池降一级。", "你級數最高的城池降一級。")),
        [TkEvent.Earthquake] = (new("Earthquake", "地震", "地震"), new("Pay 1 silver 5 copper per stage you have built.", "按已建级数，每级付1银5铜。", "按已建級數，每級付1銀5銅。")),
        [TkEvent.SowingDiscord] = (new("Sowing Discord", "离间计", "離間計"), new("The rival with the most money pays you 1 gold.", "现钱最多的对手付你1金。", "現錢最多的對手付你1金。")),
    };

    public static readonly IReadOnlyDictionary<TkProvince, Tri> Provinces = new Dictionary<TkProvince, Tri>
    {
        [TkProvince.Nanzhong] = new("Nanzhong", "南中", "南中"),
        [TkProvince.Xiliang] = new("Xiliang", "西凉", "西涼"),
        [TkProvince.Jiangdong] = new("Jiangdong", "江东", "江東"),
        [TkProvince.Yizhou] = new("Yizhou", "益州", "益州"),
        [TkProvince.Jingzhou] = new("Jingzhou", "荆州", "荊州"),
        [TkProvince.Hebei] = new("Hebei", "河北", "河北"),
        [TkProvince.Zhongyuan] = new("Zhongyuan", "中原", "中原"),
        [TkProvince.Sili] = new("Sili", "司隶", "司隸"),
    };

    public static readonly Tri[] Stages =
    [
        new("Open city", "空城", "空城"), new("Walls", "城墙", "城牆"), new("Barracks", "兵营", "兵營"),
        new("Governor's hall", "太守府", "太守府"), new("Capital", "都城", "都城"),
    ];

    /// <summary>By <see cref="TkBuilding"/>; the first is an empty plot.</summary>
    public static readonly Tri[] Buildings =
    [
        new("Empty plot", "空地", "空地"), new("Market", "市集", "市集"), new("Tavern", "酒楼", "酒樓"),
        new("Music house", "乐坊", "樂坊"), new("Housing", "民居", "民居"),
    ];

    public static readonly Tri[] Ranks =
        [new("Magistrate", "县令", "縣令"), new("Governor", "太守", "太守"), new("Provincial lord", "州牧", "州牧"), new("King", "王", "王")];

    /// <summary>By space number: one line of history.</summary>
    public static readonly IReadOnlyDictionary<int, Tri> Histories = new Dictionary<int, Tri>
    {
        [1] = new("Where Cao Cao beat Ma Chao in 211.", "公元211年曹操在此击败马超。", "公元211年曹操在此擊敗馬超。"),
        [2] = new("The old western capital, where Lü Bu killed Dong Zhuo in 192.", "西京旧都。公元192年吕布在此杀董卓。", "西京舊都。公元192年呂布在此殺董卓。"),
        [4] = new("Home of Jiang Wei, who joined Zhuge Liang in 228.", "姜维的家乡。公元228年他归附诸葛亮。", "姜維的家鄉。公元228年他歸附諸葛亮。"),
        [5] = new("Frontier horse country, and the home of Dong Zhuo.", "边地牧马之乡，董卓的故里。", "邊地牧馬之鄉，董卓的故里。"),
        [6] = new("A garrison on the Silk Road, in the Hexi Corridor.", "河西走廊上的丝路重镇。", "河西走廊上的絲路重鎮。"),
        [8] = new("Won by Liu Bei in 219, who then became King of Hanzhong.", "公元219年刘备夺得汉中，自立为汉中王。", "公元219年劉備奪得漢中，自立為漢中王。"),
        [10] = new("The mountain gate of Shu, held by Jiang Wei against Zhong Hui in 263.", "蜀道天险。公元263年姜维在此挡住钟会大军。", "蜀道天險。公元263年姜維在此擋住鍾會大軍。"),
        [11] = new("Capital of Shu Han, and famous for its brocade.", "蜀汉都城，以蜀锦闻名。", "蜀漢都城，以蜀錦聞名。"),
        [12] = new("The far south-west. Lü Kai held it for Shu when the south rebelled.", "西南边陲。南中叛乱时，吕凯为蜀汉守住此地。", "西南邊陲。南中叛亂時，呂凱為蜀漢守住此地。"),
        [13] = new("Given its name after Zhuge Liang's southern campaign of 225.", "公元225年诸葛亮南征后改名建宁。", "公元225年諸葛亮南征後改名建寧。"),
        [14] = new("Today's Chongqing. Zhang Fei captured old Yan Yan here, and set him free.", "今重庆。张飞在此义释老将严颜。", "今重慶。張飛在此義釋老將嚴顏。"),
        [16] = new("Seat of Liu Biao, who governed Jingzhou.", "荆州牧刘表的治所。", "荊州牧劉表的治所。"),
        [17] = new("Cao Ren held it for about a year against Zhou Yu after Red Cliffs.", "赤壁战后，曹仁在此抵挡周瑜约一年。", "赤壁戰後，曹仁在此抵擋周瑜約一年。"),
        [19] = new("Sun Jian was governor here; later the old archer Huang Zhong served here.", "孙坚曾任长沙太守；老将黄忠也曾在此。", "孫堅曾任長沙太守；老將黃忠也曾在此。"),
        [20] = new("Where Cao Cao's fleet burned in the winter of 208.", "公元208年冬，曹操的战船在此被烧。", "公元208年冬，曹操的戰船在此被燒。"),
        [21] = new("Where Zhuge Liang won Sun Quan over to the alliance of 208.", "公元208年诸葛亮在此说服孙权联刘抗曹。", "公元208年諸葛亮在此說服孫權聯劉抗曹。"),
        [22] = new("Taken by Sun Ce from Wang Lang in 196.", "公元196年孙策从王朗手中夺得。", "公元196年孫策從王朗手中奪得。"),
        [23] = new("Sun Quan's capital from 229; today's Nanjing.", "公元229年起为东吴都城，今南京。", "公元229年起為東吳都城，今南京。"),
        [24] = new("Lü Bu's last stand, flooded out by Cao Cao in 198.", "公元198年曹操引水灌城，吕布在此败亡。", "公元198年曹操引水灌城，呂布在此敗亡。"),
        [26] = new("Where Cao Cao defeated Yuan Tan in 205.", "公元205年曹操在此击败袁谭。", "公元205年曹操在此擊敗袁譚。"),
        [27] = new("Land of Gongsun Zan and his White Horse riders.", "公孙瓒与白马义从驰骋之地。", "公孫瓚與白馬義從馳騁之地。"),
        [29] = new("Yuan Shao's base; Cao Cao later built the Bronze Bird Terrace here.", "袁绍的根据地，后来曹操在此筑铜雀台。", "袁紹的根據地，後來曹操在此築銅雀台。"),
        [30] = new("In the novel, three brothers fought Lü Bu here.", "小说中三英战吕布之地。", "小說中三英戰呂布之地。"),
        [31] = new("Cao Cao brought the Emperor here in 196.", "公元196年曹操迎天子于此。", "公元196年曹操迎天子於此。"),
        [32] = new("Zhang Xiu's surprise attack here in 197 nearly killed Cao Cao.", "公元197年张绣在此突袭，曹操险些丧命。", "公元197年張繡在此突襲，曹操險些喪命。"),
        [33] = new("The state's iron offices, begun under Emperor Wu of Han.", "汉武帝时开始设立的官营冶铁机构。", "漢武帝時開始設立的官營冶鐵機構。"),
        [34] = new("The salt lake of Hedong, near Guan Yu's home.", "河东盐池，关羽的家乡就在附近。", "河東鹽池，關羽的家鄉就在附近。"),
        [35] = new("Capital of the Later Han, burned in 190, and rebuilt as the capital of Wei.", "东汉都城，公元190年被焚，后为曹魏都城。", "東漢都城，公元190年被焚，後為曹魏都城。"),
    };
}
