<?php
declare(strict_types=1);
// Backend: Download-Zahlen (GitHub) und Serverstatus-Verlauf.
require dirname(__DIR__) . '/lib/bootstrap.php';
require dirname(__DIR__) . '/lib/layout.php';
require dirname(__DIR__) . '/lib/stats.php';
require dirname(__DIR__) . '/lib/twitch.php';

require_admin();
$msg = '';
if ($_SERVER['REQUEST_METHOD'] === 'POST') {
    csrf_check();
    if (($_POST['action'] ?? '') === 'sample') {
        $err = null;
        $msg = collect_sample($err) ? 'Messung gespeichert.' : 'Messung fehlgeschlagen: ' . $err;
    }
    if (($_POST['action'] ?? '') === 'downloads') { github_downloads(true); $msg = setting('gh_error') ? 'Abruf fehlgeschlagen: ' . setting('gh_error') : 'Download-Zahlen aktualisiert.'; }
}
maybe_collect();

$range = in_array($_GET['r'] ?? '', ['1', '7', '30'], true) ? (int)$_GET['r'] : 7;
$to = time();
$from = $to - $range * 86400;

// Spieler online: Summe aller Regionen je Messung, außerdem je Region
$st = db()->prepare('SELECT ts, region, online, searching, matches FROM {pre}samples WHERE ts >= ? ORDER BY ts');
$st->execute([gmdate('Y-m-d H:i:s', $from)]);
$byTs = []; $byRegion = [];
foreach ($st as $r) {
    $t = strtotime($r['ts'] . ' UTC');
    $byTs[$t] = ($byTs[$t] ?? ['online' => 0, 'searching' => 0, 'matches' => 0]);
    $byTs[$t]['online'] += (int)$r['online'];
    $byTs[$t]['searching'] += (int)$r['searching'];
    $byTs[$t]['matches'] += (int)$r['matches'];
    $byRegion[$r['region']][] = [$t, (int)$r['online']];
}
$total = []; $peak = 0; $peakAt = 0; $sum = 0;
foreach ($byTs as $t => $v) { $total[] = [$t, $v['online']]; $sum += $v['online']; if ($v['online'] > $peak) { $peak = $v['online']; $peakAt = $t; } }
$avg = $byTs ? (int)round($sum / count($byTs)) : 0;
$latest = $byTs ? end($byTs) : null;

$palette = ['#8fb8e8', '#7fd6a0', '#e07f7f', '#c9a2f0', '#f0d27f'];
$series = ['Gesamt' => $total]; $colors = ['Gesamt' => '#ff9900']; $i = 0;
foreach ($byRegion as $name => $pts) { $series[$name] = $pts; $colors[$name] = $palette[$i++ % count($palette)]; }

$downloads = github_downloads();
$dlTotal = array_sum(array_column($downloads, 'count'));
$dlWeek = 0;
$st = db()->prepare('SELECT tag, MIN(count) mn, MAX(count) mx FROM {pre}downloads WHERE day >= ? GROUP BY tag');
$st->execute([gmdate('Y-m-d', time() - 7 * 86400)]);
foreach ($st as $r) $dlWeek += (int)$r['mx'] - (int)$r['mn'];

admin_head('Statistik', 'stats');
?>
<h1>Statistik</h1>
<?php if ($msg): ?><p class="ok"><?= e($msg) ?></p><?php endif; ?>

<div class="kpis">
  <div class="kpi"><b><?= $latest ? (int)$latest['online'] : '–' ?></b><span>Spieler online (zuletzt)</span></div>
  <div class="kpi"><b><?= $peak ?></b><span>Höchstwert (<?= $range ?> T)<?= $peakAt ? ' · ' . e(local_time(gmdate('Y-m-d H:i:s', $peakAt), 'd.m. H:i')) : '' ?></span></div>
  <div class="kpi"><b><?= $avg ?></b><span>Durchschnitt (<?= $range ?> T)</span></div>
  <div class="kpi"><b><?= $dlTotal ?></b><span>Downloads gesamt<?= $dlWeek ? " · +$dlWeek in 7 T" : '' ?></span></div>
</div>

