<?php
declare(strict_types=1);
// Serverstatus-Verlauf (STATS vom Kontodienst) und Download-Zahlen (GitHub Releases).

/** HTTPS-GET mit curl (falls vorhanden), sonst über PHP-Streams. Ergebnis: [Antwort oder null, Fehlertext]. */
function http_get(string $url, array $headers = []): array
{
    $headers[] = 'User-Agent: RoE-Support/' . APP_VERSION;
    if (function_exists('curl_init')) {
        $c = curl_init($url);
        curl_setopt_array($c, [CURLOPT_RETURNTRANSFER => true, CURLOPT_TIMEOUT => 10, CURLOPT_CONNECTTIMEOUT => 5,
            CURLOPT_HTTPHEADER => array_values($headers), CURLOPT_FOLLOWLOCATION => false]);
        $body = curl_exec($c);
        $code = (int)curl_getinfo($c, CURLINFO_HTTP_CODE);
        $err = curl_error($c);
        curl_close($c);
        if ($body === false) return [null, "curl: $err"];
        return [$body, $code >= 400 ? "HTTP $code" : ''];
    }
    $ctx = stream_context_create(['http' => ['header' => implode("\r\n", $headers) . "\r\n", 'timeout' => 10, 'ignore_errors' => true]]);
    $body = @file_get_contents($url, false, $ctx);
    return $body === false ? [null, 'Abruf nicht möglich (allow_url_fopen?)'] : [$body, ''];
}

/** Eine Zeile vom Kontodienst holen (TLS, Zertifikat per SHA-256 festgenagelt wie im Launcher). */
function game_server_command(string $command, ?string &$error = null): ?string
{
    $host = (string)cfg('game_server');
    $port = (int)cfg('game_server_port');
    $ctx = stream_context_create(['ssl' => [
        'verify_peer' => false, 'verify_peer_name' => false, 'allow_self_signed' => true,
        'capture_peer_cert' => true, 'peer_name' => 'roe-os.de', 'SNI_enabled' => true,
        'crypto_method' => STREAM_CRYPTO_METHOD_TLSv1_2_CLIENT,
    ]]);
    $s = @stream_socket_client("tls://$host:$port", $errno, $errstr, 4, STREAM_CLIENT_CONNECT, $ctx);
    if (!$s) { $error = "Verbindung zu $host:$port fehlgeschlagen: $errstr ($errno)"; return null; }
    stream_set_timeout($s, 6);
    $params = stream_context_get_params($s);
    $cert = $params['options']['ssl']['peer_certificate'] ?? null;
    if (!$cert || !openssl_x509_export($cert, $pem)) { fclose($s); $error = 'Kein Zertifikat erhalten.'; return null; }
    $der = base64_decode(preg_replace('/-----[^-]+-----|\s+/', '', $pem));
    $pin = hash('sha256', $der);
    $known = strtolower((string)(cfg('game_server_pin') ?: setting('game_server_pin')));
    if ($known === '') setting('game_server_pin', $pin);
    elseif (!hash_equals($known, $pin)) { fclose($s); $error = 'Serverzertifikat weicht vom gespeicherten ab (Pin).'; return null; }
    fwrite($s, $command . "\n");
    $line = fgets($s, 65536);
    fclose($s);
    if ($line === false) { $error = 'Keine Antwort.'; return null; }
    return rtrim($line, "\r\n");
}

/** STATS: je Region "zone,label,online,suchend,matches,name[,state[,modi]]". */
function parse_stats(?string $reply): array
{
    $out = [];
    if ($reply === null || !str_starts_with($reply . ' ', 'OK ')) return $out;
    foreach (array_slice(preg_split('/\s+/', trim($reply)), 1) as $word) {
        $f = explode(',', $word);
        if (count($f) < 6 || !ctype_digit($f[0]) || !preg_match('/^[a-z]{1,12}$/', $f[1])) continue;
        foreach ([2, 3, 4] as $i) if (!ctype_digit($f[$i])) continue 2;
        $name = trim(preg_replace('/\s+SERVER$/', '', mb_substr(preg_replace('/\p{C}/u', '', rawurldecode($f[5])) ?? '', 0, 40)) ?? '');
        if ($name === '') $name = 'Zone ' . $f[0];
        $out[] = ['region' => $name . ' (' . strtoupper($f[1]) . ')', 'online' => (int)$f[2], 'searching' => (int)$f[3],
            'matches' => (int)$f[4], 'down' => ($f[6] ?? '') === 'down'];
    }
    return $out;
}

