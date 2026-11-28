<?php
declare(strict_types=1);
const NO_SESSION = true;
// Schnittstelle für den Launcher: „Problem melden“. Nimmt JSON entgegen, legt ein Ticket an, antwortet mit Nummer und Code.
require dirname(__DIR__) . '/lib/bootstrap.php';
require dirname(__DIR__) . '/lib/i18n.php';

header('Content-Type: application/json; charset=utf-8');
header('Cache-Control: no-store');

function reply(int $status, array $data): never
{
    http_response_code($status);
    echo json_encode($data, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
    exit;
}

if ($_SERVER['REQUEST_METHOD'] !== 'POST') reply(405, ['ok' => false, 'error' => 'method']);
$version = (string)($_SERVER['HTTP_X_ROE_LAUNCHER'] ?? '');
if (!preg_match('/^\d+\.\d+\.\d+$/', $version)) reply(400, ['ok' => false, 'error' => 'client']);
if ((int)($_SERVER['CONTENT_LENGTH'] ?? 0) > MAX_LOG * 2 + 64 * 1024) reply(413, ['ok' => false, 'error' => 'size']);

$raw = file_get_contents('php://input', false, null, 0, MAX_LOG * 2 + 64 * 1024);
$in = json_decode((string)$raw, true);
if (!is_array($in)) reply(400, ['ok' => false, 'error' => 'json']);

$lang = isset(LANGS[$in['lang'] ?? '']) ? $in['lang'] : 'en';
$category = in_array($in['category'] ?? '', CATEGORIES, true) ? $in['category'] : 'other';
$description = clean_text($in['description'] ?? '', MAX_DESC);
$contact = clean_text($in['contact'] ?? '', MAX_CONTACT);
$notify = !empty($in['notify']) && filter_var($contact, FILTER_VALIDATE_EMAIL);
if (mb_strlen($description) < 10) reply(422, ['ok' => false, 'error' => 'description']);
if (empty($in['consent'])) reply(422, ['ok' => false, 'error' => 'consent']);
if (rate_limited('report', 5, 3600)) reply(429, ['ok' => false, 'error' => 'limit']);

[$public, $code] = create_ticket([
    'source' => 'launcher', 'lang' => $lang, 'category' => $category, 'description' => $description,
    'contact' => $contact, 'notify' => $notify, 'launcher_version' => $version,
    'system_info' => clean_text($in['system'] ?? '', 4000),
    'diagnostics' => redact(clean_text($in['diagnostics'] ?? '', 64 * 1024)),
    'log' => redact(clean_text($in['log'] ?? '', MAX_LOG)),
]);

reply(200, ['ok' => true, 'ticket' => $public, 'code' => $code,
    'status_url' => rtrim((string)cfg('base_url'), '/') . '/status.php?lang=' . rawurlencode($lang) . '&t=' . rawurlencode($public)]);
