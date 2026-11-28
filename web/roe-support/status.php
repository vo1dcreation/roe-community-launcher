<?php
declare(strict_types=1);
// Öffentliche Seite: Stand eines Tickets mit Ticketnummer und Zugangscode abrufen.
require __DIR__ . '/lib/bootstrap.php';
require __DIR__ . '/lib/i18n.php';
require __DIR__ . '/lib/layout.php';

$ticket = null;
$error = '';
$pub = strtoupper(trim((string)($_POST['t'] ?? $_GET['t'] ?? '')));
$pub = preg_replace('/^ROE-/', 'RoE-', $pub);

if ($_SERVER['REQUEST_METHOD'] === 'POST') {
    csrf_check();
    $code = strtoupper(preg_replace('/\s+/', '', (string)($_POST['code'] ?? '')));
    if (rate_limited('status', 20, 900)) $error = t('err_limit');
    else {
        $st = db()->prepare('SELECT public_id, code_hash, created, status, category, description, answer, answered FROM {pre}tickets WHERE public_id = ?');
        $st->execute([$pub]);
        $row = $st->fetch();
        if ($row && hash_equals($row['code_hash'], keyed_hash($code))) $ticket = $row;
        else $error = t('status_notfound');
    }
}

public_head(t('status_title'));
?>
<h1><?= e(t('status_title')) ?></h1>
<?php if (!$ticket): ?>
  <p class="lead"><?= e(t('status_intro')) ?></p>
  <?php if ($error): ?><div class="error card"><?= e($error) ?></div><?php endif; ?>
  <form class="card narrow" method="post">
    <?= csrf_field() ?>
    <input type="hidden" name="lang" value="<?= e(lang()) ?>">
    <label><?= e(t('ticket')) ?><input name="t" value="<?= e($pub) ?>" required placeholder="RoE-XXXXXX" dir="ltr" autocomplete="off"></label>
    <label><?= e(t('code')) ?><input name="code" required dir="ltr" autocomplete="off"></label>
    <button class="btn primary"><?= e(t('status_show')) ?></button>
  </form>
<?php else: ?>
  <div class="card">
    <div class="meta">
      <div><span><?= e(t('ticket')) ?></span><b dir="ltr"><?= e($ticket['public_id']) ?></b></div>
      <div><span><?= e(t('created')) ?></span><?= e(local_time($ticket['created'])) ?></div>
      <div><span>Status</span><i class="pill st-<?= e($ticket['status']) ?>"><?= e(t('st_' . $ticket['status'])) ?></i></div>
      <div><span><?= e(t('category')) ?></span><?= e(t('cat_' . $ticket['category'])) ?></div>
    </div>
    <div class="pre"><?= e($ticket['description']) ?></div>
  </div>
  <div class="card">
    <h2><?= e(t('answer')) ?></h2>
    <?php if (trim((string)$ticket['answer']) !== ''): ?>
      <p class="muted"><?= e(local_time($ticket['answered'])) ?></p>
      <div class="pre"><?= e($ticket['answer']) ?></div>
    <?php else: ?>
      <p class="muted"><?= e(t('no_answer')) ?></p>
    <?php endif; ?>
  </div>
<?php endif; ?>
<?php public_foot();
