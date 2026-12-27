namespace GameWeb.Games.Go;

/// <summary>
/// A fast Go board for both the rules and the computer's playouts. Points are stored on a padded
/// grid (one border row/column all round), so neighbours never need bounds checks. Each chain keeps
/// its stones in a circular list and a count of pseudo-liberties (one per stone–empty-point contact),
/// which is zero exactly when the chain has no liberties.
/// </summary>
public sealed class GoBoard
{
    public const byte Empty = 0, Black = 1, White = 2, Edge = 3;

    public readonly int N, W;
    /// <summary>Offsets to the four neighbours.</summary>
    public readonly int[] Dirs;
    /// <summary>Offsets to the four diagonal neighbours.</summary>
    public readonly int[] Diags;
    public readonly byte[] C;
    readonly int[] _next, _root, _libs, _size;
    // The empty points, for picking random moves quickly.
    readonly int[] _empty, _emptyPos;
    int _emptyCount;
    readonly int[] _mark;
    int _stamp;
    readonly ulong[] _zobrist;

    public ulong Hash { get; private set; }
    /// <summary>The point the side to move may not take back right now (simple ko), or -1.</summary>
    public int Ko { get; private set; } = -1;
    public byte ToMove { get; set; } = Black;
    /// <summary>Stones captured by Black and by White.</summary>
    public readonly int[] Prisoners = new int[3];
    /// <summary>Points of the stones taken by the last move.</summary>
    public int LastCaptureCount { get; private set; }

    static readonly Dictionary<int, ulong[]> ZobristBySize = [];

    public GoBoard(int n)
    {
        N = n;
        W = n + 2;
        int cells = W * W;
        Dirs = [1, -1, W, -W];
        Diags = [W + 1, W - 1, -W + 1, -W - 1];
        C = new byte[cells];
        _next = new int[cells];
        _root = new int[cells];
        _libs = new int[cells];
        _size = new int[cells];
        _empty = new int[cells];
        _emptyPos = new int[cells];
        _mark = new int[cells];
        lock (ZobristBySize)
        {
            if (!ZobristBySize.TryGetValue(n, out var z))
            {
                var rng = new Random(20261226 + n);
                z = new ulong[cells * 3];
                for (int i = 0; i < z.Length; i++) z[i] = (ulong)rng.NextInt64() ^ ((ulong)rng.Next() << 62);
                ZobristBySize[n] = z;
            }
            _zobrist = z;
        }
        for (int i = 0; i < cells; i++)
        {
            int r = i / W, c = i % W;
            if (r == 0 || c == 0 || r == W - 1 || c == W - 1) C[i] = Edge;
            else
            {
                _emptyPos[i] = _emptyCount;
                _empty[_emptyCount++] = i;
            }
        }
    }

    GoBoard(GoBoard b)
    {
        N = b.N; W = b.W; Dirs = b.Dirs; Diags = b.Diags; _zobrist = b._zobrist;
        C = (byte[])b.C.Clone();
        _next = (int[])b._next.Clone();
        _root = (int[])b._root.Clone();
        _libs = (int[])b._libs.Clone();
        _size = (int[])b._size.Clone();
        _empty = (int[])b._empty.Clone();
        _emptyPos = (int[])b._emptyPos.Clone();
        _emptyCount = b._emptyCount;
        _mark = new int[b._mark.Length];
        Hash = b.Hash; Ko = b.Ko; ToMove = b.ToMove;
        b.Prisoners.CopyTo(Prisoners, 0);
    }

    public GoBoard Clone() => new(this);

    /// <summary>Copies another board of the same size into this one (no allocation).</summary>
    public void CopyFrom(GoBoard b)
    {
        Array.Copy(b.C, C, C.Length);
        Array.Copy(b._next, _next, C.Length);
        Array.Copy(b._root, _root, C.Length);
        Array.Copy(b._libs, _libs, C.Length);
        Array.Copy(b._size, _size, C.Length);
        Array.Copy(b._empty, _empty, b._emptyCount);
        Array.Copy(b._emptyPos, _emptyPos, C.Length);
        _emptyCount = b._emptyCount;
        Hash = b.Hash; Ko = b.Ko; ToMove = b.ToMove;
        b.Prisoners.CopyTo(Prisoners, 0);
    }

