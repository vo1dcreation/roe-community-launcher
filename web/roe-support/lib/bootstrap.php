<?php
declare(strict_types=1);
// Gemeinsame Grundlage aller Seiten: Konfiguration, Datenbank, Sitzung, Hilfsfunktionen.

const APP_VERSION = '1.0';
const CATEGORIES = ['start', 'connection', 'voice', 'launcher', 'account', 'other'];
const STATUSES = ['new', 'open', 'answered', 'closed'];
const MAX_DESC = 4000;
const MAX_LOG = 512 * 1024;      // Protokoll aus dem Launcher bzw. Upload
const MAX_CONTACT = 120;

error_reporting(E_ALL);
ini_set('display_errors', '0');
// Ausgabe puffern: Cookies (Sitzung, Sprache) lassen sich dann auch setzen, nachdem die Seite begonnen hat.
ob_start();

function cfg(?string $key = null)
{
    static $c = null;
    if ($c === null) {
        $file = dirname(__DIR__) . '/config.php';
        if (!is_file($file)) {
            http_response_code(500);
            exit('config.php fehlt. Bitte config.sample.php kopieren und anpassen.');
        }
        $c = require $file;
    }
    return $key === null ? $c : ($c[$key] ?? null);
}

/**
 * Datenbank. Alle Tabellennamen tragen das Präfix aus config.php (db_prefix, z. B. "roe_"),
 * damit die Tabellen neben anderen Anwendungen (z. B. WordPress mit "wp_") in derselben Datenbank liegen können.
 * In SQL steht dafür {pre}, z. B. "SELECT * FROM {pre}tickets".
 */
final class Db extends PDO
{
    public function __construct(string $dsn, ?string $user, ?string $pass, array $options, private string $prefix)
    {
        parent::__construct($dsn, $user, $pass, $options);
    }

    private function sql(string $q): string { return str_replace('{pre}', $this->prefix, $q); }

    public function prepare(string $query, array $options = []): PDOStatement|false { return parent::prepare($this->sql($query), $options); }

    public function query(string $query, ?int $fetchMode = null, mixed ...$fetchModeArgs): PDOStatement|false
    {
        return $fetchMode === null ? parent::query($this->sql($query)) : parent::query($this->sql($query), $fetchMode, ...$fetchModeArgs);
    }

    public function exec(string $statement): int|false { return parent::exec($this->sql($statement)); }
}

function db_prefix(): string
{
    $p = (string)(cfg('db_prefix') ?? 'roe_');
    if (!preg_match('/^[A-Za-z0-9_]{0,20}$/', $p)) { http_response_code(500); exit('db_prefix in config.php: nur Buchstaben, Ziffern und _ (max. 20 Zeichen).'); }
    return $p;
}

function db(): Db
{
    static $pdo = null;
    if ($pdo === null) {
        $pdo = new Db(cfg('db_dsn'), cfg('db_user'), cfg('db_pass'), [
            PDO::ATTR_ERRMODE => PDO::ERRMODE_EXCEPTION,
            PDO::ATTR_DEFAULT_FETCH_MODE => PDO::FETCH_ASSOC,
            PDO::ATTR_EMULATE_PREPARES => false,
        ], db_prefix());
        if (str_starts_with(cfg('db_dsn'), 'sqlite:')) $pdo->exec('PRAGMA foreign_keys = ON');
    }
    return $pdo;
}

function is_sqlite(): bool { return str_starts_with((string)cfg('db_dsn'), 'sqlite:'); }

