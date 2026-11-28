<?php
declare(strict_types=1);
// Seitenrahmen für öffentliche Seiten und das Backend.

function asset(string $path): string
{
    // relativer Pfad zum Ordner roe-support, auch aus admin/ und api/
    $inSub = in_array(basename(dirname($_SERVER['SCRIPT_FILENAME'] ?? '')), ['admin', 'api'], true);
    return ($inSub ? '../' : '') . $path;
}

function public_head(string $title): void
{
    $l = lang();
    if (($_COOKIE['roe_lang'] ?? '') !== $l) setcookie('roe_lang', $l, ['expires' => time() + 365 * 86400, 'path' => '/', 'samesite' => 'Lax', 'secure' => !empty($_SERVER['HTTPS'])]);
    ?><!doctype html>
<html lang="<?= e($l) ?>" dir="<?= rtl() ? 'rtl' : 'ltr' ?>">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex">
<title><?= e($title) ?> · <?= e(t('brand')) ?></title>
<link rel="stylesheet" href="<?= e(asset('assets/style.css')) ?>?v=<?= APP_VERSION ?>">
</head>
<body>
<header class="top">
  <a class="brand" href="index.php?lang=<?= e($l) ?>"><span class="logo">▲</span> <?= e(t('brand')) ?> <span class="muted">· <?= e(t('title')) ?></span></a>
  <nav class="langs">
    <?php foreach (LANGS as $code => $name): ?>
      <a href="?lang=<?= e($code) ?>" class="<?= $code === $l ? 'on' : '' ?>" lang="<?= e($code) ?>"><?= e($name) ?></a>
    <?php endforeach; ?>
  </nav>
</header>
<main class="wrap">
<?php
}

function public_foot(): void
{
    $l = lang();
    ?>
</main>
<footer class="foot wrap">
  <a href="index.php?lang=<?= e($l) ?>"><?= e(t('report_problem')) ?></a>
  <a href="status.php?lang=<?= e($l) ?>"><?= e(t('check_status')) ?></a>
  <a href="privacy.php?lang=<?= e($l) ?>"><?= e(t('privacy')) ?></a>
  <?php if (cfg('imprint_url')): ?><a href="<?= e(cfg('imprint_url')) ?>" rel="noopener"><?= e(t('imprint')) ?></a><?php endif; ?>
</footer>
</body>
</html>
<?php
}

function admin_head(string $title, string $active = ''): void
{
    ?><!doctype html>
<html lang="de">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex">
<title><?= e($title) ?> · RoE Support</title>
<link rel="stylesheet" href="<?= e(asset('assets/style.css')) ?>?v=<?= APP_VERSION ?>">
</head>
<body class="admin">
<header class="top">
  <a class="brand" href="index.php"><span class="logo">▲</span> RoE Support <span class="muted">· Backend</span></a>
  <?php if (session_status() === PHP_SESSION_ACTIVE && !empty($_SESSION['admin'])): ?>
  <nav class="tabs">
    <a href="index.php" class="<?= $active === 'tickets' ? 'on' : '' ?>">Tickets</a>
    <a href="stats.php" class="<?= $active === 'stats' ? 'on' : '' ?>">Statistik</a>
    <a href="logout.php">Abmelden</a>
  </nav>
  <?php endif; ?>
</header>
<main class="wrap">
<?php
}

function admin_foot(): void
{
    echo "</main>\n</body>\n</html>\n";
}

function status_label(string $s): string
{
    return ['new' => 'Neu', 'open' => 'In Bearbeitung', 'answered' => 'Beantwortet', 'closed' => 'Geschlossen'][$s] ?? $s;
}

function category_label(string $c): string
{
    return ['start' => 'Spiel startet nicht', 'connection' => 'Verbindung / Server', 'voice' => 'Sprachchat',
        'launcher' => 'Launcher', 'account' => 'Konto', 'other' => 'Sonstiges'][$c] ?? $c;
}
