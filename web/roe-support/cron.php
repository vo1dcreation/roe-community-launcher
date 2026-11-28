<?php
declare(strict_types=1);
const NO_SESSION = true;
// Regelmäßiger Aufruf (Strato-Cronjob oder externer Dienst): cron.php?key=<cron_key>
// Misst den Serverstatus, aktualisiert die Download-Zahlen und räumt alte Tickets auf.
require __DIR__ . '/lib/bootstrap.php';
require __DIR__ . '/lib/stats.php';

header('Content-Type: text/plain; charset=utf-8');
$key = (string)($_GET['key'] ?? ($argv[1] ?? ''));
$expected = (string)cfg('cron_key');
if ($expected === '' || str_contains($expected, 'BITTE') || !hash_equals($expected, $key)) { http_response_code(403); exit("forbidden\n"); }

$err = null;
echo collect_sample($err) ? "stats ok\n" : "stats error: $err\n";
echo 'downloads: ' . count(github_downloads(true)) . " releases\n";
housekeeping();
echo "housekeeping ok\n";