function collect_sample(?string &$error = null): bool
{
    return store_sample(game_server_command('STATS', $error), $error);
}

/** STATS-Antwort speichern (direkt gemessen oder von der GitHub Action geliefert). */
function store_sample(?string $reply, ?string &$error = null): bool
{
    $regions = parse_stats($reply);
    if (!$regions) { $error ??= 'Leere STATS-Antwort.'; setting('last_sample_error', $error . ' (' . local_time(now(), 'd.m.Y H:i') . ')'); return false; }
    $ts = now();
    $st = db()->prepare('INSERT INTO {pre}samples (ts, region, online, searching, matches) VALUES (?, ?, ?, ?, ?)');
    foreach ($regions as $r) $st->execute([$ts, $r['region'], $r['online'], $r['searching'], $r['matches']]);
    setting('last_sample', $ts);
    setting('last_sample_error', '');
    return true;
}

function ingest_enabled(): bool
{
    $k = (string)(cfg('ingest_key') ?? '');
    return strlen($k) >= 24 && !str_contains($k, 'BITTE');
}

function maybe_collect(): void
{
    try {
        $every = max(5, (int)(cfg('sample_minutes') ?? 10)) * 60;
        $last = setting('last_sample_try');
        if ($last !== null && strtotime($last . ' UTC') > time() - $every) return;
        setting('last_sample_try', now());
        // Kommen die Zahlen per GitHub Action (api/ingest.php), hier nicht selbst verbinden (spart Wartezeit bei gesperrtem Port)
        if (!ingest_enabled()) collect_sample();
        if (random_int(1, 20) === 1) housekeeping();
    } catch (Throwable $ex) { /* Statistik darf keine Seite stören */ }
}

/** GitHub: Downloads je Release (ZIP), stündlich zwischengespeichert, täglich ein Schnappschuss. */
function github_downloads(bool $force = false): array
{
    $cached = setting('gh_cache');
    $at = (int)(setting('gh_cache_at') ?? 0);
    if (!$force && $cached && $at > time() - 3600) return json_decode($cached, true) ?: [];
    // Zahlen kommen per GitHub Action: nicht selbst bei GitHub abfragen (geteilte Hoster-Adressen werden dort gesperrt)
    if (ingest_enabled()) return $cached ? (json_decode($cached, true) ?: []) : [];
    $url = 'https://api.github.com/repos/' . cfg('github_repo') . '/releases?per_page=100';
    [$json, $err] = http_get($url, ['Accept: application/vnd.github+json'] + (cfg('github_token') ? [1 => 'Authorization: Bearer ' . cfg('github_token')] : []));
    $data = $json !== null ? json_decode($json, true) : null;
    if (!is_array($data) || !array_is_list($data)) {
        setting('gh_error', ($err ?: (is_array($data) ? (string)($data['message'] ?? 'unerwartete Antwort') : 'keine Antwort')) . ' (' . local_time(now()) . ')');
        return $cached ? (json_decode($cached, true) ?: []) : [];
    }
    setting('gh_error', '');
    return store_downloads(array_map(fn($rel) => [
        'tag' => (string)$rel['tag_name'], 'date' => substr((string)($rel['published_at'] ?? ''), 0, 10), 'pre' => !empty($rel['prerelease']),
        'draft' => !empty($rel['draft']),
        'count' => array_sum(array_map(fn($a) => str_ends_with((string)$a['name'], '.zip') ? (int)$a['download_count'] : 0, $rel['assets'] ?? [])),
    ], $data));
}