function e(?string $s): string { return htmlspecialchars((string)$s, ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8'); }

function now(): string { return gmdate('Y-m-d H:i:s'); }

/** Zeit (UTC aus der DB) in deutscher Zeit anzeigen. */
function local_time(?string $utc, string $fmt = 'd.m.Y H:i'): string
{
    if (!$utc) return '–';
    $d = new DateTime($utc, new DateTimeZone('UTC'));
    $d->setTimezone(new DateTimeZone('Europe/Berlin'));
    return $d->format($fmt);
}

function setting(string $key, ?string $value = null): ?string
{
    if ($value !== null) {
        $sql = is_sqlite()
            ? 'INSERT INTO {pre}settings (k, v) VALUES (?, ?) ON CONFLICT(k) DO UPDATE SET v = excluded.v'
            : 'INSERT INTO {pre}settings (k, v) VALUES (?, ?) ON DUPLICATE KEY UPDATE v = VALUES(v)';
        db()->prepare($sql)->execute([$key, $value]);
        return $value;
    }
    $st = db()->prepare('SELECT v FROM {pre}settings WHERE k = ?');
    $st->execute([$key]);
    $v = $st->fetchColumn();
    return $v === false ? null : (string)$v;
}

/** Prüfsumme statt Klartext (IP-Adressen, Zugangscodes). */
function keyed_hash(string $value): string { return hash_hmac('sha256', $value, (string)cfg('secret')); }

function client_ip(): string { return (string)($_SERVER['REMOTE_ADDR'] ?? '0.0.0.0'); }

/** Höchstens $max Ereignisse je $seconds und Absender (IP nur als Prüfsumme gespeichert). */
function rate_limited(string $bucket, int $max, int $seconds): bool
{
    $key = keyed_hash($bucket . '|' . client_ip());
    $since = gmdate('Y-m-d H:i:s', time() - $seconds);
    db()->prepare('DELETE FROM {pre}ratelimit WHERE created < ?')->execute([gmdate('Y-m-d H:i:s', time() - 86400)]);
    $st = db()->prepare('SELECT COUNT(*) FROM {pre}ratelimit WHERE k = ? AND created >= ?');
    $st->execute([$key, $since]);
    if ((int)$st->fetchColumn() >= $max) return true;
    db()->prepare('INSERT INTO {pre}ratelimit (k, created) VALUES (?, ?)')->execute([$key, now()]);
    return false;
}

function random_code(int $len, string $alphabet = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789'): string
{
    $out = '';
    for ($i = 0; $i < $len; $i++) $out .= $alphabet[random_int(0, strlen($alphabet) - 1)];
    return $out;
}

/** Text bereinigen: gültiges UTF-8, keine Steuerzeichen außer Zeilenumbruch/Tab, Länge begrenzt. */
function clean_text(?string $s, int $max): string
{
    $s = (string)$s;
    if (!mb_check_encoding($s, 'UTF-8')) $s = mb_convert_encoding($s, 'UTF-8', 'UTF-8');
    $s = preg_replace('/[^\P{C}\n\t]/u', '', str_replace("\r\n", "\n", $s)) ?? '';
    $s = trim($s);
    return mb_strlen($s) > $max ? mb_substr($s, 0, $max) . '…' : $s;
}

/** Zugangsschlüssel und Tokens aus Protokollen entfernen, falls doch welche enthalten sind. */
function redact(string $log): string
{
    $log = preg_replace('/\b[0-9a-f]{64}\b/i', '[entfernt]', $log) ?? $log;
    return preg_replace('/(token|key|password|passwort)\s*[=:]\s*\S+/i', '$1=[entfernt]', $log) ?? $log;
}

function create_ticket(array $t): array
{
    $public = 'RoE-' . random_code(6);
    $code = random_code(8);
    $st = db()->prepare('INSERT INTO {pre}tickets (public_id, code_hash, created, updated, status, source, lang, category, description,
        contact, notify, launcher_version, system_info, diagnostics, log, answer, note, ip_hash)
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)');
    $st->execute([$public, keyed_hash($code), now(), now(), 'new', $t['source'], $t['lang'], $t['category'], $t['description'],
        $t['contact'], $t['notify'] ? 1 : 0, $t['launcher_version'], $t['system_info'], $t['diagnostics'], $t['log'],
        '', '', keyed_hash(client_ip())]);
    notify_admin($public, $t);
    return [$public, $code];
}

function notify_admin(string $public, array $t): void
{
    $to = cfg('admin_email');
    if (!$to) return;
    $body = "Neues Ticket $public\n\nKategorie: {$t['category']}\nQuelle: {$t['source']}"
        . ($t['launcher_version'] ? " (Launcher {$t['launcher_version']})" : '')
        . "\nSprache: {$t['lang']}\n\n" . mb_substr($t['description'], 0, 600)
        . "\n\nÖffnen: " . cfg('base_url') . '/admin/ticket.php?id=' . rawurlencode($public) . "\n";
    send_mail($to, "[RoE Support] Neues Ticket $public", $body);
}

function send_mail(string $to, string $subject, string $body): bool
{
    if (!filter_var($to, FILTER_VALIDATE_EMAIL)) return false;
    $from = (string)cfg('mail_from');
    $headers = "From: RoE Community Launcher <$from>\r\nContent-Type: text/plain; charset=UTF-8\r\nContent-Transfer-Encoding: 8bit";
    $subject = '=?UTF-8?B?' . base64_encode($subject) . '?=';
    return @mail($to, $subject, $body, $headers, '-f' . $from);
}

/** Aufräumen: alte Tickets und Protokolle entfernen (läuft bei Cron und gelegentlich bei Seitenaufrufen). */
function housekeeping(): void
{
    $days = (int)(cfg('retention_days') ?? 90);
    $logDays = (int)(cfg('log_retention_days') ?? 30);
    db()->prepare("DELETE FROM {pre}tickets WHERE status = 'closed' AND updated < ?")->execute([gmdate('Y-m-d H:i:s', time() - $days * 86400)]);
    db()->prepare("UPDATE {pre}tickets SET log = '', diagnostics = '' WHERE created < ? AND log <> ''")->execute([gmdate('Y-m-d H:i:s', time() - $logDays * 86400)]);
    db()->prepare('DELETE FROM {pre}samples WHERE ts < ?')->execute([gmdate('Y-m-d H:i:s', time() - 400 * 86400)]);
}

// ---------- Sitzung, CSRF ----------
function start_session(): void
{
    if (session_status() === PHP_SESSION_ACTIVE) return;
    // Falls der Webhoster keinen beschreibbaren Sitzungsordner bereitstellt: eigener, gesperrter Ordner data/sessions
    $save = session_save_path();
    $dir = $save === '' ? sys_get_temp_dir() : substr($save, (int)strrpos(';' . $save, ';'));
    if (!is_dir($dir) || !is_writable($dir)) {
        $own = dirname(__DIR__) . '/data/sessions';
        if (!is_dir($own)) @mkdir($own, 0700, true);
        if (!is_file(dirname($own) . '/.htaccess')) @file_put_contents(dirname($own) . '/.htaccess', "Require all denied\n");
        if (is_dir($own) && is_writable($own)) session_save_path($own);
    }
    $https = (!empty($_SERVER['HTTPS']) && $_SERVER['HTTPS'] !== 'off') || ($_SERVER['HTTP_X_FORWARDED_PROTO'] ?? '') === 'https';
    session_name('roe_support');
    session_set_cookie_params(['lifetime' => 0, 'path' => '/', 'secure' => $https, 'httponly' => true, 'samesite' => 'Lax']);
    session_start();
}

function csrf_token(): string
{
    start_session();
    if (empty($_SESSION['csrf'])) $_SESSION['csrf'] = bin2hex(random_bytes(16));
    return $_SESSION['csrf'];
}

function csrf_field(): string { return '<input type="hidden" name="csrf" value="' . e(csrf_token()) . '">'; }

function csrf_check(): void
{
    start_session();
    if (!hash_equals($_SESSION['csrf'] ?? '', (string)($_POST['csrf'] ?? ''))) {
        http_response_code(400);
        exit('Sitzung abgelaufen. Bitte Seite neu laden.');
    }
}

function require_admin(): void
{
    start_session();
    if (empty($_SESSION['admin'])) { header('Location: index.php'); exit; }
    // Sitzung nach 8 Stunden ohne Aktivität beenden
    if (($_SESSION['seen'] ?? 0) < time() - 8 * 3600) { session_destroy(); header('Location: index.php'); exit; }
    $_SESSION['seen'] = time();
}

// Seiten mit Formularen: Sitzung gleich zu Beginn starten, bevor etwas ausgegeben wird (nicht für API und Cron).
if (!defined('NO_SESSION') && PHP_SAPI !== 'cli') start_session();
