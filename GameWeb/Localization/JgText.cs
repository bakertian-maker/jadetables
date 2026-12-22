using GameWeb.Games.Jungle;
using Microsoft.Extensions.Localization;

namespace GameWeb.Localization;

/// <summary>Jungle Chess words in the viewer's language: animals, sides, levels and how a game ended.</summary>
public sealed class JgText(IStringLocalizer<SharedResource> l)
{
    public string LevelName(JgLevel level) => level switch
    {
        JgLevel.Beginner => l["Beginner"],
        JgLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    public string SideName(JgSide side) => side == JgSide.Red ? l["Red"] : l["Blue"];

    public string AnimalName(JgAnimal animal) => animal switch
    {
        JgAnimal.Rat => l["Rat"],
        JgAnimal.Cat => l["Cat"],
        JgAnimal.Dog => l["Dog"],
        JgAnimal.Wolf => l["Wolf"],
        JgAnimal.Leopard => l["Leopard"],
        JgAnimal.Tiger => l["Tiger"],
        JgAnimal.Lion => l["Lion"],
        _ => l["Elephant"],
    };

    public string EndText(JgSide? winner, JgEnd end, Func<JgSide, string> name) => end switch
    {
        JgEnd.Den => l["{0} walked into the enemy den.", name(winner!.Value)],
        JgEnd.AllCaptured => l["{0} captured every enemy piece.", name(winner!.Value)],
        JgEnd.NoMoves => l["{0} has no move left.", name(JgGame.Other(winner!.Value))],
        JgEnd.Resigned => l["{0} resigned.", name(JgGame.Other(winner!.Value))],
        JgEnd.Repetition => l["The same position came up three times: a draw."],
        JgEnd.NoProgress => l["40 moves each with nothing captured: a draw."],
        _ => "",
    };
}
