<?php
declare(strict_types=1);
const NO_SESSION = true;
// Für den Launcher: aktuelle Twitch-Livestreams von Ring of Elysium (höchste Zuschauerzahl zuerst).
require dirname(__DIR__) . '/lib/bootstrap.php';
require dirname(__DIR__) . '/lib/stats.php';
require dirname(__DIR__) . '/lib/twitch.php';

header('Content-Type: application/json; charset=utf-8');
header('Cache-Control: public, max-age=60');

if (!twitch_enabled()) { echo json_encode(['configured' => false, 'streams' => []]); exit; }

$data = twitch_streams();
if (random_int(1, 50) === 1) twitch_cleanup();

$streams = array_map(fn($s) => [
    'login' => $s['login'], 'name' => $s['name'], 'title' => $s['title'], 'viewers' => $s['viewers'],
    'lang' => $s['lang'], 'started' => $s['started'], 'thumb' => $s['thumb'],
], $data['streams'] ?? []);

echo json_encode(['configured' => true, 'updated' => $data['updated'] ?? null, 'streams' => $streams],
    JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