/** Download-Zahlen speichern (aus der GitHub-API oder von der GitHub Action über api/ingest.php). */
function store_downloads(array $releases): array
{
    $data = $releases;
    $rows = [];
    foreach ($data as $rel) {
        if (!empty($rel['draft']) || !preg_match('/^[A-Za-z0-9._-]{1,32}$/', (string)($rel['tag'] ?? ''))) continue;
        $rows[] = ['tag' => (string)$rel['tag'], 'date' => preg_match('/^\d{4}-\d{2}-\d{2}$/', (string)($rel['date'] ?? '')) ? $rel['date'] : '',
            'pre' => !empty($rel['pre']), 'count' => max(0, (int)($rel['count'] ?? 0))];
        if (count($rows) >= 200) break;
    }
    setting('gh_cache', json_encode($rows));
    setting('gh_cache_at', (string)time());
    $day = gmdate('Y-m-d');
    $sql = is_sqlite()
        ? 'INSERT INTO {pre}downloads (day, tag, count) VALUES (?, ?, ?) ON CONFLICT(day, tag) DO UPDATE SET count = excluded.count'
        : 'INSERT INTO {pre}downloads (day, tag, count) VALUES (?, ?, ?) ON DUPLICATE KEY UPDATE count = VALUES(count)';
    $st = db()->prepare($sql);
    foreach ($rows as $r) $st->execute([$day, $r['tag'], $r['count']]);
    return $rows;
}

/**
 * Einfaches Liniendiagramm als SVG (ohne JavaScript, CSP-tauglich).
 * $series: [name => [[timestamp, value], ...]], $colors: [name => '#hex'].
 */
function svg_chart(array $series, array $colors, int $from, int $to, int $w = 900, int $h = 260): string
{
    $padL = 40; $padR = 12; $padT = 12; $padB = 26;
    $max = 1;
    foreach ($series as $pts) foreach ($pts as $p) $max = max($max, $p[1]);
    $max = (int)ceil($max * 1.1);
    $x = fn($t) => $padL + ($w - $padL - $padR) * (($t - $from) / max(1, $to - $from));
    $y = fn($v) => $padT + ($h - $padT - $padB) * (1 - $v / $max);
    $svg = "<svg class=\"chart\" viewBox=\"0 0 $w $h\" role=\"img\" aria-label=\"Spieler online\">";
    for ($i = 0; $i <= 4; $i++) {
        $v = (int)round($max * $i / 4); $yy = round($y($v), 1);
        $svg .= "<line x1=\"$padL\" x2=\"" . ($w - $padR) . "\" y1=\"$yy\" y2=\"$yy\" stroke=\"#243344\" stroke-width=\"1\"/>";
        $svg .= "<text x=\"" . ($padL - 6) . "\" y=\"" . ($yy + 4) . "\" text-anchor=\"end\">$v</text>";
    }
    $span = $to - $from;
    $step = $span > 3 * 86400 ? 86400 : ($span > 86400 ? 6 * 3600 : 3 * 3600);
    $tz = new DateTimeZone('Europe/Berlin');
    for ($t = (int)(ceil($from / $step) * $step); $t <= $to; $t += $step) {
        $xx = round($x($t), 1);
        $lbl = (new DateTime('@' . $t))->setTimezone($tz)->format($step >= 86400 ? 'd.m.' : 'H:i');
        $svg .= "<text x=\"$xx\" y=\"" . ($h - 8) . "\" text-anchor=\"middle\">$lbl</text>";
    }
    foreach ($series as $name => $pts) {
        if (count($pts) < 2) continue;
        $d = '';
        foreach ($pts as $i => $p) $d .= ($i ? 'L' : 'M') . round($x($p[0]), 1) . ',' . round($y($p[1]), 1);
        $c = $colors[$name] ?? '#ff9900';
        $svg .= "<path d=\"$d\" fill=\"none\" stroke=\"$c\" stroke-width=\"2\" stroke-linejoin=\"round\"/>";
    }
    return $svg . '</svg>';
}
