<?php
declare(strict_types=1);
// Backend: Anmeldung und Ticketliste.
require dirname(__DIR__) . '/lib/bootstrap.php';
require dirname(__DIR__) . '/lib/layout.php';
require dirname(__DIR__) . '/lib/stats.php';

start_session();
$error = '';

if (empty($_SESSION['admin'])) {
    if ($_SERVER['REQUEST_METHOD'] === 'POST') {
        csrf_check();
        if (rate_limited('login', 8, 900)) $error = 'Zu viele Versuche. Bitte 15 Minuten warten.';
        else {
            $hash = setting('admin_hash');
            $ok = $hash && hash_equals((string)setting('admin_user'), (string)($_POST['user'] ?? ''))
                && password_verify((string)($_POST['pass'] ?? ''), $hash);
            if ($ok) {
                session_regenerate_id(true);
                $_SESSION['admin'] = true;
                $_SESSION['seen'] = time();
                header('Location: index.php');
                exit;
            }
            $error = 'Benutzername oder Passwort falsch.';
        }
    }
    admin_head('Anmelden');
    ?>
    <div class="card narrow">
      <h1>Anmelden</h1>
      <?php if (setting('admin_hash') === null): ?><p class="error">Noch nicht eingerichtet: bitte zuerst <a href="../install.php">install.php</a> aufrufen.</p><?php endif; ?>
      <?php if ($error): ?><p class="error"><?= e($error) ?></p><?php endif; ?>
      <form method="post">
        <?= csrf_field() ?>
        <label>Benutzername<input name="user" required autocomplete="username"></label>
        <label>Passwort<input type="password" name="pass" required autocomplete="current-password"></label>
        <button class="btn primary">Anmelden</button>
      </form>
    </div>
    <?php
    admin_foot();
    exit;
}

require_admin();
maybe_collect();

$filter = in_array($_GET['s'] ?? '', ['active', 'new', 'open', 'answered', 'closed', 'all'], true) ? $_GET['s'] : 'active';
$where = match ($filter) {
    'active' => "WHERE status IN ('new','open')",
    'all' => '',
    default => 'WHERE status = ' . db()->quote($filter),
};
$tickets = db()->query("SELECT public_id, created, status, source, lang, category, contact, launcher_version, description, answer
    FROM {pre}tickets $where ORDER BY CASE status WHEN 'new' THEN 0 WHEN 'open' THEN 1 ELSE 2 END, created DESC LIMIT 300")->fetchAll();
$counts = [];
foreach (db()->query('SELECT status, COUNT(*) n FROM {pre}tickets GROUP BY status') as $r) $counts[$r['status']] = (int)$r['n'];
$week = db()->prepare('SELECT COUNT(*) FROM {pre}tickets WHERE created >= ?');
$week->execute([gmdate('Y-m-d H:i:s', time() - 7 * 86400)]);

admin_head('Tickets', 'tickets');
?>
<h1>Tickets</h1>
<div class="kpis">
  <div class="kpi"><b><?= $counts['new'] ?? 0 ?></b><span>Neu</span></div>
  <div class="kpi"><b><?= $counts['open'] ?? 0 ?></b><span>In Bearbeitung</span></div>
  <div class="kpi"><b><?= $counts['answered'] ?? 0 ?></b><span>Beantwortet</span></div>
  <div class="kpi"><b><?= (int)$week->fetchColumn() ?></b><span>Letzte 7 Tage</span></div>
</div>
<div class="filters">
  <?php foreach (['active' => 'Offen', 'new' => 'Neu', 'open' => 'In Bearbeitung', 'answered' => 'Beantwortet', 'closed' => 'Geschlossen', 'all' => 'Alle'] as $k => $label): ?>
    <a href="?s=<?= $k ?>" class="<?= $filter === $k ? 'on' : '' ?>"><?= e($label) ?></a>
  <?php endforeach; ?>
</div>
<div class="card scroll">
<?php if (!$tickets): ?>
  <p class="muted">Keine Tickets in dieser Ansicht.</p>
<?php else: ?>
  <table>
    <tr><th>Ticket</th><th>Eingang</th><th>Status</th><th>Kategorie</th><th>Beschreibung</th><th>Quelle</th></tr>
    <?php foreach ($tickets as $t): ?>
      <tr class="row">
        <td><a href="ticket.php?id=<?= e(rawurlencode($t['public_id'])) ?>"><b><?= e($t['public_id']) ?></b></a></td>
        <td><?= e(local_time($t['created'])) ?></td>
        <td><i class="pill st-<?= e($t['status']) ?>"><?= e(status_label($t['status'])) ?></i></td>
        <td><?= e(category_label($t['category'])) ?></td>
        <td><?= e(mb_strimwidth($t['description'], 0, 90, '…')) ?></td>
        <td class="muted"><?= $t['source'] === 'launcher' ? 'Launcher ' . e($t['launcher_version']) : 'Web' ?> · <?= e(strtoupper($t['lang'])) ?></td>
      </tr>
    <?php endforeach; ?>
  </table>
<?php endif; ?>
</div>
<?php admin_foot();
