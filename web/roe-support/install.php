<?php
declare(strict_types=1);
// Einmalige Einrichtung: Tabellen anlegen und Admin-Zugang festlegen. Danach gesperrt (und am besten löschen).
require __DIR__ . '/lib/bootstrap.php';
require __DIR__ . '/lib/schema.php';
require __DIR__ . '/lib/layout.php';

$msg = '';
try {
    foreach (schema_statements(is_sqlite()) as $sql) {
        try { db()->exec($sql); } catch (PDOException $ex) {
            // Index existiert bereits (MySQL kennt kein IF NOT EXISTS für Indizes)
            if (!str_contains($ex->getMessage(), 'Duplicate key name')) throw $ex;
        }
    }
} catch (Throwable $ex) {
    admin_head('Einrichtung');
    echo '<div class="card"><h1>Datenbank nicht erreichbar</h1><p class="muted">Bitte db_dsn, db_user und db_pass in config.php prüfen.</p><pre>' . e($ex->getMessage()) . '</pre></div>';
    admin_foot();
    exit;
}

if (setting('admin_hash') !== null) {
    admin_head('Einrichtung');
    echo '<div class="card"><h1>Bereits eingerichtet</h1><p>Die Tabellen sind auf dem neuesten Stand. Bitte <b>install.php</b> vom Webspace löschen.</p><p><a class="btn" href="admin/">Zum Backend</a></p></div>';
    admin_foot();
    exit;
}

if ($_SERVER['REQUEST_METHOD'] === 'POST') {
    csrf_check();
    $user = trim((string)($_POST['user'] ?? ''));
    $pass = (string)($_POST['pass'] ?? '');
    if (!preg_match('/^[A-Za-z0-9._-]{3,32}$/', $user)) $msg = 'Benutzername: 3–32 Zeichen, nur Buchstaben, Ziffern, . _ -';
    elseif (strlen($pass) < 12) $msg = 'Passwort: mindestens 12 Zeichen.';
    elseif ($pass !== ($_POST['pass2'] ?? '')) $msg = 'Die Passwörter stimmen nicht überein.';
    elseif (strlen((string)cfg('secret')) < 32 || str_contains((string)cfg('secret'), 'BITTE')) $msg = 'Bitte zuerst in config.php einen eigenen, langen Wert für „secret“ eintragen.';
    else {
        setting('admin_user', $user);
        setting('admin_hash', password_hash($pass, PASSWORD_DEFAULT));
        admin_head('Einrichtung');
        echo '<div class="card"><h1>Fertig</h1><p>Admin-Zugang angelegt. Bitte jetzt <b>install.php</b> vom Webspace löschen.</p><p><a class="btn" href="admin/">Zum Backend</a></p></div>';
        admin_foot();
        exit;
    }
}

admin_head('Einrichtung');
?>
<div class="card narrow">
  <h1>Einrichtung</h1>
  <p class="muted">Die Datenbanktabellen sind angelegt. Lege jetzt den Zugang zum Backend fest.</p>
  <?php if ($msg): ?><p class="error"><?= e($msg) ?></p><?php endif; ?>
  <form method="post">
    <?= csrf_field() ?>
    <label>Benutzername<input name="user" required autocomplete="username"></label>
    <label>Passwort (mind. 12 Zeichen)<input type="password" name="pass" required autocomplete="new-password"></label>
    <label>Passwort wiederholen<input type="password" name="pass2" required autocomplete="new-password"></label>
    <button class="btn primary">Einrichten</button>
  </form>
</div>
<?php admin_foot();
