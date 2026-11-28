<?php
declare(strict_types=1);
require __DIR__ . '/lib/bootstrap.php';
require __DIR__ . '/lib/i18n.php';
require __DIR__ . '/lib/layout.php';

public_head(t('privacy_title'));
?>
<h1><?= e(t('privacy_title')) ?></h1>
<div class="card">
<?php
$body = t('privacy_body', (string)cfg('privacy_contact'), (int)cfg('log_retention_days'), (int)cfg('retention_days'));
foreach (explode("\n\n", $body) as $p) echo '<p>' . e($p) . "</p>\n";
?>
</div>
<?php public_foot();
