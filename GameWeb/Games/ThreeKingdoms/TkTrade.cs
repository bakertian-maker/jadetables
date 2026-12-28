namespace GameWeb.Games.ThreeKingdoms;

/// <summary>A deal one lord offers another: places against places, with money on one side if they like.</summary>
/// <param name="Gives">The spaces that go from <paramref name="From"/> to <paramref name="To"/>.</param>
/// <param name="Gets">The spaces that go the other way.</param>
/// <param name="Pays">Money from <paramref name="From"/> to <paramref name="To"/>; below 0 it goes the other way.</param>
public sealed record TkTrade(int From, int To, IReadOnlyList<int> Gives, IReadOnlyList<int> Gets, int Pays)
{
    /// <summary>What a seat hands over, and what it receives.</summary>
    public IReadOnlyList<int> GivenBy(int seat) => seat == From ? Gives : seat == To ? Gets : [];
    public IReadOnlyList<int> GivenTo(int seat) => seat == From ? Gets : seat == To ? Gives : [];
    public int PaidBy(int seat) => Math.Max(0, seat == From ? Pays : seat == To ? -Pays : 0);

    public int OwnerAfter(int space, int owner) => Gives.Contains(space) ? To : Gets.Contains(space) ? From : owner;

    /// <summary>The provinces that become whole through this deal, each with its new lord.</summary>
    public IEnumerable<(int Seat, TkProvince Province)> NewProvinces(Func<int, int> ownerOf)
    {
        foreach (var province in Enum.GetValues<TkProvince>())
        {
            var cities = TkBoard.CitiesOf(province);
            int lord = OwnerAfter(cities[0], ownerOf(cities[0]));
            if (lord >= 0 && cities.All(i => OwnerAfter(i, ownerOf(i)) == lord) && !cities.All(i => ownerOf(i) == lord)) yield return (lord, province);
        }
    }
}

/// <summary>What a computer lord thinks of a deal.</summary>
public enum TkMood { No, Close, Yes }
