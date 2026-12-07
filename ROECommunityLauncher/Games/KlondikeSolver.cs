namespace ROECommunityLauncher.Games;

/// <summary>
/// Prüft, ob eine Mischung lösbar ist (eine Karte ziehen, beliebig oft neu mischen). Weil man den Stapel beliebig oft
/// durchgehen kann, ist jede Karte in Stapel und Ablage erreichbar; der Löser behandelt sie als eine Menge ("Talon").
/// Tiefensuche mit gemerkten Ständen und einer Obergrenze an Knoten: findet er innerhalb der Grenze keine Lösung,
/// gilt die Mischung als nicht lösbar und es wird die nächste genommen. So bekommt man nur garantiert lösbare Spiele.
/// </summary>
public static class KlondikeSolver
{
    private sealed class State
    {
        public List<int>[] Tab = new List<int>[7];   // >0 offen, <0 verdeckt
        public List<int> Talon = new();
        public int[] Found = new int[4];             // höchster abgelegter Wert je Farbe
        public State Copy() => new() { Tab = Tab.Select(c => new List<int>(c)).ToArray(), Talon = new List<int>(Talon), Found = (int[])Found.Clone() };
    }

    private static int Suit(int id) => (Math.Abs(id) - 1) / 13;
    private static int Rank(int id) => (Math.Abs(id) - 1) % 13 + 1;
    private static bool Red(int id) => Suit(id) is 1 or 2;

    public static bool Solvable(Klondike g, int nodeLimit = 150_000)
    {
        var s = new State();
        for (var c = 0; c < 7; c++) s.Tab[c] = g.Tab[c].Select(x => x.Up ? x.Id : -x.Id).ToList();
        s.Talon = g.Stock.Concat(g.Waste).Select(x => x.Id).ToList();
        for (var f = 0; f < 4; f++) s.Found[f] = g.Found[f].Count;
        var seen = new HashSet<string>();
        var nodes = 0;
        return Search(s, seen, ref nodes, nodeLimit);
    }

    /// <summary>Erste lösbare Mischung ab einem Startwert (höchstens 80 Versuche).</summary>
    public static int FirstSolvableSeed(int start, CancellationToken ct = default)
    {
        for (var k = 0; k < 80 && !ct.IsCancellationRequested; k++)
            if (Solvable(Klondike.Deal(start + k))) return start + k;
        return start;
    }

    private static string Key(State s) =>
        string.Join("/", s.Tab.Select(c => string.Join(",", c)).OrderBy(x => x, StringComparer.Ordinal)) + "#" + string.Join(",", s.Talon.OrderBy(x => x)) + "#" + string.Join(",", s.Found);

    private static bool CanFound(State s, int id) => s.Found[Suit(id)] == Rank(id) - 1;

    /// <summary>Sicher ablegen: Karten, die kein anderer Zug mehr braucht (Wert höchstens 2 über den Gegenfarben).</summary>
    private static void AutoPlay(State s)
    {
        for (var moved = true; moved;)
        {
            moved = false;
            for (var c = 0; c < 7; c++)
            {
                var col = s.Tab[c];
                if (col.Count == 0 || col[^1] < 0) continue;
                var id = col[^1];
                if (CanFound(s, id) && Safe(s, id)) { s.Found[Suit(id)]++; col.RemoveAt(col.Count - 1); Reveal(col); moved = true; }
            }
            for (var i = s.Talon.Count - 1; i >= 0; i--)
            {
                var id = s.Talon[i];
                if (CanFound(s, id) && Safe(s, id)) { s.Found[Suit(id)]++; s.Talon.RemoveAt(i); moved = true; }
            }
        }
    }

    private static bool Safe(State s, int id)
    {
        var r = Rank(id);
        if (r <= 2) return true;
        var red = Red(id);
        var oppMin = Enumerable.Range(0, 4).Where(f => (f is 1 or 2) != red).Min(f => s.Found[f]);
        return r <= oppMin + 2;
    }

