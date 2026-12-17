# Working in this repo

## Who does what

**Main session (Opus 5.5):** plan, delegate, read results, sign off. For anything beyond a small change it does not search the code or edit files itself.

| Step | Who | Gets back |
|---|---|---|
| Find where something lives, how it is wired, who calls it | `explorer` (Haiku, read-only) | summary under 200 words, every claim with `file:line` |
| Make the change | `fixer` (Sonnet) | `git diff` and the verbatim check output |
| Look for regressions in callers and uses | `checker` (Sonnet, read-only) | `REGRESSION` / `RISK` / `CLEAN` with `file:line` |

One issue per `fixer` run. Several independent issues: several `fixer` runs, then one `checker` run over the combined diff.

### Small changes: the main session does them directly

Subagents start cold and re-read files, so for small work they cost more than they save. The main session edits directly when **all** of these hold:
- one file (or one file plus its generated twin, e.g. `texts.json` and `Strings.cs`),
- the place is already known (no searching across the repo),
- a few lines, roughly up to 20,
- nothing other code relies on changes: no signature, return value, shared default, endpoint, config key or text key that others use.

Typical: a text or translation, a CSS value, a news entry, docs, a constant used in one place, a one-line bug fix next to code already read.

The checks still apply: the Edit hook reports failures straight back to the main session. Before calling it done, run `bash .claude/hooks/run-tests.sh manual` once and read its output (for docs, news and other files the hook skips, there is nothing to run). No `checker` needed for these.

When in doubt, or as soon as a "small" change grows past these limits, switch to the subagents.

## Checks reach the main session raw

`.claude/hooks/run-tests.sh` runs the checks (see below):
- after every Edit/Write: a failure goes straight back to whoever edited, raw;
- every time a subagent returns: the checks run again from scratch and their **raw output** goes to the main session, as a hook message under the subagent's result. A failure arrives as a blocking hook error, a pass as added context with `git status --short`.

The subagent's own words about tests are not evidence. Only that hook output is.

## Sign-off

The main session may call a task done only when, after the **last** change:
1. the check output it received (hook message, or its own `run-tests.sh manual` run for a small change) shows exit 0 with no `NOT RUN` line, and
2. for subagent work: `checker` reported `CLEAN`, or every `RISK` was answered on purpose.

Otherwise it says what is still open. "Should work", "tests pass" from a summary, or a check that did not run are not done.

Run the checks by hand: `bash .claude/hooks/run-tests.sh manual` (log in `.claude/state/last-test.log`).

## Checks in this repo

`tools/i18n/gen.py --check` (Strings.cs matches texts.json) and `dotnet build ROECommunityLauncher.sln -c Debug -p:EnableWindowsTargeting=true`. Needs Python and the .NET SDK (net11.0-windows) on PATH, otherwise the script reports `NOT RUN` and fails on purpose. Only edits to `.cs`, `.xaml`, project files and `tools/i18n/` trigger it; news and docs do not.

After changing `tools/i18n/texts.json`, regenerate `Strings.cs` with `python tools/i18n/gen.py`. Tags and releases are set by the maintainer only.
