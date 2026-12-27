using GameWeb.Games.Junqi;
using GameWeb.Games.Junqi4;
using Microsoft.Extensions.Localization;

namespace GameWeb.Localization;

/// <summary>Four-player Junqi words: seat names, log lines, how a game ended. Piece names come from <see cref="JqText"/>.</summary>
public sealed class J4Text(IStringLocalizer<SharedResource> l, JqText jq)
{
    public string SeatName(int seat) => seat switch
    {
        0 => l["South"],
        1 => l["East"],
        2 => l["North"],
        _ => l["West"],
    };

    public string LogLine(J4LogView e, Func<int, string> name)
    {
        string Piece(JqType? t) => t is JqType x ? jq.PieceName(x) : "";
        string attacker = e.Attacker is null ? name(e.Seat) : $"{name(e.Seat)} ({Piece(e.Attacker)})";
        string defender = e.DefenderSeat < 0 ? "" : e.Defender is null ? name(e.DefenderSeat) : $"{name(e.DefenderSeat)} ({Piece(e.Defender)})";
        return e.Outcome switch
        {
            JqOutcome.None => l["{0} moved.", name(e.Seat)],
            JqOutcome.AttackerWins => l["{0} attacked {1} and won.", attacker, defender],
            JqOutcome.DefenderWins => l["{0} attacked {1} and lost.", attacker, defender],
            JqOutcome.BothRemoved => l["{0} attacked {1}: both pieces removed.", attacker, defender],
            JqOutcome.FlagCaptured => l["{0} captured {1}'s flag! {1} is out.", name(e.Seat), name(e.DefenderSeat)],
            _ => "",
        };
    }

    public string EndText(int? winnerTeam, J4End end, Func<int, string> name) => end switch
    {
        J4End.TeamDefeated => l["{0} and {1} are both out.", name(1 - winnerTeam!.Value), name(3 - winnerTeam.Value)],
        J4End.Resigned => l["{0} and {1} are both out.", name(1 - winnerTeam!.Value), name(3 - winnerTeam.Value)],
        J4End.NoBattleDraw => l["{0} moves without a battle: a draw.", J4Game.NoBattleLimit],
        J4End.MoveLimitDraw => l["The move limit was reached: a draw."],
        _ => "",
    };
}
