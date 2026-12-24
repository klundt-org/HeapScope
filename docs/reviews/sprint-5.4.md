# Sprint 5.4 review: An easy first run

Reviewers: solution-architect, senior-dev, gc-specialist, support-engineer (2026-12-24), on the sprint's changes against `develop`.
The owner granted the sprint autonomy through its merge: Moderate findings take their recommended decision, marked "decided
autonomously". Each reviewer confirmed the fixes of its own findings in the files (2026-12-24), and no new High or Moderate was found.

## High

- H1 (senior-dev) A comment in `Styles.axaml` cited a sprint, which `SourceCommentTests` refuses. Fixed: the reason stays, the number is gone.

## Moderate

All decided autonomously: fix now, unless said otherwise.

- M1 (senior-dev) The new tab header took the tabs' names from screen readers. Confirmed by a test that failed before the fix. Fixed: the
  style sets the name from the header. Test: `A_screen_reader_hears_a_tab_by_its_header`.
- M2 (solution-architect) A fault of winget or of GitHub's machine would have stopped a release, whose tag cannot move. Fixed: in a release
  run the winget step only warns, and the checklist sends nothing to Microsoft after a warning; in CI it still fails. The step has a time limit,
  so a winget that hangs does not stop a release either (found when the fix was confirmed).
- M3 (solution-architect, support-engineer) `winget upgrade` was promised in the draft text and never tried. Fixed: `check-winget.sh` installs an
  older version, upgrades it, and checks that the PATH and the folder are the new ones. It found a real fault: winget 1.11 takes HeapScope off
  the PATH on an upgrade (microsoft/winget-cli issue 6461). The manifest now has the old version removed first.
- M4 (senior-dev, support-engineer) `check-winget.sh` could stop with no message when nothing was on the PATH, and printed no log on a failure.
  Fixed: as in `check-tool.sh`.
- M5 (solution-architect) DEVELOPER.md, the code map and both workflows' headers did not mention the new checks. Fixed.
- M6 (support-engineer) A log called a run with `dnx` a source build. Confirmed. Fixed: `RuntimeEnvironment.DescribeBuild` names it. Tests:
  `A_run_with_dnx_is_told_from_a_source_build`, and `check-tool.sh` looks for it in the log.
- M7 (support-engineer) `dnx` takes `--yes` for itself, so `dnx HeapScope.Cli purge all --yes` only asked again. Confirmed. Fixed: the docs give one
  form, `dnx HeapScope.Cli -- <command>`, which passes every option on.
- M8 (support-engineer) Only INSTALL.md said what to type where HeapScope says `heapscope-cli`. Fixed: README, the nuget.org page, SUPPORT.md and
  the bug form say it too.
- M9 (support-engineer) The winget draft left out settings lost by an upgrade, and dumps left behind with no command to delete them. Fixed in the
  draft (docs/design/info-text.md); it goes into the docs once Microsoft has accepted the package.
- M10 (gc-specialist) The README's first picture showed a false positive: an array of fixed length under "Growing static collections". Fixed: the
  picture shows the event handler leak, and the demo data has few publishers. The detector itself: deferred to the backlog.
- M11 (gc-specialist) The "why alive" picture explained a framework type and named an innocent holder. Fixed: it explains the leaked subscribers.

## Low (listed, not fixed)

- L1 No upkeep rule for a table row whose version is never published, and `/close-sprint` reads the table as proof of a release (the
  checklist now says to remove the row).
- L2 `check-winget.sh` runs wherever `CI=true` is set, which a developer may set by hand.
- L3 In `check-winget.sh`, a failed PowerShell reads as "not on the PATH" after the removal.
- L4 `ReleaseWorkflowTests` does not require the winget step.
- L5 `dnx` is checked with `worker info` only, and no test runs the README's walk-through.
- L6 No test says that every tab's header is a plain text.
- L7 The clipped tab itself is seen only in the running app; `TabTests` proves the reserved width (its comment says so now).
- L8 The Live picture's fixture forced a full collection on every request (changed with M10 and M11, since the pictures were made again).
- L9 `heapscope-cli --version` does not say how HeapScope was installed; a zip and winget differ only by the folder.
- L10 The sample prints its next commands as `heapscope-cli ...`, also when `dnx` runs it.

Corrected as documentation: the quick look writes `sample.dmp`, not the `app.dmp` of the next step; it names the systems it is for; it stops the sample by
its id; INSTALL.md says what to do when `dnx` is not found, and a broken sentence there is whole; SUPPORT.md names the program's folder.

## Markdown sweep

Every tracked Markdown file was searched for the names, commands, versions and scripts this sprint changed. Changed: README.md, INSTALL.md, SUPPORT.md,
RELEASE-NOTES.md, the CLI's README and package notes, docs/BACKLOG.md, DEVELOPER.md, SPRINTS.md, trial.md, sprints/phase-5.md, ADR-039,
code-map.md, logging.md and design/info-text.md; also two issue forms. The others needed nothing. No new third-party package.

## Gate

2026-12-24: pass, 0 warnings, 2,516 tests. The known answers were not compared on this machine, which has no jq; CI compares them.
