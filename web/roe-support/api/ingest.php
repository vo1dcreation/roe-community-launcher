<?php
declare(strict_types=1);
const NO_SESSION = true;
// Zulieferung von außen (GitHub Action): Serverstatus (STATS-Antwort) und Download-Zahlen.
// Schutz: Bearer-Schlüssel aus config.php (ingest_key); Daten werden wie bei eigener Messung geprüft.
require dirname(__DIR__) . '/lib/bootstrap.php';
require dirname(__DIR__) . '/lib/stats.php';

header('Content-Type: application/json; charset=utf-8');
header('Cache-Control: no-store');

function done(int $status, array $data): never
{
    http_response_code($status);
    echo json_encode($data, JSON_UNESCAPED_SLASHES);
    exit;
}

if ($_SERVER['REQUEST_METHOD'] !== 'POST') done(405, ['ok' => false]);
if (!ingest_enabled()) done(404, ['ok' => false, 'error' => 'disabled']);
$auth = (string)($_SERVER['HTTP_AUTHORIZATION'] ?? $_SERVER['REDIRECT_HTTP_AUTHORIZATION'] ?? $_SERVER['HTTP_X_INGEST_KEY'] ?? '');
$key = preg_replace('/^Bearer\s+/i', '', $auth);
if (!hash_equals((string)cfg('ingest_key'), $key)) { usleep(300000); done(403, ['ok' => false]); }
if ((int)($_SERVER['CONTENT_LENGTH'] ?? 0) > 256 * 1024) done(413, ['ok' => false]);

$in = json_decode((string)file_get_contents('php://input', false, null, 0, 256 * 1024), true);
if (!is_array($in)) done(400, ['ok' => false, 'error' => 'json']);

$result = ['ok' => true];
if (isset($in['stats']) && is_string($in['stats'])) {
    // höchstens eine Messung je 5 Minuten (doppelte Läufe der Action ignorieren)
    $last = setting('last_sample');
    if ($last === null || strtotime($last . ' UTC') < time() - 300) {
        $err = null;
        $result['stats'] = store_sample(mb_substr($in['stats'], 0, 64 * 1024), $err) ? 'stored' : 'invalid';
    } else $result['stats'] = 'skipped';
} elseif (isset($in['stats_error']) && is_string($in['stats_error'])) {
    setting('last_sample_error', 'GitHub Action: ' . clean_text($in['stats_error'], 300) . ' (' . local_time(now(), 'd.m.Y H:i') . ')');
}
if (isset($in['downloads']) && is_array($in['downloads'])) {
    $result['downloads'] = count(store_downloads($in['downloads']));
    setting('gh_error', '');
}
setting('last_ingest', now());
if (random_int(1, 10) === 1) housekeeping();
done(200, $result);
