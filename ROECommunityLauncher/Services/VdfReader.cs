using System.Text;

namespace ROECommunityLauncher.Services;

/// <summary>Minimaler Parser fuer Valves Textformat (libraryfolders.vdf, appmanifest_*.acf).</summary>
public sealed class VdfNode
{
    public Dictionary<string, VdfNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? Value { get; set; }
    public VdfNode? this[string key] => Children.TryGetValue(key, out var n) ? n : null;
}

public static class VdfReader
{
    private enum Kind { Eof, Text, Open, Close }

    public static VdfNode Parse(string text)
    {
        int pos = 0;
        var root = new VdfNode();
        ParseBlock(text, ref pos, root);
        return root;
    }

    private static void ParseBlock(string t, ref int pos, VdfNode node)
    {
        while (true)
        {
            var (kind, key) = Next(t, ref pos);
            if (kind is Kind.Eof or Kind.Close) return;
            if (kind != Kind.Text) continue;

            var (k2, val) = Next(t, ref pos);
            if (k2 == Kind.Open)
            {
                var child = new VdfNode();
                ParseBlock(t, ref pos, child);
                node.Children[key] = child;
            }
            else if (k2 == Kind.Text)
            {
                node.Children[key] = new VdfNode { Value = val };
            }
            else return;
        }
    }

    private static (Kind, string) Next(string t, ref int i)
    {
        while (i < t.Length)
        {
            char c = t[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < t.Length && t[i + 1] == '/')
            {
                while (i < t.Length && t[i] != '\n') i++;
                continue;
            }
            break;
        }
        if (i >= t.Length) return (Kind.Eof, "");
        if (t[i] == '{') { i++; return (Kind.Open, ""); }
        if (t[i] == '}') { i++; return (Kind.Close, ""); }
        if (t[i] == '"')
        {
            i++;
            var sb = new StringBuilder();
            while (i < t.Length && t[i] != '"')
            {
                if (t[i] == '\\' && i + 1 < t.Length)
                {
                    i++;
                    sb.Append(t[i] switch { 'n' => '\n', 't' => '\t', _ => t[i] });
                }
                else sb.Append(t[i]);
                i++;
            }
            i++; // schliessendes Anfuehrungszeichen
            return (Kind.Text, sb.ToString());
        }
        // unquoted token
        int start = i;
        while (i < t.Length && !char.IsWhiteSpace(t[i]) && t[i] != '{' && t[i] != '}') i++;
        return (Kind.Text, t[start..i]);
    }
}
