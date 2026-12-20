using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Discord-Status („Spielt Ring of Elysium …“) über die lokale Schnittstelle des Discord-Programms (Named Pipe
/// \\.\pipe\discord-ipc-N). Es geht nichts ins Internet: Der Launcher spricht nur mit dem Discord auf diesem PC,
/// Discord zeigt den Status dann den eigenen Freunden. Ohne App-ID (launcher.json) oder ohne laufendes Discord: nichts.
/// </summary>
public sealed class DiscordPresence : IDisposable
{
    private readonly string _appId;
    private NamedPipeClientStream? _pipe;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private DateTime _retryAt = DateTime.MinValue;
    private object? _last;

    public DiscordPresence(string appId) => _appId = appId;

    public static bool ValidId(string? id) => id != null && System.Text.RegularExpressions.Regex.IsMatch(id, "^[0-9]{15,22}$");

    /// <summary>Status setzen (null = löschen). Fehler werden still protokolliert; neuer Versuch frühestens nach 60 s.</summary>
    public async Task SetAsync(string? details, string? state, DateTimeOffset? start, IReadOnlyList<(string Label, string Url)> buttons)
    {
        if (!ValidId(_appId) || UiTestMode.Active) return;
        object? activity = details == null ? null : new Dictionary<string, object?>
        {
            ["details"] = Cut(details), ["state"] = state == null ? null : Cut(state),
            ["timestamps"] = start == null ? null : new { start = start.Value.ToUnixTimeSeconds() },
            ["assets"] = new { large_image = "logo", large_text = "RoE Community Launcher" },
            ["buttons"] = buttons.Count == 0 ? null : buttons.Take(2).Select(b => new { label = Cut(b.Label, 32), url = b.Url }).ToArray()
        }.Where(kv => kv.Value != null).ToDictionary(kv => kv.Key, kv => kv.Value);
        _last = activity;
        await _lock.WaitAsync();
        try
        {
            if (_pipe == null)
            {
                if (activity == null || DateTime.UtcNow < _retryAt) return;
                if (!await ConnectAsync()) { _retryAt = DateTime.UtcNow.AddSeconds(60); return; }
            }
            await SendAsync(1, new
            {
                cmd = "SET_ACTIVITY", nonce = Guid.NewGuid().ToString(),
                args = new { pid = Environment.ProcessId, activity }
            });
            await ReadAsync();
        }
        catch (Exception ex)
        {
            Log.Write("discord: " + ex.Message);
            Close();
            _retryAt = DateTime.UtcNow.AddSeconds(60);
        }
        finally { _lock.Release(); }
    }

    /// <summary>Nach einem Fehlschlag (Discord war zu) den letzten Status erneut versuchen.</summary>
    public Task RetryAsync() => _pipe == null && _last != null && DateTime.UtcNow >= _retryAt ? ResendLastAsync() : Task.CompletedTask;

    private async Task ResendLastAsync()
    {
        if (_last is not Dictionary<string, object?> a) return;
        await _lock.WaitAsync();
        try
        {
            if (_pipe == null && !await ConnectAsync()) { _retryAt = DateTime.UtcNow.AddSeconds(60); return; }
            await SendAsync(1, new { cmd = "SET_ACTIVITY", nonce = Guid.NewGuid().ToString(), args = new { pid = Environment.ProcessId, activity = a } });
            await ReadAsync();
        }
        catch (Exception ex) { Log.Write("discord: " + ex.Message); Close(); _retryAt = DateTime.UtcNow.AddSeconds(60); }
        finally { _lock.Release(); }
    }

    private static string Cut(string s, int max = 120) => s.Length <= max ? s : s[..max];

    private async Task<bool> ConnectAsync()
    {
        for (int i = 0; i < 10; i++)
        {
            var p = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
                await p.ConnectAsync(cts.Token);
                _pipe = p;
                await SendAsync(0, new { v = 1, client_id = _appId });
                await ReadAsync();   // READY
                ActivityLog.Sys("Discord: local status connection (discord-ipc-" + i + ")");
                return true;
            }
            catch { p.Dispose(); _pipe = null; }
        }
        return false;
    }

    private async Task SendAsync(int op, object payload)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(payload);
        var frame = new byte[8 + body.Length];
        BitConverter.GetBytes(op).CopyTo(frame, 0);
        BitConverter.GetBytes(body.Length).CopyTo(frame, 4);
        body.CopyTo(frame, 8);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await _pipe!.WriteAsync(frame, cts.Token);
        await _pipe.FlushAsync(cts.Token);
    }

    private async Task ReadAsync()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var head = new byte[8];
        await _pipe!.ReadExactlyAsync(head, cts.Token);
        var op = BitConverter.ToInt32(head, 0);
        var len = BitConverter.ToInt32(head, 4);
        if (len < 0 || len > 64 * 1024) throw new InvalidOperationException("bad frame");
        var body = new byte[len];
        await _pipe.ReadExactlyAsync(body, cts.Token);
        if (op == 2) throw new InvalidOperationException("closed: " + Encoding.UTF8.GetString(body));
    }

    private void Close() { try { _pipe?.Dispose(); } catch { } _pipe = null; }

    public void Dispose() => Close();
}
