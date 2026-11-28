<?php
declare(strict_types=1);
// Öffentliche Seite: Problem melden (Webformular für alle, auch ohne Launcher).
require __DIR__ . '/lib/bootstrap.php';
require __DIR__ . '/lib/i18n.php';
require __DIR__ . '/lib/layout.php';
require __DIR__ . '/lib/stats.php';

maybe_collect(); // Serverstatus-Verlauf mitschreiben, falls kein Cronjob eingerichtet ist

$errors = [];
$form = ['category' => 'other', 'description' => '', 'contact' => '', 'notify' => false];

if ($_SERVER['REQUEST_METHOD'] === 'POST') {
    csrf_check();
    $form['category'] = in_array($_POST['category'] ?? '', CATEGORIES, true) ? $_POST['category'] : 'other';
    $form['description'] = clean_text($_POST['description'] ?? '', MAX_DESC);
    $form['contact'] = clean_text($_POST['contact'] ?? '', MAX_CONTACT);
    $form['notify'] = !empty($_POST['notify']);

    if (!empty($_POST['website'])) $errors[] = t('err_limit');   // Falle für Bots (unsichtbares Feld)
    if (mb_strlen($form['description']) < 10) $errors[] = t('err_desc');
    if (empty($_POST['consent'])) $errors[] = t('err_consent');
    if ($form['notify'] && !filter_var($form['contact'], FILTER_VALIDATE_EMAIL)) $errors[] = t('err_contact');

    $log = '';
    $f = $_FILES['log'] ?? null;
    if ($f && ($f['error'] ?? UPLOAD_ERR_NO_FILE) !== UPLOAD_ERR_NO_FILE) {
        $okExt = preg_match('/\.(txt|log)$/i', (string)$f['name']);
        if ($f['error'] !== UPLOAD_ERR_OK || !$okExt || $f['size'] > MAX_LOG || !is_uploaded_file($f['tmp_name'])) $errors[] = t('err_file');
        else {
            $raw = (string)file_get_contents($f['tmp_name']);
            if (str_contains($raw, "\0")) $errors[] = t('err_file');     // keine Binärdateien
            else $log = redact(clean_text($raw, MAX_LOG));
        }
    }

    if (!$errors && rate_limited('report', 5, 3600)) $errors[] = t('err_limit');

    if (!$errors) {
        [$public, $code] = create_ticket([
            'source' => 'web', 'lang' => lang(), 'category' => $form['category'], 'description' => $form['description'],
            'contact' => $form['contact'], 'notify' => $form['notify'], 'launcher_version' => '',
            'system_info' => clean_text($_SERVER['HTTP_USER_AGENT'] ?? '', 300), 'diagnostics' => '', 'log' => $log,
        ]);
        public_head(t('sent_title'));
        ?>
        <h1><?= e(t('sent_title')) ?></h1>
        <p class="lead"><?= e(t('sent_text')) ?></p>
        <div class="ticketbox">
          <div><?= e(t('ticket')) ?><b><?= e($public) ?></b></div>
          <div><?= e(t('code')) ?><b><?= e($code) ?></b></div>
        </div>
        <p><a class="btn primary" href="status.php?lang=<?= e(lang()) ?>&amp;t=<?= e($public) ?>"><?= e(t('check_status')) ?></a></p>
        <?php
        public_foot();
        exit;
    }
}

public_head(t('report_problem'));
?>
<h1><?= e(t('report_problem')) ?></h1>
<p class="lead"><?= e(t('intro')) ?></p>
<p class="tip"><?= e(t('tip_launcher')) ?></p>

<?php if ($errors): ?><div class="error card"><?= implode('<br>', array_map('e', array_unique($errors))) ?></div><?php endif; ?>

<form class="card" method="post" enctype="multipart/form-data">
  <?= csrf_field() ?>
  <input type="hidden" name="lang" value="<?= e(lang()) ?>">
  <div aria-hidden="true" class="hp"><label>Website<input name="website" tabindex="-1" autocomplete="off"></label></div>

  <label><?= e(t('category')) ?></label>
  <div class="cats">
    <?php foreach (CATEGORIES as $c): ?>
      <label><input type="radio" name="category" value="<?= e($c) ?>" <?= $form['category'] === $c ? 'checked' : '' ?>><span><?= e(t('cat_' . $c)) ?></span></label>
    <?php endforeach; ?>
  </div>

  <label><?= e(t('description')) ?>
    <textarea name="description" maxlength="<?= MAX_DESC ?>" required placeholder="<?= e(t('description_ph')) ?>"><?= e($form['description']) ?></textarea>
  </label>

  <label><?= e(t('contact')) ?>
    <input name="contact" maxlength="<?= MAX_CONTACT ?>" value="<?= e($form['contact']) ?>" placeholder="<?= e(t('contact_ph')) ?>" autocomplete="email">
  </label>
  <label class="check"><input type="checkbox" name="notify" value="1" <?= $form['notify'] ? 'checked' : '' ?>><span><?= e(t('notify')) ?></span></label>

  <label><?= e(t('log')) ?>
    <input type="file" name="log" accept=".txt,.log,text/plain">
    <span class="hint"><?= e(t('log_hint')) ?></span>
  </label>

  <label class="check"><input type="checkbox" name="consent" value="1" required><span><?= e(t('consent')) ?> <a href="privacy.php?lang=<?= e(lang()) ?>"><?= e(t('privacy')) ?></a></span></label>

  <button class="btn primary"><?= e(t('send')) ?></button>
</form>
<?php public_foot();
