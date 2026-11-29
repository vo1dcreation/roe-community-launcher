# Prüft news/news.json (genutzt von „News prüfen“ und „News veröffentlichen“).
# Aufruf aus dem Wurzelordner des Repositorys: pwsh .github/scripts/check-news.ps1
$ErrorActionPreference = 'Stop'
$errors = @()
try { $feed = Get-Content news/news.json -Raw -Encoding utf8 | ConvertFrom-Json } catch { Write-Error "news.json ist kein gültiges JSON: $_"; exit 1 }
if ((Get-Item news/news.json).Length -gt 256KB) { $errors += 'Datei größer als 256 KB' }
if (-not $feed.items) { $errors += 'Feld "items" fehlt' }
$ids = @{}
$i = 0
foreach ($n in @($feed.items)) {
  $i++
  $where = "Eintrag $i ($($n.id))"
  if ($n.id -notmatch '^[A-Za-z0-9._-]{1,64}$') { $errors += "${where}: id ungültig (nur Buchstaben, Ziffern, . _ -)" }
  elseif ($ids.ContainsKey($n.id)) { $errors += "${where}: id doppelt" } else { $ids[$n.id] = 1 }
  if ($n.type -notin 'event','patch','maintenance','info') { $errors += "${where}: type muss event, patch, maintenance oder info sein" }
  if ($n.date -notmatch '^\d{4}-\d{2}-\d{2}$') { $errors += "${where}: date im Format JJJJ-MM-TT angeben" }
  if ($n.until -and $n.until -notmatch '^\d{4}-\d{2}-\d{2}$') { $errors += "${where}: until im Format JJJJ-MM-TT angeben" }
  foreach ($f in 'start', 'end') {
    $v = $n.$f
    # PowerShell wandelt Zeitangaben mit "T" selbst in Datumswerte um: die sind gültig
    if ($v -and -not ($v -is [datetime] -or $v -is [datetimeoffset]) -and $v -notmatch '^\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}(:\d{2})?([+-]\d{2}:\d{2})?$') {
      $errors += "${where}: $f im Format JJJJ-MM-TT HH:MM angeben (deutsche Zeit), z. B. 2026-12-05 20:00"
    }
  }
  if ($n.end -and -not $n.start) { $errors += "${where}: end ohne start" }
  if (-not $n.title -or -not ($n.title.PSObject.Properties | Where-Object { $_.Value })) { $errors += "${where}: title fehlt" }
  elseif (-not $n.title.en) { Write-Warning "${where}: kein englischer Titel (Fallback für andere Sprachen)" }
  if ($n.link -and $n.link -notmatch '^https://') { $errors += "${where}: link muss mit https:// beginnen" }
  if ($n.translate -and $n.translate -notin 'de','en','zh','ru','ar') { $errors += "${where}: translate muss de, en, zh, ru oder ar sein" }
  if ($n.image) {
    if ($n.image -notmatch '^[A-Za-z0-9_-][A-Za-z0-9._/-]{0,119}$' -or $n.image -match '\.\.' -or $n.image -notmatch '\.(jpe?g|png)$') {
      $errors += "${where}: image muss ein Pfad wie images/name.jpg sein (nur .jpg, .jpeg, .png)"
    } elseif (-not (Test-Path (Join-Path 'news' $n.image))) {
      $errors += "${where}: Bild news/$($n.image) nicht gefunden"
    } elseif ((Get-Item (Join-Path 'news' $n.image)).Length -gt 2MB) {
      $errors += "${where}: Bild news/$($n.image) ist größer als 2 MB"
    }
  }
}
if ($errors) { $errors | ForEach-Object { Write-Host "::error::$_" }; exit 1 }
Write-Host "news.json ist gültig: $i Einträge."
