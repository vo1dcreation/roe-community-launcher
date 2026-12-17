#!/usr/bin/env bash
# Checks für den RoE Community Launcher (C#/WPF): Texte (i18n) und ein echter Build.
# WPF baut auch unter Linux/macOS mit EnableWindowsTargeting; unter Windows ist der Schalter harmlos.

PY=$(command -v python3 || command -v python || true)

relevant() {
  case "$1" in
    *.cs|*.xaml|*.csproj|*.sln|*.props|*.targets|*/tools/i18n/*) return 0 ;;
    *) return 1 ;;
  esac
}

run_checks() {
  local rc=0
  if [ -z "$PY" ]; then echo "NOT RUN: python not on PATH (needed for tools/i18n/gen.py --check)"; rc=1
  else echo "\$ $PY tools/i18n/gen.py --check"; "$PY" tools/i18n/gen.py --check || rc=1; fi
  echo
  if ! command -v dotnet >/dev/null 2>&1; then echo "NOT RUN: dotnet not on PATH (install the .NET SDK)"; return 1; fi
  echo "\$ dotnet build ROECommunityLauncher.sln -c Debug -nologo -clp:NoSummary -v:q -p:EnableWindowsTargeting=true"
  dotnet build ROECommunityLauncher.sln -c Debug -nologo -clp:NoSummary -v:q -p:EnableWindowsTargeting=true || rc=1
  return $rc
}
# ---------- ab hier gleich in beiden Repos ----------
# Aufruf: run-tests.sh edit | agent | manual   (Hook-Eingabe als JSON auf stdin bei edit/agent)
#   edit   PostToolUse nach Edit/Write/MultiEdit: nur bei relevanten Dateien. Fehler -> Rohausgabe auf stderr, exit 2
#          (geht an den, der editiert hat, meist den fixer). Erfolg -> still.
#   agent  PostToolUse nach Task/Agent (ein Subagent ist fertig) in der Hauptsitzung: Checks frisch laufen lassen und
#          die ROHE Ausgabe an das Hauptmodell geben, nie eine Zusammenfassung. Fehler -> stderr + exit 2,
#          Erfolg -> additionalContext (JSON) mit Ausgabe und git diff --stat.
#   manual Für Menschen und Subagenten: Ausgabe auf stdout, Exit-Code der Checks.
mode="${1:-manual}"
cd "${CLAUDE_PROJECT_DIR:-$(git rev-parse --show-toplevel 2>/dev/null || pwd)}" || exit 1
input=""; [ "$mode" != manual ] && input="$(cat)"

if [ "$mode" = edit ]; then
  file="$(printf '%s' "$input" | grep -o '"file_path"[[:space:]]*:[[:space:]]*"[^"]*"' | head -n1 | sed 's/.*"file_path"[[:space:]]*:[[:space:]]*"//; s/"$//')"
  relevant "$file" || exit 0
fi

mkdir -p .claude/state
log=.claude/state/last-test.log
start=$(date +%s)
run_checks > "$log" 2>&1
code=$?
echo "[checks finished: exit $code, $(( $(date +%s) - start ))s, $(date '+%Y-%m-%d %H:%M:%S')]" >> "$log"

# Roh, aber begrenzt: bei sehr langer Ausgabe Anfang und Ende unverändert, dazwischen eine Markierung.
raw() {
  local n; n=$(wc -l < "$log")
  if [ "$n" -le 400 ]; then cat "$log"
  else head -n 80 "$log"; echo "[... $((n - 380)) lines cut here, full log: $log ...]"; tail -n 300 "$log"; fi
}

case "$mode" in
  manual) cat "$log"; exit $code ;;
  edit)
    [ $code -eq 0 ] && exit 0
    { echo "CHECKS FAILED after editing $file (exit $code). Raw output:"; raw; } >&2
    exit 2 ;;
  agent)
    if [ $code -ne 0 ]; then
      { echo "CHECKS FAILED after the subagent returned (exit $code). Raw output, not a summary:"; raw;
        echo; echo "\$ git status --short"; git status --short; } >&2
      exit 2
    fi
    ctx="CHECKS PASSED after the subagent returned (exit 0). Raw output:
$(raw | tail -n 60)

\$ git status --short
$(git status --short)"
    # JSON von Hand bauen (kein jq/python nötig): Backslash, Anführungszeichen, Tabs, Zeilenumbrüche escapen
    esc=$(printf '%s' "$ctx" | sed -e 's/\\/\\\\/g' -e 's/"/\\"/g' -e 's/\t/\\t/g' -e 's/\r//g' | awk '{printf "%s\\n", $0}')
    printf '{"hookSpecificOutput":{"hookEventName":"PostToolUse","additionalContext":"%s"}}\n' "$esc"
    exit 0 ;;
esac
