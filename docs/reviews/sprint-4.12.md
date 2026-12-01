# Sprint 4.12 review: WPF leak detectors (optional)

Reviewed 2026-11-30 against sprint-4.11 by all four reviewers, once the 7 tasks were in. Findings that overlap are listed once, under the
highest severity. Moderates decided autonomously (phase 4 autonomy): fixed, or deferred where said.

## High

- H1 (gc-specialist) Each WPF detector counted every reachable holder, and a live, wanted registration keeps the same holder as a
  leaked one: a OneWay binding to a plain source on an open window, an items control on screen over a `List<T>`, a handler added on
  Loaded and removed on Unloaded while the element is shown. With a threshold of 10, a data-heavy WPF app would have its healthy UI
  reported as leaks, and the clean run could not catch it, since it swapped in notifying types instead of keeping look-alikes.
  Fixed: a detector counts an object only when WPF's holders alone keep it: reachable from the roots, but not by a walk that avoids the
  holders (`Reachability.ComputeAvoiding`: the value-changed records and each descriptor's `_valueChangedHandlers` table; the view
  records; the change trackers and the descriptors' `_trackers` tables). LeakyWpf has `--live`: the same patterns N times, still in use
  in a host that stays alive, beside the leaks in both runs. Tests: `Acceptance_each_wpf_leak_is_detected_with_its_known_answer` (300
  leaked and 300 live of each: exactly 300, one row each), `Acceptance_no_wpf_detector_fires_on_the_clean_run` (with its 300 live of
  each), and the unit tests' live look-alikes in each detector. The re-check found one more live pattern the value-changed detector
  counted: a helper made per shown element that only its handler keeps (a watermark helper). Fixed again: a handler counts only when
  its element is gone from the app, whatever keeps its subscriber; `--live` adds N such helpers, and the acceptance still counts exactly
  300. Status: Fixed.
- H2 (support-engineer; gc-specialist, Low) "Applies" rested only on a type's module file name being WindowsBase.dll, which the loader
  may not record (a single-file app, a gcdump without module names): a WPF app could be told it did not load WPF, and the log only
  repeated that sentence. Fixed: a snapshot applies when one of its types comes from WindowsBase.dll or is named as one of WPF's own
  (the dispatcher, dependency properties, the weak event table, the three holders); the reason says how many types were checked and how
  many had no module name, and gives a next step. Test: `The_wpf_detectors_do_not_apply_to_a_process_without_wpf_and_the_others_always_apply`
  (a single-file graph with no module names applies). Status: Fixed.
- H3 (support-engineer; senior-dev, Moderate; gc-specialist, Low) The value-changed detector read at most 64 handlers per tracker and
  dropped the rest silently, though one long-lived element watched by many subscribers is one tracker; a target not in the snapshot was
  counted as its element, and the basis said none of this. Fixed: the cap is 1,024, a list cut is counted (trackers and handlers not
  read) in the basis and said in the answer's note; a target not in the snapshot is unread, never the element; handlers on a static
  method or a cached lambda are counted by their element and said. The re-check found a target that could not be read still taken for
  a static method (a null from a failed read). Fixed again: the detector reads a delegate's target three ways (an object, a static
  method, unreadable), a list item it could not read is unread, and a tracker with an unread handler is unread (in whole or in part)
  in the answer's Unread. Test:
  `A_handler_list_longer_than_the_cap_is_read_in_part_and_said_and_a_target_not_in_the_snapshot_is_unread` (1,100 handlers, a target
  not in the snapshot, a target that cannot be read). Status: Fixed.

## Moderate

- M1 (solution-architect, support-engineer) `inspect <name> --format json` for an inspection that does not apply wrote `Count: 0` and
  `Bytes: 0`, and `--format csv` a lone `Type` header: both read as "0 found" by a script. Fixed: JSON writes `Count` and `Bytes` null (as
  the summary does) beside `NotApplicable`; CSV writes a `NotApplicable` column with the reason. Test: `DetectorTests` (the CLI test).
  Status: Fixed (decided autonomously).
- M2 (senior-dev; solution-architect) Wpf.json's roots were checked by no test. Fixed: the raw ClrMD test reads each root (a static, or
  a thread static on its live thread, `DumpAnalysis.ReadThreadStatic`) and finds its item type reachable from it. Status: Fixed
  (decided autonomously).
- M3 (senior-dev) The multicast path of a tracker's handlers (an invocation list) was never tested: the fixture adds one handler per
  element and the fake reader could not read arrays. Fixed: the fake reads arrays; unit tests with two handlers of one subscriber and with
  a list over the cap. Status: Fixed (decided autonomously).
