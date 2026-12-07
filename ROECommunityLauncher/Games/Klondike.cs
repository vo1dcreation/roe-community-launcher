namespace ROECommunityLauncher.Games;

/// <summary>
/// Solitär (Klondike, eine Karte ziehen, beliebig oft neu mischen). Reine Spiel-Logik ohne Oberfläche.
/// Karten als Zahl 1..52: Farbe = (id-1)/13 (0 Pik, 1 Herz, 2 Karo, 3 Kreuz), Wert = (id-1)%13+1.
/// In gespeicherten Ständen steht eine verdeckte Karte als negative Zahl.
/// </summary>
public sealed class Klondike
{
    public readonly struct Card
    {
        public Card(int id, bool up) { Id = id; Up = up; }
        public int Id { get; }
        public bool Up { get; }
        public int Suit => (Id - 1) / 13;
        public int Rank => (Id - 1) % 13 + 1;
        public bool Red => Suit is 1 or 2;
        public Card Flip(bool up) => new(Id, up);
    }

    /// <summary>Quelle einer Bewegung: Reihe (ab Index), Ablage oder Fundament.</summary>
    public readonly record struct Src(char Kind, int Index, int From = 0)
    {
        public static Src Tab(int col, int from) => new('t', col, from);
        public static Src Waste => new('w', 0);
        public static Src Found(int i) => new('f', i);
    }

    /// <summary>Ziel: Reihe 0..6 oder Fundament 0..3.</summary>
    public readonly record struct Target(bool Foundation, int Index);

    public List<Card>[] Tab { get; private set; } = Enumerable.Range(0, 7).Select(_ => new List<Card>()).ToArray();
    public List<Card> Stock { get; private set; } = new();
    public List<Card> Waste { get; private set; } = new();
    public List<Card>[] Found { get; private set; } = Enumerable.Range(0, 4).Select(_ => new List<Card>()).ToArray();
    public int Moves { get; private set; }
    public int Score { get; private set; }
    public long ElapsedMs { get; set; }
    public int Seed { get; private set; }
    private readonly List<string> _history = new();
    private List<string> _log = new();

    /// <summary>Zugprotokoll zum Nachspielen auf der Support-Seite ("d" ziehen, "a" automatisch, "t3:5-f1" usw.).</summary>
    public string MovesText => string.Join(" ", _log);

    public bool Won => Found.Sum(f => f.Count) == 52;
    public bool Started => Moves > 0;
    public bool CanUndo => _history.Count > 0;
    public bool CanAutoFinish => !Won && Stock.Count == 0 && Waste.Count == 0 && Tab.All(c => c.All(x => x.Up));

    // ---------- Mischen ----------
    private static Func<double> Rng(int seed)
    {
        var s = seed;
        return () =>
        {
            unchecked
            {
                s += 0x6D2B79F5;
                var t = (uint)s;
                t = (t ^ (t >> 15)) * (t | 1);
                t ^= t + (t ^ (t >> 7)) * (t | 61);
                return ((t ^ (t >> 14)) >> 0) / 4294967296.0;
            }
        };
    }

    public static Klondike Deal(int seed)
    {
        var r = Rng(seed);
        var d = Enumerable.Range(1, 52).ToArray();
        for (var i = d.Length - 1; i > 0; i--) { var j = (int)Math.Floor(r() * (i + 1)); (d[i], d[j]) = (d[j], d[i]); }
        var g = new Klondike { Seed = seed };
        var p = 0;
        for (var c = 0; c < 7; c++)
            for (var i = 0; i <= c; i++) g.Tab[c].Add(new Card(d[p++], i == c));
        while (p < 52) g.Stock.Add(new Card(d[p++], false));
        return g;
    }

    // ---------- Regeln ----------
    public List<Card> Moving(Src s) => s.Kind switch
    {
        't' => s.From < Tab[s.Index].Count ? Tab[s.Index].GetRange(s.From, Tab[s.Index].Count - s.From) : new(),
        'w' => Waste.Count > 0 ? new() { Waste[^1] } : new(),
        _ => Found[s.Index].Count > 0 ? new() { Found[s.Index][^1] } : new(),
    };

    private static bool FitsFoundation(List<Card> f, Card c) => f.Count == 0 ? c.Rank == 1 : f[^1].Suit == c.Suit && f[^1].Rank == c.Rank - 1;
    private static bool FitsTableau(List<Card> col, Card c) => col.Count == 0 ? c.Rank == 13 : col[^1].Up && col[^1].Red != c.Red && col[^1].Rank == c.Rank + 1;

    public bool CanDrop(Src s, Target t)
    {
        var cards = Moving(s);
        if (cards.Count == 0 || !cards[0].Up) return false;
        if (t.Foundation) return cards.Count == 1 && !(s.Kind == 'f' && s.Index == t.Index) && FitsFoundation(Found[t.Index], cards[0]);
        if (s.Kind == 't' && s.Index == t.Index) return false;
        return FitsTableau(Tab[t.Index], cards[0]);
    }

    /// <summary>Bester Platz für einen Klick: erst Fundament, dann Reihe mit Karten, dann leere Reihe (König nicht von leer auf leer).</summary>
    public Target? Best(Src s)
    {
        for (var i = 0; i < 4; i++) if (CanDrop(s, new(true, i))) return new(true, i);
        foreach (var c in Enumerable.Range(0, 7).OrderBy(c => Tab[c].Count == 0 ? 1 : 0))
            if (!(s.Kind == 't' && s.From == 0 && Tab[c].Count == 0) && CanDrop(s, new(false, c))) return new(false, c);
        return null;
    }

