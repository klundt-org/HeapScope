# Sprint 5.2 review: .NET 11, staying on .NET 10

Reviewers: solution-architect, senior-dev, gc-specialist, support-engineer (2026-12-23), on the sprint's changes against `develop`.
Each reviewer confirmed the fixes of its own findings in the code (2026-12-24) and found no new High or Moderate defect.
The owner granted the sprint autonomy through its merge: Moderate findings take their recommended decision, marked "decided
autonomously".

## High

- H1 (support-engineer; gc-specialist as a Low) The log said how many suspended calls could not be named, never why, while the refusal
  says HeapScope's log has what was probed. Support could not tell a moved field from memory the dump lacks. Fixed:
  `ReadSuspendedMethod` answers why it could not (no DiagnosticIP in the metadata, no or a null ResumeInfo, resume info not in the dump
  or without an address, an address in no method, a method without a name), the basis counts by reason, and the parameters name
  `ResumeInfo.DiagnosticIP`. Test: `Suspended_calls_of_a_type_without_a_module_are_counted_and_the_unnamed_say_why`. Status: Fixed.
- H2 (gc-specialist, reasoned, to be confirmed) A runtime async method awaiting a state machine method through an interface could leave a
  thunk's continuation beside the box, both under one method's name, so one waiting call would count twice. Measured, not so: a probe on
  11.0.1 with 10 calls each of six shapes (an interface to a state machine, to runtime async and to a plain Task method; direct to
  both; generic through an interface), cold and after 120,000 warm-up rounds, with and without tiered PGO, had exactly 10 boxes or
  continuations per method and none for a thunk or for the plain method. The reviewer confirmed it for `Task` and
  `Task<T>` and asked for `ValueTask`: measured too, cold and warm (an interface to a state machine, a pooled one, runtime async and an
  `IValueTaskSource`, and direct), with the same result. Recorded in ADR-034. Status: Refuted by measurement.

## Moderate

All decided autonomously: fix now.

- M1 (solution-architect, senior-dev) A runtime async row paired the continuation's type with the method's module, a type that does not
  exist, so "Show in dominator tree" said other objects hold them all, unchecked. Fixed: such a row names no type, and the menu item is
  off for any row without a type or an object. Tests: `A_row_of_no_type_or_object_cannot_be_shown_in_the_tree`, and
  `Suspended_runtime_async_calls_are_named_by_their_method_and_those_that_cannot_be_are_unread`. Status: Fixed.
- M2 (senior-dev, gc-specialist, support-engineer) A continuation type without a module was dropped, "0 found" again. Fixed: read, and
  the types left out as another module's are in the basis. Test: as H1's. Status: Fixed.