- M4 (senior-dev) `set --inspection wpf-... --row 0` on a dump without WPF said "The inspection has 0 rows; there is no row 0". Fixed: the
  set resolver refuses with "{Title} does not apply to this snapshot, so it has no rows: {why}". Test:
  `An_inspection_that_does_not_apply_answers_why_with_no_rows_never_zero_found`. Status: Fixed (decided autonomously).
- M5 (support-engineer; gc-specialist, Low) A null field and a failed read were both "unreadable": a record that stopped watching (a null
  source) fed the Unread count, and a run of only such could be refused as a layout change. Fixed: the detectors read a holder's
  references as an object, null (let go, left out) or unreadable; only failed reads are unread. Test: the binding unit test's released
  record. Status: Fixed (decided autonomously).
- M6 (support-engineer) The basis did not say whether the holder type was there at all, how many holders were unreachable, or which
  collection types were left out as notifying. Fixed: each basis gives the holder type's census (absent, or its objects and the
  unreachable ones left out), the live ones left out, the notifying or binding-list types and those whose interfaces could not be read,
  by type. Status: Fixed (decided autonomously).
- M7 (support-engineer; solution-architect, Low) "This process did not load WPF" claimed more than was measured and gave no next step.
  Fixed: "No object in this snapshot is of a WPF type ({n} types checked ...), so this detector has nothing to look at. If the app uses
  WPF, capture a full dump after its first window has opened; if it still says this, report it with HeapScope's log." (a draft in
  info-text.md). Status: Fixed (decided autonomously).
- M8 (support-engineer; senior-dev, Low) "Scanned N, left out M" mixed units: holders scanned, objects left out. Fixed: both count
  holders (left out: those behind no reported row); the objects under the threshold are their own clause. Status: Fixed (decided
  autonomously).
- M9 (solution-architect) Peer review 4.5 M12 has two halves: "applies", and capabilities beyond snapshots (platform and environment
  requirements for features and lessons). Only the first was built. Fixed in the docs: M12 is partly resolved; its other half is a
  Backlog item naming M12, and snapshots.md 5.2 and the ADR-020 amendment say "applies" is a rule of inspections only. Status: Fixed
  (decided autonomously).
- M10 (solution-architect) LeakyWpf's build on Linux was never tried, and CI's Linux test run would build it through the integration
  project. Fixed in part: the integration project references it on Windows only, so no Linux job builds it; the solution still lists it
  (Windows targeting), and a solution build on Linux stays unverified until claude-dev-3 exists (CI's Linux job builds projects, not the
  solution). Status: Fixed in part (decided autonomously).
- M11 (solution-architect) The docs lagged: ARCHITECTURE.md's layout had no LeakyWpf, snapshots.md 5.2 did not know "applies", the ADR
  index line lacked 4.12's amendment, DEVELOPER.md's fixtures had no LeakyWpf. Fixed in each. Status: Fixed (decided autonomously).
- M12 (gc-specialist) `ReadInterfaces` answers an empty list when a type's metadata is missing, which the collection detector read as
  "does not notify". Fixed in the detector: an answer without IEnumerable (which every bound collection has) is no answer, so the type is
  not checked and is said. The loader is unchanged. Test: the collection unit test's type with no metadata. Status: Fixed (decided
  autonomously).
- M13 (gc-specialist) `ReadInterfaces` can throw for an odd generic or mismatched metadata, which failed the whole detector. Fixed: the
  read is guarded as `TypeInterfaces` guards it, and the type is not checked. Status: Fixed (decided autonomously).
- M14 (gc-specialist) WPF also watches an IBindingList (a DataView, a BindingList) through its own events; such a collection was counted
  with a fix that said to use ObservableCollection. Fixed in part: binding lists are left out and counted in the basis (precision over
  recall); what WPF keeps for them is deferred to the Backlog. Test: the collection unit test's DataView. Status: Fixed in part (decided
  autonomously).