    public static byte Opp(byte color) => (byte)(3 - color);
    public int Point(int row, int col) => (row + 1) * W + col + 1;
    public int Row(int p) => p / W - 1;
    public int Col(int p) => p % W - 1;
    public int EmptyCount => _emptyCount;
    public int EmptyAt(int i) => _empty[i];
    public int RootOf(int p) => _root[p];
    public int ChainSize(int p) => _size[_root[p]];
    public int NextInChain(int p) => _next[p];
    public ulong ZobristOf(int p, byte color) => _zobrist[p * 3 + color];

    /// <summary>The distinct liberties of the chain at p, counting no further than max.</summary>
    public int Liberties(int p, int max = int.MaxValue) => LibertiesExcept(p, -1, max);

    /// <summary>As Liberties, not counting the point except.</summary>
    public int LibertiesExcept(int p, int except, int max = int.MaxValue)
    {
        int stamp = ++_stamp, count = 0, s = p;
        do
        {
            foreach (var d in Dirs)
            {
                int q = s + d;
                if (C[q] == Empty && q != except && _mark[q] != stamp)
                {
                    _mark[q] = stamp;
                    if (++count >= max) return count;
                }
            }
            s = _next[s];
        } while (s != p);
        return count;
    }

    /// <summary>A liberty of the chain at p (the only one, for a chain in atari), or -1.</summary>
    public int AnyLiberty(int p)
    {
        int s = p;
        do
        {
            foreach (var d in Dirs) if (C[s + d] == Empty) return s + d;
            s = _next[s];
        } while (s != p);
        return -1;
    }

    /// <summary>True if the chain at p has exactly one liberty.</summary>
    public bool InAtari(int p) => Liberties(p, 2) == 1;

    /// <summary>Not occupied, not a ko retake and not suicide.</summary>
    public bool IsLegal(int p, byte color)
    {
        if (C[p] != Empty || p == Ko) return false;
        foreach (var d in Dirs)
        {
            int q = p + d;
            byte c = C[q];
            if (c == Empty) return true;
            if (c == Edge) continue;
            int r = _root[q];
            int touching = Touching(r, p);
            if (c == color) { if (_libs[r] - touching > 0) return true; }
            else if (_libs[r] - touching == 0) return true;   // captures
        }
        return false;
    }

    /// <summary>How many of p's neighbours belong to the chain rooted at r.</summary>
    int Touching(int r, int p)
    {
        int n = 0;
        foreach (var d in Dirs) if (C[p + d] is Black or White && _root[p + d] == r) n++;
        return n;
    }

    /// <summary>Surrounded by this colour (or the edge) on all four sides.</summary>
    public bool IsEyeShape(int p, byte color)
    {
        foreach (var d in Dirs) { byte c = C[p + d]; if (c != color && c != Edge) return false; }
        return true;
    }

    /// <summary>An eye shape that the opponent can't break: few enough enemy stones on the diagonals.</summary>
    public bool IsTrueEye(int p, byte color)
    {
        if (!IsEyeShape(p, color)) return false;
        int bad = 0, edges = 0;
        foreach (var d in Diags)
        {
            byte c = C[p + d];
            if (c == Edge) edges = 1;
            else if (c == Opp(color)) bad++;
        }
        return bad + edges < 2;
    }

    /// <summary>Plays a legal move for the side to move (check IsLegal first) and passes the turn.</summary>
    public void Play(int p) => Play(p, ToMove);

    public void Play(int p, byte color)
    {
        byte opp = Opp(color);
        int captured = 0, capturedPoint = -1;
        C[p] = color;
        Hash ^= _zobrist[p * 3 + color];
        RemoveEmpty(p);
        _root[p] = p; _next[p] = p; _size[p] = 1; _libs[p] = 0;
        foreach (var d in Dirs)
        {
            int q = p + d;
            byte c = C[q];
            if (c == Empty) _libs[p]++;
            else if (c is Black or White) _libs[_root[q]]--;
        }
        foreach (var d in Dirs)
        {
            int q = p + d;
            if (C[q] == color && _root[q] != _root[p]) Merge(_root[p], _root[q]);
        }
        foreach (var d in Dirs)
        {
            int q = p + d;
            if (C[q] == opp && _libs[_root[q]] == 0)
            {
                captured += _size[_root[q]];
                capturedPoint = q;
                RemoveChain(q);
            }
        }
        LastCaptureCount = captured;
        Prisoners[color] += captured;
        Ko = captured == 1 && _size[_root[p]] == 1 && _libs[_root[p]] == 1 ? capturedPoint : -1;
        ToMove = opp;
    }

