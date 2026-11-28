<?php
declare(strict_types=1);
// Backend: ein Ticket ansehen, Status setzen, antworten, interne Notiz, löschen.
require dirname(__DIR__) . '/lib/bootstrap.php';
require dirname(__DIR__) . '/lib/i18n.php';
require dirname(__DIR__) . '/lib/layout.php';

require_admin();
$id = (string)($_GET['id'] ?? $_POST['id'] ?? '');
$load = function () use ($id) {
    $st = db()->prepare('SELECT * FROM {pre}tickets WHERE public_id = ?');
    $st->execute([$id]);
    return $st->fetch();
};
$t = $load();
if (!$t) { http_response_code(404); admin_head('Nicht gefunden', 'tickets'); echo '<div class="card"><h1>Ticket nicht gefunden</h1><p><a href="index.php">Zur Liste</a></p></div>'; admin_foot(); exit; }

$msg = '';
if ($_SERVER['REQUEST_METHOD'] === 'POST') {
    csrf_check();
    $action = (string)($_POST['action'] ?? '');
    if ($action === 'delete') {
        db()->prepare('DELETE FROM {pre}tickets WHERE public_id = ?')->execute([$id]);
        header('Location: index.php');
        exit;
    }
    if ($action === 'save') {
        $status = in_array($_POST['status'] ?? '', STATUSES, true) ? $_POST['status'] : $t['status'];
        $answer = clean_text($_POST['answer'] ?? '', 8000);
        $note = clean_text($_POST['note'] ?? '', 8000);
        $newAnswer = $answer !== '' && $answer !== $t['answer'];
        if ($newAnswer && $status === $t['status'] && in_array($status, ['new', 'open'], true)) $status = 'answered';
        db()->prepare('UPDATE {pre}tickets SET status = ?, answer = ?, note = ?, updated = ?, answered = ? WHERE public_id = ?')
            ->execute([$status, $answer, $note, now(), $newAnswer ? now() : $t['answered'], $id]);
        $msg = 'Gespeichert.';
        if ($newAnswer && $t['notify'] && filter_var($t['contact'], FILTER_VALIDATE_EMAIL)) {
            // Benachrichtigung in der Sprache des Spielers; der Inhalt steht nur auf der Statusseite (Code nötig)
            $_GET['lang'] = $t['lang'];
            $body = t('status_title') . ": $id\n\n" . t('answer') . ":\n" . $answer . "\n\n"
                . t('check_status') . ': ' . rtrim((string)cfg('base_url'), '/') . '/status.php?lang=' . rawurlencode($t['lang']) . '&t=' . rawurlencode($id) . "\n";
            $msg .= send_mail($t['contact'], "RoE Community Launcher – $id", $body) ? ' Der Spieler wurde per E-Mail benachrichtigt.' : ' E-Mail konnte nicht gesendet werden.';
        }
        $t = $load();
    }
    if ($action === 'droplog') {
        db()->prepare("UPDATE {pre}tickets SET log = '', diagnostics = '', updated = ? WHERE public_id = ?")->execute([now(), $id]);
        $msg = 'Protokoll und Diagnose entfernt.';
        $t = $load();
    }
}
if ($t['status'] === 'new' && $_SERVER['REQUEST_METHOD'] !== 'POST') {
    db()->prepare("UPDATE {pre}tickets SET status = 'open', updated = ? WHERE public_id = ?")->execute([now(), $id]);
    $t['status'] = 'open';
}

admin_head($id, 'tickets');
?>
<p><a href="index.php">← Zur Liste</a></p>
<h1><?= e($id) ?> <i class="pill st-<?= e($t['status']) ?>"><?= e(status_label($t['status'])) ?></i></h1>
<?php if ($msg): ?><p class="ok"><?= e($msg) ?></p><?php endif; ?>

<div class="card">
  <div class="meta">
    <div><span>Eingang</span><?= e(local_time($t['created'])) ?></div>
    <div><span>Kategorie</span><?= e(category_label($t['category'])) ?></div>
    <div><span>Quelle</span><?= $t['source'] === 'launcher' ? 'Launcher ' . e($t['launcher_version']) : 'Webformular' ?></div>
    <div><span>Sprache</span><?= e(LANGS[$t['lang']] ?? $t['lang']) ?></div>
    <div><span>Kontakt</span><?= $t['contact'] !== '' ? e($t['contact']) : '–' ?><?= $t['notify'] ? ' (Benachrichtigung gewünscht)' : '' ?></div>
  </div>
  <h2>Beschreibung</h2>
  <div class="pre"><?= e($t['description']) ?></div>
</div>

<?php if ($t['system_info'] !== '' || $t['diagnostics'] !== ''): ?>
<div class="row2">
  <?php if ($t['system_info'] !== ''): ?><div class="card"><h2>System</h2><div class="pre"><?= e($t['system_info']) ?></div></div><?php endif; ?>
  <?php if ($t['diagnostics'] !== ''): ?><div class="card"><h2>Diagnose</h2><div class="pre"><?= e($t['diagnostics']) ?></div></div><?php endif; ?>
</div>
<?php endif; ?>

<?php if ($t['log'] !== ''): ?>
<div class="card">
  <h2>Protokoll</h2>
  <div class="pre"><?= e($t['log']) ?></div>
  <form method="post" class="inline"><?= csrf_field() ?><input type="hidden" name="id" value="<?= e($id) ?>">
    <button class="btn small" name="action" value="droplog">Protokoll jetzt löschen</button></form>
</div>
<?php endif; ?>

<form class="card" method="post">
  <?= csrf_field() ?>
  <input type="hidden" name="id" value="<?= e($id) ?>">
  <h2>Antwort an den Spieler</h2>
  <label>Sichtbar auf der Statusseite (Ticketnummer + Code). <?= $t['notify'] ? 'Der Spieler wird per E-Mail benachrichtigt.' : '' ?>
    <textarea name="answer" maxlength="8000"><?= e($t['answer']) ?></textarea></label>
  <label>Interne Notiz (nur im Backend)
    <textarea name="note" maxlength="8000"><?= e($t['note']) ?></textarea></label>
  <label>Status
    <select name="status">
      <?php foreach (STATUSES as $s): ?><option value="<?= $s ?>" <?= $t['status'] === $s ? 'selected' : '' ?>><?= e(status_label($s)) ?></option><?php endforeach; ?>
    </select></label>
  <button class="btn primary" name="action" value="save">Speichern</button>
</form>

<form method="post" class="card">
  <?= csrf_field() ?><input type="hidden" name="id" value="<?= e($id) ?>">
  <h2>Löschen</h2>
  <p class="muted">Löscht das Ticket mit allen Daten endgültig (z. B. auf Wunsch des Spielers).</p>
  <label class="check"><input type="checkbox" required><span>Ja, endgültig löschen</span></label>
  <button class="btn" name="action" value="delete">Ticket löschen</button>
</form>
<?php admin_foot();
