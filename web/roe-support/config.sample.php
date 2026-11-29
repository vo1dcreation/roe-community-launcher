<?php
// RoE Community Launcher – Support
// Kopie als config.php speichern und anpassen. config.php niemals veröffentlichen (steht in .gitignore).
return [
    // Datenbank (Strato: Kundenlogin → Datenbanken und Webspace → Datenbankverwaltung)
    'db_dsn'  => 'mysql:host=rdbms.strato.de;dbname=DB1234567;charset=utf8mb4',
    'db_user' => 'U1234567',
    'db_pass' => 'PASSWORT',
    // Präfix für alle Tabellen (z. B. roe_tickets). So können sie in derselben Datenbank wie WordPress (wp_…) liegen.
    'db_prefix' => 'roe_',

    // Öffentliche Adresse dieses Ordners (ohne / am Ende)
    'base_url' => 'https://www.void-creation.de/roe-support',

    // Benachrichtigung bei neuen Tickets
    'admin_email' => 'deine@adresse.de',
    // Absender: muss eine Adresse deiner Domain sein, sonst verwirft Strato die Mail
    'mail_from'   => 'support@void-creation.de',

    // Langer Zufallswert (mind. 32 Zeichen) – für Prüfsummen von IP-Adressen und Zugangscodes
    'secret' => 'BITTE-ERSETZEN-durch-einen-langen-zufaelligen-Wert',

    // Schlüssel für den Cronjob-Aufruf cron.php?key=…
    'cron_key' => 'BITTE-ERSETZEN',

    // GitHub-Repository für die Download-Zahlen
    'github_repo' => 'vo1dcreation/roe-community-launcher',
    // Optional: GitHub-Token (nur Lesezugriff auf öffentliche Repos) gegen das Abruflimit geteilter Webhoster-Adressen
    'github_token' => '',

    // Zulieferung durch die GitHub Action „Statistik an Support-Seite“ (.github/workflows/stats.yml):
    // gleicher langer Zufallswert hier und als Repository-Secret SUPPORT_INGEST_KEY. Leer = Webspace misst selbst.
    // Nötig, wenn der Webhoster ausgehende Verbindungen zu Port 8002 sperrt (z. B. Strato).
    'ingest_key' => '',

    // Twitch: Livestreams „Ring of Elysium“ im Launcher (dev.twitch.tv → Applications → Register Your Application).
    // Leer = keine Streams. Das Secret bleibt auf dem Webspace, der Launcher bekommt nur die fertige Liste.
    'twitch_client_id'     => '',
    'twitch_client_secret' => '',
    'twitch_game_name'     => 'Ring of Elysium',

    // Spielserver für den Statusverlauf (Kontodienst, TLS)
    'game_server'      => 'roe-os.de',
    'game_server_port' => 8002,
    // SHA-256 des Serverzertifikats; leer = beim ersten Abruf merken (wie im Launcher)
    'game_server_pin'  => '',
    // Abstand der Messungen in Minuten
    'sample_minutes'   => 10,

    // Tickets: geschlossene nach so vielen Tagen löschen, Protokolle offener Tickets nach so vielen Tagen entfernen
    'retention_days'     => 90,
    'log_retention_days' => 30,

    // Impressum/Datenschutz deiner Website (Pflicht in Deutschland)
    'imprint_url' => 'https://www.void-creation.de/impressum',
    'privacy_contact' => 'vo1dhaX, deine@adresse.de',
];
