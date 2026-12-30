namespace GameWeb.Games.MahjongSolitaire;

/// <summary>
/// Looks for a way to clear what is left of a board. It takes pairs that can do no harm at once (all that is left of
/// a face is free) and tries the others in turn, remembering boards that led nowhere.
/// </summary>
public static class SolitaireSolver
{
    /// <summary>Null: gave up before knowing. Otherwise whether it can be cleared, and if so how.</summary>
    public readonly record struct Answer(bool? CanClear, IReadOnlyList<TilePair> Pairs);

    public static Answer Solve(SolitaireLayout layout, int[] kinds, bool[] present, int budget = 24_000, int tries = 16)
    {
        // Several short searches that prefer different pairs find a way out sooner than one long one.
        for (int attempt = 0; attempt < tries; attempt++)
        {
            var search = new Search(layout, kinds, (bool[])present.Clone(), budget / tries, new Random(attempt));
            if (search.Run() is bool found) return new(found, found ? search.Pairs : []);
        }
        return new(null, []);
    }

    sealed class Search(SolitaireLayout layout, int[] kinds, bool[] present, int budget, Random random)
    {
        readonly HashSet<(ulong, ulong, ulong)> _deadEnds = [];
        readonly int[] _left = Counts(kinds, present);
        readonly int _kinds = kinds.Max() + 1;
        int _budget = budget;

        public List<TilePair> Pairs { get; } = [];

        static int[] Counts(int[] kinds, bool[] present)
        {
            var counts = new int[kinds.Max() + 1];
            for (int i = 0; i < kinds.Length; i++) if (present[i]) counts[kinds[i]]++;
            return counts;
        }

        /// <summary>True: cleared. False: every way was tried. Null: out of budget.</summary>
        public bool? Run()
        {
            int start = Pairs.Count;
            var free = new List<int>[_kinds];
            List<(TilePair Pair, double Worth)> options;
            while (true)
            {
                if (_budget-- <= 0) { Back(start); return null; }
                for (int k = 0; k < _kinds; k++) free[k] = [];
                int remaining = 0;
                for (int i = 0; i < kinds.Length; i++)
                {
                    if (!present[i]) continue;
                    remaining++;
                    if (layout.IsFree(present, i)) free[kinds[i]].Add(i);
                }
                if (remaining == 0) return true;

                bool took = false;
                for (int k = 0; k < _kinds; k++)
                    if (free[k].Count >= 2 && free[k].Count == _left[k])
                    {
                        for (int i = 0; i < free[k].Count; i += 2) Take(new(free[k][i], free[k][i + 1]));
                        took = true;
                    }
                if (took) continue;

                options = [];
                for (int k = 0; k < _kinds; k++)
                    for (int a = 0; a < free[k].Count; a++)
                        for (int b = a + 1; b < free[k].Count; b++)
                        {
                            var pair = new TilePair(free[k][a], free[k][b]);
                            options.Add((pair, Worth(pair, free) + random.NextDouble() * 1.5));
                        }
                break;
            }

            var key = Key();
            if (options.Count == 0 || _deadEnds.Contains(key)) { Back(start); return false; }
            foreach (var (pair, _) in options.OrderByDescending(o => o.Worth))
            {
                Take(pair);
                var found = Run();
                if (found == true) return true;
                if (found is null) { Back(start); return null; }
                Back(Pairs.Count - 1);
            }
            _deadEnds.Add(key);
            Back(start);
            return false;
        }

        /// <summary>Higher layers first, and whatever frees the most tiles.</summary>
        double Worth(TilePair pair, List<int>[] free)
        {
            double worth = layout.Positions[pair.First].Layer + layout.Positions[pair.Second].Layer;
            present[pair.First] = present[pair.Second] = false;
            int before = 0, after = 0;
            foreach (var list in free) before += list.Count;
            for (int i = 0; i < kinds.Length; i++) if (present[i] && layout.IsFree(present, i)) after++;
            present[pair.First] = present[pair.Second] = true;
            return worth + after - (before - 2);
        }

        void Take(TilePair pair)
        {
            present[pair.First] = present[pair.Second] = false;
            _left[kinds[pair.First]] -= 2;
            Pairs.Add(pair);
        }

        void Back(int count)
        {
            while (Pairs.Count > count)
            {
                var pair = Pairs[^1];
                Pairs.RemoveAt(Pairs.Count - 1);
                present[pair.First] = present[pair.Second] = true;
                _left[kinds[pair.First]] += 2;
            }
        }

        (ulong, ulong, ulong) Key()
        {
            ulong a = 0, b = 0, c = 0;
            for (int i = 0; i < present.Length; i++)
            {
                if (!present[i]) continue;
                if (i < 64) a |= 1UL << i;
                else if (i < 128) b |= 1UL << (i - 64);
                else c |= 1UL << (i - 128);
            }
            return (a, b, c);
        }
    }
}
