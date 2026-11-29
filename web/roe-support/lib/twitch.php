<?php
declare(strict_types=1);
// Twitch: Livestreams der Kategorie „Ring of Elysium“ für den Launcher.
// Der geheime Twitch-Schlüssel bleibt auf dem Webspace; Vorschaubilder werden hier zwischengespeichert,
// damit Spieler sich nicht selbst mit Twitch verbinden.

const TWITCH_CACHE_SECONDS = 150;           // so oft wird Twitch höchstens gefragt
const TWITCH_THUMB_W = 440, TWITCH_THUMB_H = 248;

function twitch_enabled(): bool
{
    return (string)cfg('twitch_client_id') !== '' && (string)cfg('twitch_client_secret') !== '';
}

function http_post_form(string $url, array $fields): array
{
    $body = http_build_query($fields);
    if (function_exists('curl_init')) {
        $c = curl_init($url);
        curl_setopt_array($c, [CURLOPT_POST => true, CURLOPT_POSTFIELDS => $body, CURLOPT_RETURNTRANSFER => true,
            CURLOPT_TIMEOUT => 10, CURLOPT_CONNECTTIMEOUT => 5, CURLOPT_HTTPHEADER => ['Content-Type: application/x-www-form-urlencoded']]);
        $res = curl_exec($c);
        $code = (int)curl_getinfo($c, CURLINFO_HTTP_CODE);
        $err = curl_error($c);
        curl_close($c);
        if ($res === false) return [null, "curl: $err"];
        return [$res, $code >= 400 ? "HTTP $code" : ''];
    }
    $ctx = stream_context_create(['http' => ['method' => 'POST', 'header' => "Content-Type: application/x-www-form-urlencoded\r\n", 'content' => $body, 'timeout' => 10, 'ignore_errors' => true]]);
    $res = @file_get_contents($url, false, $ctx);
    return $res === false ? [null, 'Abruf nicht möglich'] : [$res, ''];
}

/** App-Zugangstoken (Client Credentials), gespeichert bis kurz vor Ablauf. */
function twitch_token(bool $renew = false): ?string
{
    $tok = setting('twitch_token');
    $exp = (int)(setting('twitch_token_exp') ?? 0);
    if (!$renew && $tok && $exp > time() + 300) return $tok;
    [$res, $err] = http_post_form('https://id.twitch.tv/oauth2/token', [
        'client_id' => cfg('twitch_client_id'), 'client_secret' => cfg('twitch_client_secret'), 'grant_type' => 'client_credentials']);
    $j = $res ? json_decode($res, true) : null;
    if (!is_array($j) || empty($j['access_token'])) { setting('twitch_error', 'Token: ' . ($err ?: (string)($j['message'] ?? 'keine Antwort'))); return null; }
    setting('twitch_token', (string)$j['access_token']);
    setting('twitch_token_exp', (string)(time() + (int)($j['expires_in'] ?? 3600)));
    return (string)$j['access_token'];
}

function twitch_get(string $path): ?array
{
    for ($try = 0; $try < 2; $try++) {
        $tok = twitch_token($try > 0);
        if (!$tok) return null;
        [$res, $err] = http_get('https://api.twitch.tv/helix/' . $path, ['Client-Id: ' . cfg('twitch_client_id'), 'Authorization: Bearer ' . $tok]);
        if ($err === 'HTTP 401') continue;            // Token abgelaufen → einmal erneuern
        $j = $res ? json_decode($res, true) : null;
        if (!is_array($j) || !isset($j['data'])) { setting('twitch_error', "$path: " . ($err ?: 'unerwartete Antwort')); return null; }
        return $j;
    }
    return null;
}

/** Kategorie-ID von Twitch (über den Namen, einmal gespeichert). */
function twitch_game_id(): ?string
{
    $id = setting('twitch_game_id');
    if ($id) return $id;
    $j = twitch_get('games?name=' . rawurlencode((string)(cfg('twitch_game_name') ?: 'Ring of Elysium')));
    $id = (string)($j['data'][0]['id'] ?? '');
    if (!preg_match('/^\d{1,12}$/', $id)) { setting('twitch_error', 'Kategorie nicht gefunden'); return null; }
    setting('twitch_game_id', $id);
    return $id;
}