- M3 (support-engineer, gc-specialist; solution-architect as a Low) An invocation list of no known layout, or one that points at no object,
  read as a single delegate in the event and timer detectors (and, for .NET 11's field, in the WPF one), and no log said which layout was
  read. Fixed: such a list is unread in all three, and their bases count the delegates by layout (`DelegateLayouts`). Tests:
  `Delegates_of_no_known_layout_are_unread_never_subscribers_or_static_methods`,
  `A_list_that_is_no_object_of_the_dump_is_unread_in_both_layouts`. Status: Fixed.
- M4 (solution-architect, support-engineer) The event, timer and WPF value-changed detectors count differently on .NET 11 under their old
  rule versions. Fixed: raised to 2, 2 and 3. Status: Fixed.
- M5 (gc-specialist) The search for .NET 11's number of tables took numbers below the heap count, which could call a walk of one table
  whole, and was not tried when a place equal to the heap count only turned the walk on. Fixed: larger numbers only, and tried whenever no
  heap count ends the walk; the choice is a function of its own (`HandleTables.Choose`). Test:
  `The_heap_count_is_taken_first_then_a_larger_number_and_never_a_smaller_one`. Status: Fixed.
- M6 (support-engineer) An `Unknown` walk that ended before the processors gave no reason, nor did the line say whether the number found was
  the heap count. Fixed: both are said. Status: Fixed.
- M7 (solution-architect) Running on .NET 11 was a promise checked once, by hand. Fixed: `build/check-roll-forward.sh` runs the CLI and its
  worker on .NET 11 on a fixture's dump in CI (Windows and Linux) and checks in the logs that both did; it fails when asked for a version
  that is not there. Status: Fixed.
- M8 (senior-dev) Nothing checked that the .NET 11 fixture is runtime async, so a compiler that ignored the attribute would leave the
  feature untested. Fixed: `The_detector_fixtures_hold_their_known_items` checks it with ClrMD alone. Status: Fixed.
- M9 (senior-dev) The multicast test would pass if the count were ignored. Fixed: the slot past the count holds a live delegate.
  Status: Fixed.
- M10 (support-engineer) A cache of a .NET 11 Server GC dump from before 5.2 keeps its refusal, and its note did not say that a rebuild now
  helps. Fixed: the note says so (a draft for the owner), and the release notes will. Test:
  `Handles_an_older_version_could_not_check_on_net11_are_said_to_be_worth_a_rebuild`. Status: Fixed.
- M11 (support-engineer) `docs/architecture/logging.md` did not describe the sprint's logging. Fixed. Status: Fixed.

## Low

Listed, not fixed, unless the Markdown sweep or a fix above covered them (marked).

- L1 (solution-architect, support-engineer) `WorkerHostOptions.cs:141,148` still say to install .NET 10.
- L2 (solution-architect, senior-dev) `SPRINTS.md` named the wrong script for task 1 (corrected in the sweep).
- L3 (solution-architect) The ADR index, `graph-format.md`, DEVELOPER.md's prerequisites and ADR-020 lacked 5.2 (corrected in the sweep).
- L4 (solution-architect) `ClrMdDumpLoader`'s version history does not say why 5.2 added no version.
- L5 (solution-architect) .NET 10's opt-in runtime async can still read as "0 found": its frames may be of another type.
- L6 (support-engineer, gc-specialist) "reachable async state machines" in the not-checked sentence also covers runtime async calls.
- L7 (support-engineer) A handle walk with no handle to test with says "none of N places"; several places that qualify are not all listed.
- L8 (support-engineer) The log's header does not say that the program rolled forward, only the .NET it runs on.
- L9 (support-engineer) `heapscope-cli --version` does not say the .NET it runs on, and SUPPORT.md does not ask for it.
- L10 (support-engineer) The CLI's README says "not tested on macOS" and, below, that it awaits validation on a Mac.
- L11 (senior-dev) `test.sh` expands an empty array, an error in bash before 4.4 (macOS's own).
- L12 (senior-dev) `update-notices.cs` skips prerelease versions, rewrites all of ARCHITECTURE.md rather than section 14, and does not say
  that headings with a version are left to a person.
- L13 (senior-dev) The fixtures' usage comments lacked `PendingRuntimeAsync` (corrected with the docs).
- L14 (senior-dev) `AsyncMethods.FrameMarker` could be named for the continuation prefix; a method waiting in two layouts shows the first.
- L15 (gc-specialist) A probe of a handle place costs a whole walk, whatever is taken of it; only the number of walks is capped.
- L16 (gc-specialist) The ResumeInfo pointer is read as 8 bytes, so every call of a 32-bit dump would be unread.
- L17 (gc-specialist) On .NET 11 each delegate costs a failed read of the older field first.

## Markdown sweep

Every tracked Markdown file searched for the runtimes tested, the tool's .NET, the scripts, the rule versions and dashes. Changed: README,
INSTALL, the CLI's README, trial.md, ARCHITECTURE, DEVELOPER, BACKLOG, SPRINTS, code-map, logging, graph-format, info-text, the ADR index and
ADR-002, 010, 020, 034 and 039, and the known answers' README. THIRD-PARTY-NOTICES.md matches the packages (`build/update-notices.cs`
changes nothing). The other files needed no change.

## Gate

2,481 tests, 0 warnings. The first run on the final code had one failure, the churn sample's `diff`, whose worker did not start within 30 s,
most likely because another project's job had taken the machine's memory at that moment: the tests after it slowed the same way (7 s to 168 s).
The rerun is in the sprint's pull request.
