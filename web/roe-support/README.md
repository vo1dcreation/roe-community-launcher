# RoE Support – Problem melden, Tickets, Statistik

Kleine PHP-Anwendung für den Webspace (getestet mit PHP 8.3, benötigt **PHP 8.1 oder neuer** und **MySQL/MariaDB**).

| Seite | Zweck |
|---|---|
| `index.php` | Öffentliches Formular „Problem melden“ (5 Sprachen, optional mit Protokolldatei) |
| `status.php` | Spieler rufen mit Ticketnummer + Zugangscode Stand und Antwort ab |
| `privacy.php` | Datenschutzhinweis zum Support |
| `api/report.php` | Schnittstelle für den Knopf „Problem melden“ im Launcher |
| `admin/` | Backend: Tickets beantworten, Status, interne Notizen, Statistik |
| `cron.php` | Regelmäßige Messung des Serverstatus, Download-Zahlen, Aufräumen |

## Einrichtung bei Strato (ca. 15 Minuten)

1. **PHP-Version:** Strato-Kundenlogin → *Einstellungen → PHP-Version* → mindestens 8.1 (empfohlen 8.3).
2. **Datenbank anlegen:** *Datenbanken und Webspace → Datenbankverwaltung → Datenbank anlegen*. Notiere Datenbankname (`DB…`), Benutzer (`U…`), Server (meist `rdbms.strato.de`) und vergib ein Passwort.
3. **Hochladen:** Den Ordner `roe-support` per SFTP/FTP in das Verzeichnis deiner Website kopieren (dort, wo auch die Startseite von void-creation.de liegt). Danach ist er unter `https://www.void-creation.de/roe-support/` erreichbar.
   - SFTP: Server `ssh.strato.de` (bzw. laut Kundenlogin), Benutzer = deine Domain, Passwort = Webspace-/SFTP-Passwort.
4. **Konfiguration:** Auf dem Webspace `config.sample.php` kopieren nach `config.php` und ausfüllen:
   - `db_dsn`, `db_user`, `db_pass` – aus Schritt 2, z. B. `mysql:host=rdbms.strato.de;dbname=DB1234567;charset=utf8mb4`
   - `db_prefix` – Präfix aller Tabellen (Standard `roe_`). Damit kann auch die vorhandene WordPress-Datenbank genutzt werden: WordPress verwendet `wp_…`, der Support `roe_…`; es werden keine WordPress-Tabellen angefasst.
   - `admin_email` – hierhin gehen Benachrichtigungen über neue Tickets
   - `mail_from` – eine **existierende** Adresse deiner Domain (z. B. `support@void-creation.de`), sonst verschickt Strato keine Mails
   - `secret` und `cron_key` – je ein langer Zufallswert (z. B. von einem Passwortgenerator, 40+ Zeichen)
   - `imprint_url`, `privacy_contact` – dein Impressum und Kontakt für Datenschutzanfragen
5. **Installieren:** `https://www.void-creation.de/roe-support/install.php` aufrufen → Benutzername und Passwort fürs Backend festlegen → danach **`install.php` vom Webspace löschen**.
6. **Backend:** `https://www.void-creation.de/roe-support/admin/`
7. **Testen:** Auf `https://www.void-creation.de/roe-support/` eine Testmeldung absenden – sie erscheint im Backend, und an `admin_email` geht eine Mail.

### Regelmäßige Messung (Statistik)
- **Mit Cronjob (empfohlen):** Falls dein Strato-Paket Cronjobs bietet (*Cronjobs* im Kundenlogin), alle 10 Minuten aufrufen lassen:
  `https://www.void-creation.de/roe-support/cron.php?key=<cron_key>`
  Alternativ ein kostenloser Dienst wie cron-job.org mit derselben Adresse.
- **Ohne Cronjob:** Gemessen wird automatisch, wenn jemand eine der Seiten aufruft (höchstens alle 10 Minuten). Lücken in ruhigen Zeiten sind dann normal.
- Der Statusverlauf fragt – wie der Launcher – den Kontodienst des Spielservers ab (`roe-os.de`, Port 8002, TLS). Manche Webhoster sperren ausgehende Verbindungen zu ungewöhnlichen Ports. Dann zeigt *Statistik* „Letzte Messung fehlgeschlagen“; die Tickets funktionieren trotzdem. In dem Fall kann Barrufet die Zahlen alternativ über eine HTTPS-Adresse bereitstellen.

## Launcher anbinden
In `ROECommunityLauncher\Config\launcher.json` steht bereits:
```json
"supportUrl": "https://www.void-creation.de/roe-support"
```
Liegt der Ordner woanders, diese Adresse anpassen (ohne `/` am Ende). Der Knopf ist unter *Einstellungen → Hilfe → Problem melden*.

## Datenschutz und Sicherheit
- IP-Adressen werden nie im Klartext gespeichert, nur als verschlüsselte Prüfsumme für den Missbrauchsschutz (max. 5 Meldungen pro Stunde und Anschluss), nach 24 Stunden gelöscht.
- Zugangscodes werden nur als Prüfsumme gespeichert. Protokolle verlieren 64-stellige Schlüssel und `token=`/`key=`-Werte schon beim Empfang; der Launcher entfernt zusätzlich Benutzernamen aus Pfaden.
- Protokolle werden nach `log_retention_days` (Standard 30) automatisch entfernt, geschlossene Tickets nach `retention_days` (Standard 90). Im Backend lassen sich Protokoll oder ganzes Ticket jederzeit löschen (z. B. auf Wunsch des Spielers).
- Backend: Passwort-Hash (bcrypt), Sitzung nur per sicherem Cookie, Schutz gegen Formular-Fälschung (CSRF), max. 8 Anmeldeversuche pro 15 Minuten.
- `config.php`, `lib/` und Datenbankdateien sind per `.htaccess` gesperrt. Kein JavaScript, strenge Content-Security-Policy.
- Bitte den Support in deinen allgemeinen Datenschutzhinweis auf void-creation.de aufnehmen bzw. dort auf `privacy.php` verweisen.

## Lokal testen (optional)
```bash
cp config.sample.php config.php   # db_dsn auf 'sqlite:' . __DIR__ . '/test.sqlite' setzen, db_user/db_pass auf null
php -S 127.0.0.1:8099 -t ..       # dann http://127.0.0.1:8099/roe-support/install.php
```
