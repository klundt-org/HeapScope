# Sprint 5.5 review: Memory checks in builds

Reviewers: solution-architect, senior-dev, gc-specialist, support-engineer (2026-12-25), on the sprint's changes against `develop`.
The owner granted the sprint autonomy through its merge: Moderate findings take their recommended decision, marked "decided
autonomously".

## High

- H1 (support-engineer) `docs/memory-check.yml`: a count such as `5,000` sent no request at all, and the check passed for ever. Fixed: the first
  step refuses a count that is no number, and every step runs with `pipefail`. Test: `check-memory-workflow.sh`, "no-number".

## Moderate

All decided autonomously: fix now.

The handle tables:
- M1 (solution-architect, senior-dev, gc-specialist) A table the dump does not have, or a gap in the list, was taken for the list's end, and a Linux
  core records no processors to compare with. Fixed: both leave a doubt, and so do fewer tables than heaps. Tests: `HandleTablesTests`.
- M2 (gc-specialist) A walk that gave no handle at all could be called complete. Fixed: in doubt, as before the sprint.
- M3 (support-engineer) When no place was the number of tables, the log did not say what each did instead. Fixed: up to five are named with
  their reason. Test: `The_place_of_the_number_is_found_without_a_walk_past_the_tables`, which also shows that no walk is asked to go past the
  tables (M4).
- M4 (senior-dev, solution-architect) CI checked the tables' marks on .NET 10 and 11 only, and the walk that did not end was seen on Linux, where the
  heavy tests do not run. Fixed: .NET 8 to 11 on both systems, with a time limit on Linux.
- M5 (support-engineer, solution-architect, gc-specialist) logging.md described the old log line. Fixed.

The memory check:
- M6 (senior-dev, support-engineer) A redirect, for example to a sign-in page, counted as an answer, so nothing was checked. Fixed: only a status
  from 200 to 299 does.
- M7 (senior-dev, support-engineer) After a failed request the app's own output was lost, and each failure looked the same. Fixed: each has its own
  message with a next step, and a last step shows the end of the app's output.
- M8 (senior-dev) A request that was never answered held the job until its time ran out. Fixed: 30 seconds for each.
- M9 (senior-dev) The tool's installation followed the user's `global.json` and `nuget.config`. Fixed: it runs outside the repository's folder.
- M10 (solution-architect) It installed the newest HeapScope of the day, so a release could change a team's builds. Fixed: the file names the
  version, `ReleaseNotesTests` keeps it at this repository's, and cli-output.md lists the options it uses as a contract.
- M11 (support-engineer) The run's summary looked like a result when nothing was compared, and left out what the comparison warned of. Fixed. Test:
  "no-size".
- M12 (gc-specialist) Objects that only wait for their finalizer counted as growth. Fixed: a capture before each one that counts lets them run.
- M13 (gc-specialist) "Twice the largest growth" as the limit would hide a leak the app already has. Fixed: the page tells a leak from noise first.
- M14 (gc-specialist) `diff --fail-on-growth` decided on incomplete captures. Fixed: it ends with 1. Test:
  `A_growth_check_does_not_decide_on_a_gcdump_that_missed_objects`.
- M15 (senior-dev, support-engineer, gc-specialist) The page looked for the growth in full dumps, which hold garbage. Fixed: gcdumps for what grew,
  a full dump for why.
- M16 (support-engineer) The page did not explain most failures. Fixed: a table of every step.

Found when the fixes were confirmed (2026-12-25; every fix above was confirmed by the reviewers that raised it, M8 after M17):
- M17 (senior-dev) An answer that broke off, or was not finished in 30 seconds, after a status of 200 counted as one. Fixed: curl's own result counts too.
- M18 (support-engineer, gc-specialist) The page looked for a gcdump's type name in a full dump, which names nested types differently. Fixed: it asks
  the gcdump, and says how to find the name in a full dump.
- M19 (support-engineer) The refusal of M14 left nothing in the log and did not say which snapshot was incomplete. Fixed: both do.

## Low

Listed only.

- L1 `kill "$watch"` in ci.yml fails a passed step if the watcher has already ended.
- L2 The handle tables' probes keep every handle where a count would do (about 76 MB at 1.9 million handles).
- L3 `HandleTables.Sort` does not look at the cancellation token.
- L4 The log does not say that the walk of the handles has begun, so a worker lost in it cannot be told from one lost elsewhere.
- L5 With no table counted, the log says as many tables as heaps were walked.
- L6 A list of more than 1,024 tables is reported as lists that disagree.
- L7 `HeapCountReader`'s 32-bit pointers have no test.
- L8 The workflow's checkout keeps its (read only) credentials.
- L9 `check-memory-workflow.sh` compares the actions' major versions with ci.yml, not their commits.
- L10 The note on an old cache in doubt says that this version can check it only for .NET 11.

Corrected as documentation: ADR-010 says why caches stay valid; the ADR index and titles name the new amendments; ADR-039 records the choice of a
file to copy; the page says that native memory does not count and what a gcdump holds; `check-handles.sh`'s comment.

## Markdown sweep

Every tracked Markdown file was searched for the names, commands, versions and log lines this sprint changed. Changed: README.md, RELEASE-NOTES.md, the CLI's README and
package notes, docs/BACKLOG.md, DEVELOPER.md, SPRINTS.md, USER-GUIDE.md, cli-output.md, memory-checks.md (new), sprints/phase-5.md, the ADR index, ADR-010, ADR-039,
code-map.md, graph-format.md, logging.md, design/info-text.md and the close-sprint skill. The others needed nothing. No new third-party package.

## Gate

2026-12-25: pass, 0 warnings, 2,520 tests. The known answers were not compared on this machine, which has no jq; CI compares them.