    public void Pass()
    {
        Ko = -1;
        LastCaptureCount = 0;
        ToMove = Opp(ToMove);
    }

    void Merge(int a, int b)
    {
        if (_size[a] < _size[b]) (a, b) = (b, a);
        int s = b;
        do { _root[s] = a; s = _next[s]; } while (s != b);
        (_next[a], _next[b]) = (_next[b], _next[a]);
        _size[a] += _size[b];
        _libs[a] += _libs[b];
    }

    void RemoveChain(int p)
    {
        int s = p;
        do
        {
            int next = _next[s];
            byte color = C[s];
            C[s] = Empty;
            Hash ^= _zobrist[s * 3 + color];
            AddEmpty(s);
            s = next;
        } while (s != p);
        // Give the liberties back to the chains next to the emptied points.
        s = p;
        do
        {
            foreach (var d in Dirs)
            {
                int q = s + d;
                if (C[q] is Black or White) _libs[_root[q]]++;
            }
            s = _next[s];
        } while (s != p);
    }

    void RemoveEmpty(int p)
    {
        int i = _emptyPos[p], last = _empty[--_emptyCount];
        _empty[i] = last;
        _emptyPos[last] = i;
    }

    void AddEmpty(int p)
    {
        _emptyPos[p] = _emptyCount;
        _empty[_emptyCount++] = p;
    }

    /// <summary>
    /// How many liberties the chain would have after this colour plays at p, counting no further than max.
    /// A move that captures counts as max (it gains liberties).
    /// </summary>
    public int LibertiesAfterPlay(int p, byte color, int max)
    {
        byte opp = Opp(color);
        foreach (var d in Dirs)
        {
            int q = p + d;
            if (C[q] == opp && _libs[_root[q]] - Touching(_root[q], p) == 0) return max;
        }
        int stamp = ++_stamp, count = 0;
        foreach (var d in Dirs)
        {
            int q = p + d;
            if (C[q] == Empty && _mark[q] != stamp)
            {
                _mark[q] = stamp;
                if (++count >= max) return count;
            }
        }
        foreach (var d in Dirs)
        {
            int q = p + d;
            if (C[q] != color) continue;
            int s = q;
            do
            {
                foreach (var e in Dirs)
                {
                    int x = s + e;
                    if (C[x] == Empty && x != p && _mark[x] != stamp)
                    {
                        _mark[x] = stamp;
                        if (++count >= max) return count;
                    }
                }
                s = _next[s];
            } while (s != q);
        }
        return count;
    }

    /// <summary>True if any of p's neighbours is a stone of this colour.</summary>
    public bool HasNeighbour(int p, byte color)
    {
        foreach (var d in Dirs) if (C[p + d] == color) return true;
        return false;
    }

    /// <summary>Lines from the nearest edge: 0 on the first line.</summary>
    public int EdgeDistance(int p)
    {
        int r = Row(p), c = Col(p);
        return Math.Min(Math.Min(r, c), Math.Min(N - 1 - r, N - 1 - c));
    }

    /// <summary>Area score from Black's side for a finished playout: stones plus surrounded empty points.</summary>
    public int AreaScoreBlack()
    {
        int score = 0;
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
            {
                int p = (r + 1) * W + c + 1;
                byte col = C[p];
                if (col == Black) score++;
                else if (col == White) score--;
                else
                {
                    int b = 0, w = 0;
                    foreach (var d in Dirs) { if (C[p + d] == Black) b++; else if (C[p + d] == White) w++; }
                    if (b > 0 && w == 0) score++;
                    else if (w > 0 && b == 0) score--;
                }
            }
        return score;
    }
}