/** Livestreams (zwischengespeichert). Ergebnis: ['updated' => UTC, 'streams' => [...]] – nach Zuschauern absteigend. */
function twitch_streams(): array
{
    $cached = setting('twitch_cache');
    $at = (int)(setting('twitch_cache_at') ?? 0);
    if ($cached && $at > time() - TWITCH_CACHE_SECONDS) return json_decode($cached, true) ?: ['updated' => null, 'streams' => []];
    // gegen gleichzeitige Abrufe: Zeitstempel sofort setzen
    setting('twitch_cache_at', (string)time());

    $out = $cached ? (json_decode($cached, true) ?: ['streams' => []]) : ['streams' => []];
    $game = twitch_game_id();
    $j = $game ? twitch_get('streams?first=100&type=live&game_id=' . $game) : null;
    if ($j !== null) {
        $streams = [];
        foreach ($j['data'] as $s) {
            $login = strtolower((string)($s['user_login'] ?? ''));
            if (!preg_match('/^[a-z0-9_]{2,25}$/', $login)) continue;
            $streams[] = [
                'login' => $login,
                'name' => mb_substr(clean_text((string)($s['user_name'] ?? $login), 40), 0, 40),
                'title' => clean_text((string)($s['title'] ?? ''), 140),
                'viewers' => max(0, (int)($s['viewer_count'] ?? 0)),
                'lang' => preg_match('/^[a-z]{2}(-[a-z]{2})?$/i', (string)($s['language'] ?? '')) ? strtolower($s['language']) : '',
                'started' => preg_match('/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$/', (string)($s['started_at'] ?? '')) ? $s['started_at'] : '',
                'thumb_src' => (string)($s['thumbnail_url'] ?? ''),
            ];
        }
        usort($streams, fn($a, $b) => $b['viewers'] <=> $a['viewers']);
        foreach ($streams as &$s) { $s['thumb'] = twitch_thumb($s['login'], $s['thumb_src']); unset($s['thumb_src']); }
        unset($s);
        $out = ['updated' => gmdate('Y-m-d\TH:i:s\Z'), 'streams' => $streams];
        setting('twitch_cache', json_encode($out, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES));
        setting('twitch_error', '');
    }
    return $out;
}

/** Vorschaubild von Twitch holen und als cache/twitch/<login>.jpg ablegen. Rückgabe: relativer Pfad mit Zeitstempel oder ''. */
function twitch_thumb(string $login, string $template): string
{
    $dir = dirname(__DIR__) . '/cache/twitch';
    if (!is_dir($dir)) @mkdir($dir, 0755, true);
    $file = "$dir/$login.jpg";
    $fresh = is_file($file) && filemtime($file) > time() - 240;
    if (!$fresh && preg_match('#^https://static-cdn\.jtvnw\.net/[A-Za-z0-9_./{}-]+$#', $template)) {
        $url = str_replace(['{width}', '{height}'], [(string)TWITCH_THUMB_W, (string)TWITCH_THUMB_H], $template);
        [$img, $err] = http_get($url);
        if ($img !== null && $err === '' && strlen($img) < 1024 * 1024 && str_starts_with($img, "\xFF\xD8\xFF")) {
            @file_put_contents("$file.tmp", $img);
            @rename("$file.tmp", $file);
        }
    }
    return is_file($file) ? 'cache/twitch/' . $login . '.jpg?v=' . filemtime($file) : '';
}

/** Alte Vorschaubilder löschen (Streams, die seit einem Tag nicht mehr live sind). */
function twitch_cleanup(): void
{
    foreach (glob(dirname(__DIR__) . '/cache/twitch/*.jpg') ?: [] as $f)
        if (filemtime($f) < time() - 86400) @unlink($f);
}