- M15 (gc-specialist) A non-capturing lambda handler has the cached `<>c` singleton as its target, so every element's handler was one
  subscriber that never reached the threshold; a shared live subscriber hid the elements it kept the same way. Fixed: a cached lambda's
  handler counts as a static one (its element, under the element's type), and a handler whose subscriber the app reaches counts the
  element it keeps under the subscriber's type. Test: `Value_changed_handlers_count_what_only_wpf_keeps_by_the_handlers_type_and_a_cached_lambda_by_its_element`.
  Status: Fixed (decided autonomously).
- M16 (gc-specialist) The holders and their roots were verified on .NET 10's WPF only; on .NET 8, whose thread statics are not reported
  as roots, a failure to read them would make the view records look unreachable and answer "0 found" without an Unread. Deferred to the
  Backlog (decided autonomously): LeakyWpf multi-targeted to net8.0-windows and net9.0-windows with the acceptance run per runtime.
  Status: Deferred.
- M17 (support-engineer, gc-specialist; found in the re-check of H1) The walk that avoids the holders depends on finding WPF's tables: a
  descriptor whose `_valueChangedHandlers` could not be read, or no `Dictionary<DependencyObject, PropertyChangeTracker>` found, left a
  table the walk passed through, so leaked objects were left out as "live" and the answer was a clean "0 found". Fixed: a binding record
  whose descriptor or table could not be read is unread; with no tracker table found, every tracker is unread; both bases say how many
  tables were avoided. Test: `Without_the_descriptor_table_no_tracker_is_checked_and_a_binding_without_its_table_is_unread`. Status:
  Fixed (decided autonomously).
- M18 (gc-specialist; found in the re-check of H1) A value-changed row could mix types: "App.ThemeService, 10, 1,500 bytes" counted ten
  Image elements under the service's type. Fixed: a subscriber WPF alone keeps is a row of its own type; otherwise the element is, under
  its own type, with who watches it as the detail ("by App.ThemeService"). Status: Fixed (decided autonomously).
- M19 (support-engineer; found in the re-check of H3) A tracker read in part (one of its handlers unread) counted as a whole unread
  tracker, so a snapshot where every tracker lost one handler was refused as "checked nothing", discarding what was found, and the note
  said trackers were not checked when most of their handlers were. Fixed: only wholly unread trackers (or all, with no tracker table) are
  unread; the rest is said in handlers in the answer's note. Test: the cap test's tracker read in part. Status: Fixed (decided
  autonomously).

## Low

Listed only (DEVELOPER.md 10).

- L1 (senior-dev, solution-architect, support-engineer) `DoesNotApply` puts the reason in `Note` too, so `inspect <name>` prints it twice
  (stderr and stdout) and the JSON carries it twice.
- L2 (senior-dev, solution-architect) The `inspect` help names neither the 3.5 detectors nor the WPF ones, and its exit codes do not say
  that "does not apply" exits 0.
- L3 (senior-dev, solution-architect) `InspectionTileViewModel.IsApplicable` is bound by no view; the tile styles "does not apply" as
  "unavailable".
- L4 (senior-dev) The detectors' loops checked the cancellation token only while listing the holders. (The rewrite for H1 checks it every
  1,024 holders.)
- L5 (senior-dev) The acceptance test asserted the row count inside its loop, before collecting every detector's misses. (The rewrite for
  H1 adds it to the misses.)
- L6 (senior-dev) `WpfLeaks.Names_` has a trailing underscore; `Listed`'s summary named a detail it did not print (gone with the rewrite).
- L7 (senior-dev) No WPF gcdump is tested; `InspectionsTests` still says "the 2.6 detectors are the leak kind".
- L8 (support-engineer) `Provenance` writes `NotApplicable` by length only, not in full as `Unavailable`.
- L9 (support-engineer) The user guide's WPF bullet does not say that x:Name leaks are not detected.
- L10 (solution-architect) `InspectionInfo` holds two reason strings that must never both be set; each front end works out the state.
- L11 (solution-architect) `NotApplicable(HeapGraph)` sees the graph only, not `SnapshotInfo` (the runtime version, loader facts).
- L12 (solution-architect) Only the WPF detectors use "applies": a console app without dependency injection still gets "Undisposed service
  scopes: 0 found".
- L13 (solution-architect, gc-specialist) "Applies" scans the type table for every detector and every list and run.
- L14 (solution-architect) Wpf.json's description said nothing of the fixture's own kept the leaks, though the x:Name host is the
  fixture's (reworded with the `--live` change).
- L15 (gc-specialist) The binding row's "bindings" counted watched properties (one record per source and property); renamed "watched
  properties" with the rewrite.