    private static void Reveal(List<int> col) { if (col.Count > 0 && col[^1] < 0) col[^1] = -col[^1]; }

    private static bool Search(State s, HashSet<string> seen, ref int nodes, int limit)
    {
        AutoPlay(s);
        if (s.Found.Sum() == 52) return true;
        // Alles offen und kein Talon mehr: Rest ist immer ablegbar
        if (s.Talon.Count == 0 && s.Tab.All(c => c.All(x => x > 0))) return true;
        if (++nodes > limit || !seen.Add(Key(s))) return false;

        // 1. Reihe → Fundament
        for (var c = 0; c < 7; c++)
        {
            var col = s.Tab[c];
            if (col.Count == 0 || col[^1] < 0 || !CanFound(s, col[^1])) continue;
            var n = s.Copy(); var id = n.Tab[c][^1]; n.Found[Suit(id)]++; n.Tab[c].RemoveAt(n.Tab[c].Count - 1); Reveal(n.Tab[c]);
            if (Search(n, seen, ref nodes, limit)) return true;
        }
        // 2. Reihe → Reihe, nur wenn eine verdeckte Karte frei wird oder eine Reihe leer wird
        for (var c = 0; c < 7; c++)
        {
            var col = s.Tab[c];
            var first = col.FindIndex(x => x > 0);
            if (first < 0) continue;
            var id = col[first];
            for (var t = 0; t < 7; t++)
            {
                if (t == c) continue;
                var dst = s.Tab[t];
                bool fits = dst.Count == 0 ? Rank(id) == 13 && first > 0 : dst[^1] > 0 && Red(dst[^1]) != Red(id) && Rank(dst[^1]) == Rank(id) + 1;
                if (!fits) continue;
                var n = s.Copy();
                var moving = n.Tab[c].GetRange(first, n.Tab[c].Count - first);
                n.Tab[c].RemoveRange(first, moving.Count); Reveal(n.Tab[c]); n.Tab[t].AddRange(moving);
                if (Search(n, seen, ref nodes, limit)) return true;
                if (dst.Count == 0) break;   // ein leerer Platz genügt
            }
        }
        // 3. Talon → Fundament / Reihe
        for (var i = 0; i < s.Talon.Count; i++)
        {
            var id = s.Talon[i];
            if (CanFound(s, id))
            {
                var n = s.Copy(); n.Talon.RemoveAt(i); n.Found[Suit(id)]++;
                if (Search(n, seen, ref nodes, limit)) return true;
            }
            for (var t = 0; t < 7; t++)
            {
                var dst = s.Tab[t];
                bool fits = dst.Count == 0 ? Rank(id) == 13 : dst[^1] > 0 && Red(dst[^1]) != Red(id) && Rank(dst[^1]) == Rank(id) + 1;
                if (!fits) continue;
                var n = s.Copy(); n.Talon.RemoveAt(i); n.Tab[t].Add(id);
                if (Search(n, seen, ref nodes, limit)) return true;
                if (dst.Count == 0) break;
            }
        }
        // 4. Teilstapel versetzen, damit darunter eine Karte aufs Fundament kann
        for (var c = 0; c < 7; c++)
        {
            var col = s.Tab[c];
            for (var i = col.FindIndex(x => x > 0) + 1; i > 0 && i < col.Count; i++)
            {
                if (!CanFound(s, col[i - 1])) continue;
                var id = col[i];
                for (var t = 0; t < 7; t++)
                {
                    if (t == c || s.Tab[t].Count == 0) continue;
                    var dst = s.Tab[t];
                    if (!(dst[^1] > 0 && Red(dst[^1]) != Red(id) && Rank(dst[^1]) == Rank(id) + 1)) continue;
                    var n = s.Copy();
                    var moving = n.Tab[c].GetRange(i, n.Tab[c].Count - i);
                    n.Tab[c].RemoveRange(i, moving.Count); n.Tab[t].AddRange(moving);
                    if (Search(n, seen, ref nodes, limit)) return true;
                }
            }
        }
        return false;
    }
}