<div class="card">
  <h2>Spieler online</h2>
  <div class="filters">
    <?php foreach ([1 => '24 Stunden', 7 => '7 Tage', 30 => '30 Tage'] as $k => $label): ?>
      <a href="?r=<?= $k ?>" class="<?= $range === $k ? 'on' : '' ?>"><?= $label ?></a>
    <?php endforeach; ?>
  </div>
  <?php if (count($total) < 2): ?>
    <p class="muted">Noch zu wenige Messungen. <?= ingest_enabled() ? 'Die GitHub Action liefert alle 15 Minuten eine Messung.' : 'Messungen entstehen alle ' . (int)cfg('sample_minutes') . ' Minuten über den Cronjob oder bei Aufrufen dieser Seiten.' ?></p>
  <?php else: ?>
    <?= svg_chart($series, $colors, $from, $to) ?>
    <div class="legend"><?php foreach ($colors as $n => $c): ?><span><svg width="14" height="4" aria-hidden="true"><rect width="14" height="4" fill="<?= e($c) ?>"/></svg> <?= e($n) ?></span><?php endforeach; ?></div>
  <?php endif; ?>
  <p class="muted">Letzte erfolgreiche Messung: <?= e(local_time(setting('last_sample'))) ?>
    · Quelle: <?= ingest_enabled() ? 'GitHub Action (letzte Lieferung ' . e(local_time(setting('last_ingest'))) . ')' : 'dieser Webspace' ?></p>
  <?php if (setting('last_sample_error')): ?><p class="error">Letzte Messung fehlgeschlagen: <?= e(setting('last_sample_error')) ?></p><?php endif; ?>
  <?php if (!ingest_enabled()): ?><form method="post" class="inline"><?= csrf_field() ?><button class="btn small" name="action" value="sample">Jetzt messen</button></form><?php endif; ?>
</div>

<div class="card scroll">
  <h2>Downloads je Version</h2>
  <p class="muted">GitHub zählt jeden Download der ZIP-Datei – auch Updates per Klick. Ein Spieler mit mehreren Updates zählt also mehrfach.</p>
  <table>
    <tr><th>Version</th><th>Veröffentlicht</th><th class="num">Downloads</th></tr>
    <?php foreach ($downloads as $d): ?>
      <tr class="row"><td><b><?= e($d['tag']) ?></b><?= $d['pre'] ? ' <span class="muted">(Pre-release)</span>' : '' ?></td>
        <td><?= e($d['date'] ? date('d.m.Y', strtotime($d['date'])) : '–') ?></td><td class="num"><?= (int)$d['count'] ?></td></tr>
    <?php endforeach; ?>
  </table>
  <?php if (ingest_enabled()): ?><p class="muted">Quelle: GitHub Action (letzte Lieferung <?= e(local_time(setting('last_ingest'))) ?>).</p><?php endif; ?>
  <?php if (setting('gh_error') && !ingest_enabled()): ?><p class="error">GitHub-Abruf fehlgeschlagen: <?= e(setting('gh_error')) ?><?= ingest_enabled() ? '' : ' – Abhilfe: github_token oder ingest_key in config.php (siehe README).' ?></p><?php endif; ?>
  <?php if (!ingest_enabled()): ?><form method="post" class="inline"><?= csrf_field() ?><button class="btn small" name="action" value="downloads">Aktualisieren</button></form><?php endif; ?>
</div>
<div class="card">
  <h2>Twitch</h2>
  <?php if (!twitch_enabled()): ?>
    <p class="muted">Nicht eingerichtet: twitch_client_id und twitch_client_secret in config.php eintragen (siehe README).</p>
  <?php else: $tw = twitch_streams(); ?>
    <p><?= count($tw['streams'] ?? []) ?> Livestream(s) in „<?= e((string)(cfg('twitch_game_name') ?: 'Ring of Elysium')) ?>“ · Stand <?= e($tw['updated'] ? local_time(str_replace(['T', 'Z'], [' ', ''], $tw['updated'])) : '–') ?></p>
    <?php if (setting('twitch_error')): ?><p class="error">Letzter Fehler: <?= e(setting('twitch_error')) ?></p><?php endif; ?>
    <?php if (!empty($tw['streams'])): ?>
      <table><tr><th>Streamer</th><th>Titel</th><th class="num">Zuschauer</th></tr>
      <?php foreach (array_slice($tw['streams'], 0, 20) as $s): ?>
        <tr class="row"><td><a href="https://www.twitch.tv/<?= e($s['login']) ?>" rel="noopener"><?= e($s['name']) ?></a></td><td><?= e($s['title']) ?></td><td class="num"><?= (int)$s['viewers'] ?></td></tr>
      <?php endforeach; ?></table>
    <?php endif; ?>
  <?php endif; ?>
</div>
<?php admin_foot();