- L16 (gc-specialist) The fixture dumps after one GC and settle cycle; WPF's view and weak event cleanups run on timers after GCs.
- L17 (gc-specialist) The collection detector reads interfaces through the reader instead of the worker's per-snapshot interface table.
- L18 (gc-specialist, solution-architect) No timing or memory measurement of the WPF detectors in budgets.md: each runs its own walk
  that avoids its holders (about 5.25 bytes per object reserved, some 300 MB on the Medium dump's 57.5 million objects), measured
  nowhere yet; the 4.7 amendment's list of larger reservations does not name them.

Found in the re-check of the fixes:

- L19 (senior-dev) `Census` loops over every object without checking the cancellation token.
- L20 (senior-dev) `KindOf` catches reader exceptions inside Analysis, against "catch only at boundaries".
- L21 (senior-dev) `KindOf` says three states with a `string?` (null, empty, a name).
- L22 (senior-dev, solution-architect) Wpf.json records the thread static roots as `StaticField`, and the test picks the read by a name
  rule of its own.
- L23 (senior-dev) The set resolver checks "does not apply" after the cached table lookup and a possible run again.
- L24 (solution-architect) The runner's note on unchecked roots says objects "may not all be counted"; for the walk that avoids the
  holders a missing root of the app's could count one more.
- L25 (solution-architect) code-map.md says "applies when the snapshot holds a WindowsBase object" without WPF's type names.
- L26 (gc-specialist) `ReadInterfaces` still answers a partial list when only some modules of a type's base chain have metadata.
- L27 (gc-specialist) A closure handler's row is named after the compiler's display class.
- L28 (gc-specialist) An item on a binding path built on each read (held weakly by the engine) could leave a live binding's record kept by
  the record alone.
- L29 (gc-specialist) With H1's rule, a long-lived element that piles up handlers of subscribers that should have gone (the main window
  watched by closed views' view models) is not reported: an accumulation rule per live element, like the event handler detector's, would
  find it (Backlog).
- L30 (gc-specialist) An `_invocationCount` of 0 or less adds no target, so its tracker is neither counted nor unread.
- L31 (support-engineer) A missing `_methodPtrAux` is taken as an instance delegate while a missing `_target` is unread; the choice is not
  written down.
- L32 (support-engineer) A null `_pd` or `_valueChangedHandlers` is counted as unreadable, not as let go.
- L33 (senior-dev) The cap test proved the cut is said, not that the read stops at the cap (since given 1,100 real handlers).
- L34 (support-engineer; found in the re-check of M19) With trackers both unread and read in part, the note says it twice in two units
  (the runner's trackers, the detector's handlers on "elements", which are trackers, one per element and property).

## Measurements and runs

- The spike (2026-11-27, .NET 10.0.15 WPF, 300 of each): every leaked object reached through the holder each detector reads (paths with
  `paths --expand`); field names read with `object` and `referrers` (recorded in Wpf.json's notes).
- The WPF acceptance with `--live`: 300 leaked and 300 live of each pattern (and 300 live helpers kept only by their handler); each
  detector reports one row of exactly 300; the clean run (the live ones only) reports none.
- The detectors ran on the spike dumps through the CLI in under 0.1 s each (300 holders).

## Confirmations

Each fix went back to the reviewer that raised it (the same agent, resumed with the finding and the change):

- senior-dev: M2, M3, M4 and its handler-target Moderate (merged into H3) confirmed.
- solution-architect: M1, M9, M10 (in part, as recorded), M11 confirmed.
- gc-specialist: M12 to M15 confirmed in the first round; H1 not, for the value-changed detector (a helper per shown element), fixed
  again and confirmed in the second round, with M17 and M18.
- support-engineer: H2, M1, M5, M6, M7, M8 confirmed in the first round; H3 not (an unreadable target taken for a static method), fixed
  again and confirmed in the second round, with M17; M19, raised then, fixed and confirmed in a third round.

## Markdown sweep

After the fixes, every tracked Markdown file was read against the code (past reviews and closed sprint sections left as written).
Changed by the sweep:
- docs/architecture/code-map.md: "applies" by WPF's own type names too (L25).
- docs/adr/ADR-020: the 4.12 amendment's first sentence agreed with its own rule on type names.
- fixtures/KnownAnswers/README.md: `wpf` under roots and detections, its roots' exception to "the only retainers" (the live
  look-alikes share them), and LeakyWpf on net10.0-windows only.
- docs/architecture/security-privacy.md: LeakyWpf among the fixtures CI dumps.
- docs/architecture/worker-memory.md: the WPF detectors' 5.25 bytes per object.
- THIRD-PARTY-NOTICES.md and docs/ARCHITECTURE.md section 14: package versions stale from before this sprint (Microsoft.CodeAnalysis.CSharp
  5.12.0, Microsoft.Extensions and System.IO.Hashing 10.0.15, Avalonia 12.1.6, System.CommandLine 2.0.15), checked against
  Directory.Packages.props.
- docs/design/refactor-analysis.md: inspection applicability done in 4.12 (`IInspection.NotApplicable`).
- docs/research/dotmemory-ux.md: the WPF detectors exist since 4.12, x:Name deferred.
Left for the owner: README.md's list of leak detectors (approved text) does not name the WPF ones. No em or en dash in any changed
file.

## Gate at close

Pass on 2026-11-30: Debug and Release with 0 warnings, 2,438 tests, the fixture capture (the known answers run in CI).