    public bool Drop(Src s, Target t)
    {
        if (!CanDrop(s, t)) return false;
        Save();
        List<Card> cards;
        if (s.Kind == 't') { cards = Moving(s); Tab[s.Index].RemoveRange(s.From, cards.Count); }
        else { var a = s.Kind == 'w' ? Waste : Found[s.Index]; cards = new() { a[^1] }; a.RemoveAt(a.Count - 1); }
        var pts = 0;
        if (t.Foundation) { Found[t.Index].Add(cards[0]); pts = s.Kind == 'f' ? 0 : 10; }
        else { Tab[t.Index].AddRange(cards); pts = s.Kind == 'w' ? 5 : s.Kind == 'f' ? -15 : 0; }
        if (s.Kind == 't' && Tab[s.Index].Count > 0 && !Tab[s.Index][^1].Up) { Tab[s.Index][^1] = Tab[s.Index][^1].Flip(true); pts += 5; }
        _log.Add((s.Kind == 't' ? $"t{s.Index}:{s.From}" : s.Kind == 'w' ? "w" : $"f{s.Index}") + "-" + (t.Foundation ? "f" : "t") + t.Index);
        Done(pts);
        return true;
    }

    /// <summary>Stapel oben links: eine Karte aufdecken, leer → Ablage wieder umdrehen.</summary>
    public bool Draw()
    {
        if (Stock.Count == 0 && Waste.Count == 0) return false;
        Save();
        if (Stock.Count == 0) { Stock = Enumerable.Reverse(Waste).Select(c => c.Flip(false)).ToList(); Waste = new(); }
        else { Waste.Add(Stock[^1].Flip(true)); Stock.RemoveAt(Stock.Count - 1); }
        _log.Add("d");
        Done(0);
        return true;
    }

    public Src? Hint()
    {
        var srcs = new List<Src> { Src.Waste };
        for (var c = 0; c < 7; c++) for (var i = 0; i < Tab[c].Count; i++) if (Tab[c][i].Up) srcs.Add(Src.Tab(c, i));
        foreach (var s in srcs)
        {
            for (var i = 0; i < 4; i++) if (CanDrop(s, new(true, i))) return s;
            for (var c = 0; c < 7; c++)
                if (CanDrop(s, new(false, c)) && !(s.Kind == 't' && s.From == 0 && Tab[c].Count == 0)) return s;
        }
        return null;   // nichts passt: vom Stapel ziehen
    }

    public void AutoFinish()
    {
        if (!CanAutoFinish) return;
        Save();
        var pts = 0;
        for (var moved = true; moved;)
        {
            moved = false;
            foreach (var col in Tab)
            {
                if (col.Count == 0) continue;
                for (var f = 0; f < 4; f++)
                    if (FitsFoundation(Found[f], col[^1])) { Found[f].Add(col[^1]); col.RemoveAt(col.Count - 1); pts += 10; moved = true; break; }
            }
        }
        _log.Add("a");
        Done(pts);
    }

    public void Undo()
    {
        if (_history.Count == 0) return;
        var keepMs = ElapsedMs;
        Load(_history[^1]);
        _history.RemoveAt(_history.Count - 1);
        ElapsedMs = keepMs;
    }

    private void Save() { _history.Add(Encode()); if (_history.Count > 80) _history.RemoveAt(0); }
    private void Done(int pts) { Moves++; Score = Math.Max(0, Score + pts); }

    // ---------- Speichern ----------
    private static string Enc(IEnumerable<Card> cs) => string.Join(",", cs.Select(c => c.Up ? c.Id : -c.Id));
    private static List<Card> Dec(string s) => s.Length == 0 ? new() : s.Split(',').Select(int.Parse).Select(n => new Card(Math.Abs(n), n > 0)).ToList();

    /// <summary>Spielstand als Text: Reihen|Stapel|Ablage|Fundamente|Züge|Punkte|Zeit|Seed.</summary>
    public string Encode() =>
        string.Join("|", Tab.Select(Enc).Concat(new[] { Enc(Stock), Enc(Waste) }).Concat(Found.Select(Enc))
            .Concat(new[] { Moves.ToString(), Score.ToString(), ElapsedMs.ToString(), Seed.ToString(), string.Join(" ", _log) }));

    private void Load(string s)
    {
        var p = s.Split('|');
        Tab = p.Take(7).Select(Dec).ToArray();
        Stock = Dec(p[7]); Waste = Dec(p[8]);
        Found = p.Skip(9).Take(4).Select(Dec).ToArray();
        Moves = int.Parse(p[13]); Score = int.Parse(p[14]); ElapsedMs = long.Parse(p[15]); Seed = int.Parse(p[16]);
        _log = p.Length > 17 && p[17].Length > 0 ? p[17].Split(' ').ToList() : new();
    }

    public static Klondike? Decode(string? s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        try
        {
            var g = new Klondike(); g.Load(s);
            var all = g.Tab.SelectMany(c => c).Concat(g.Stock).Concat(g.Waste).Concat(g.Found.SelectMany(f => f)).Select(c => c.Id).ToList();
            return all.Count == 52 && all.Distinct().Count() == 52 && all.All(i => i is >= 1 and <= 52) ? g : null;
        }
        catch { return null; }
    }
}
