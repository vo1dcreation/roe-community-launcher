namespace ROECommunityLauncher.Games;

/// <summary>
/// Minesweeper ohne Oberfläche. Minen werden erst beim ersten Aufdecken verteilt, nie auf dem ersten Feld und seinen
/// Nachbarn, damit man immer mit einer offenen Fläche beginnt. Leere Felder decken ihre Nachbarn mit auf.
/// </summary>
public sealed class Minesweeper
{
    public enum Cell : byte { Covered, Open, Flag }

    public int W { get; }
    public int H { get; }
    public int Mines { get; }
    public string Level { get; }
    public long ElapsedMs { get; set; }
    public bool Started { get; private set; }
    public bool Lost { get; private set; }
    public bool Won { get; private set; }
    public bool Over => Lost || Won;
    /// <summary>Feld, auf dem die Mine ausgelöst wurde (-1, -1 = keins).</summary>
    public (int X, int Y) Hit { get; private set; } = (-1, -1);

    private readonly bool[,] _mine;
    private readonly byte[,] _near;
    private readonly Cell[,] _state;
    private int _opened;

    public static readonly (string Id, int W, int H, int Mines)[] Levels =
    {
        ("easy", 9, 9, 10), ("medium", 16, 16, 40), ("hard", 30, 16, 99),
    };

    public Minesweeper(string level)
    {
        var l = Levels.FirstOrDefault(x => x.Id == level);
        if (l.Id == null) l = Levels[0];
        (Level, W, H, Mines) = (l.Id, l.W, l.H, l.Mines);
        _mine = new bool[W, H]; _near = new byte[W, H]; _state = new Cell[W, H];
    }

    public bool IsMine(int x, int y) => _mine[x, y];
    public int Near(int x, int y) => _near[x, y];
    public Cell State(int x, int y) => _state[x, y];
    public int FlagsLeft
    {
        get { var f = 0; for (var x = 0; x < W; x++) for (var y = 0; y < H; y++) if (_state[x, y] == Cell.Flag) f++; return Mines - f; }
    }

    private IEnumerable<(int X, int Y)> Around(int x, int y)
    {
        for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                int nx = x + dx, ny = y + dy;
                if (nx >= 0 && ny >= 0 && nx < W && ny < H) yield return (nx, ny);
            }
    }

    private void Place(int sx, int sy)
    {
        var free = new List<(int, int)>();
        for (var x = 0; x < W; x++)
            for (var y = 0; y < H; y++)
                if (Math.Abs(x - sx) > 1 || Math.Abs(y - sy) > 1) free.Add((x, y));
        var rnd = Random.Shared;
        for (var i = 0; i < Mines && free.Count > 0; i++)
        {
            var k = rnd.Next(free.Count);
            var (mx, my) = free[k]; free.RemoveAt(k);
            _mine[mx, my] = true;
        }
        for (var x = 0; x < W; x++)
            for (var y = 0; y < H; y++)
                _near[x, y] = (byte)Around(x, y).Count(p => _mine[p.X, p.Y]);
        Started = true;
    }

    /// <summary>Feld aufdecken. Auf einer offenen Zahl mit passend vielen Flaggen: Nachbarn aufdecken.</summary>
    public bool Open(int x, int y)
    {
        if (Over) return false;
        if (!Started) Place(x, y);
        if (_state[x, y] == Cell.Flag) return false;
        if (_state[x, y] == Cell.Open) return Chord(x, y);
        Reveal(x, y);
        CheckWin();
        return true;
    }

    private bool Chord(int x, int y)
    {
        if (_near[x, y] == 0 || Around(x, y).Count(p => _state[p.X, p.Y] == Cell.Flag) != _near[x, y]) return false;
        var any = false;
        foreach (var (nx, ny) in Around(x, y).ToList())
            if (_state[nx, ny] == Cell.Covered) { Reveal(nx, ny); any = true; if (Lost) break; }
        CheckWin();
        return any;
    }

    private void Reveal(int x, int y)
    {
        if (_state[x, y] != Cell.Covered) return;
        if (_mine[x, y]) { _state[x, y] = Cell.Open; Lost = true; Hit = (x, y); return; }
        var stack = new Stack<(int, int)>();
        stack.Push((x, y));
        while (stack.Count > 0)
        {
            var (cx, cy) = stack.Pop();
            if (_state[cx, cy] != Cell.Covered || _mine[cx, cy]) continue;
            _state[cx, cy] = Cell.Open; _opened++;
            if (_near[cx, cy] == 0)
                foreach (var p in Around(cx, cy)) if (_state[p.X, p.Y] == Cell.Covered) stack.Push(p);
        }
    }

    public bool ToggleFlag(int x, int y)
    {
        if (Over || _state[x, y] == Cell.Open) return false;
        _state[x, y] = _state[x, y] == Cell.Flag ? Cell.Covered : Cell.Flag;
        return true;
    }

    private void CheckWin()
    {
        if (Lost || _opened != W * H - Mines) return;
        Won = true;
        for (var x = 0; x < W; x++) for (var y = 0; y < H; y++) if (_mine[x, y]) _state[x, y] = Cell.Flag;
    }
}
