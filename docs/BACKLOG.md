# HeapScope backlog

Everything not planned into a sprint, by priority, moved here from [SPRINTS.md](SPRINTS.md) in sprint 3.8. Each item
names where it came from. When a sprint builds an item, the sprint removes it here and lists it under "Built since
listed" with its sprint.

## Built since listed

Outside a sprint:
- SkiaSharp's native library without Adobe's DNG SDK and Google's piex (High, from the 3.8 owner actions): built
  2026-10-30 (ADR-038; `skia-native.yml`, `build/skia-native.sh`, `build/check-no-dng.sh`).

Built in sprint 4.8:
- The memory the drop before the mapped switch did not return (from 4.7): a local of the frame that loaded the graph kept it alive
  through the collection, in the worker and in `load-dump` (budgets.md); the switch runs after that frame returns now. The 8 GB
  dump, measured again on 2026-12-01 (v4.12.0, claude-dev-2): 51 MB after the drop (1,866 MB in 4.7), the worker 44 MB (budgets.md).
- A snapshot note when a load kept its references in memory (F12), and the graph's columns split into private and file-backed
  bytes for the memory mode's log (F13; the choice still counts all the columns, review M4).
- A session document read during a save on Windows (the readers test, one run in five): read again briefly before "missing".
- The known flaky tests (M14): in 20 loops in a worktree of their own (2026-11-27), the readers test, CounterMonitor and both gcdump
  cancels never failed; the churn recording failed once (its `diff` ran past 2 min) and the load cancel three times (its 2 s
  criterion), all while 2 GB loads on the same machine took every processor, and loops 7 to 20 were clean with builds beside them.
  The churn test now ends at once with the reason when its recording stops, and the CLI monitor's rule run is 30 s.
  Sprint 4.9's last full run (2026-11-27) failed three that pass alone: the load cancel (2.7 s against 2 s), the sample's
  CLI start (no "Stop it:" within 60 s), and `StartFailureTests`, whose message left out the log folder: a run before it in the same
  test process had left its host's logger behind (found 2026-12-24, when it failed on PR #132; fixed, and those tests run one at a time).
- Built in sprint 5.1: a live recording that did not start in 30 s (the `RecordedRun` fixture of `AllocatedBetweenTests`, the
  churn test, `LiveWorkflowTests`; seen in the 4.6 gate and on PRs #101, #103, #112 and #114, all Windows) was most likely the
  test process too busy, not the target: the load reproduction failed only with the load inside the process that asks (2 of 10;
  not proven, see SPRINTS.md 5.1). Those tests now run alone (`LiveRecordingCollection`), and every start logs its steps. If one
  fails again in CI, its message has the steps: read which wait ran out, whether the target was alive, and how much of the
  processors the test process used and its thread pool (hints, not proof).
- A worker crash on Linux CI (2026-12-01, PR #106, once; its rerun passed): the CI step that captures the fixture on .NET 9 with
  the CLI and opens it saw the worker exit with SIGSEGV (exit code 139) at "Reading objects 100.0%", 1.2 s into the open. The
  change was help text only, so the crash is native (likely the DAC) and intermittent. If it recurs, keep the worker's log and
  the dump from the CI artifacts and find where it fails.

Swept in sprint 3.12:
- The intermittent dispatcher lag under load (from 0.3) and the worker's Server GC threads (from 0.3): traced (tasks 3 and
  6). No stall waited for a processor; the UI's own gen 0 and gen 1 collections were a quarter of the lag under load (a 64 MB
  gen 0 budget cut their total but doubled the longest pause, so it was dropped, review H2 and M2) and styles and templates most of the rest (prewarmed, task 4). The smoke gate's lag check stays at
  twice the 100 ms budget, as OS scheduling noise remains in it.
- The slower first load (from 3.10): traced and fixed (tasks 8 and R4; Medium from about 21 s to 13 s).
- UI cold start on Avalonia (from 0.3): measured (task 7); template preloading built (task 4).
- A seam in front of `DumpCapturer` (3.4 M13): task 11.
- A negative `gc-heap-size` sample: dropped and logged (task 10).

Swept in sprint 3.8:
- Trend analysis across more than two snapshots: built in 3.3 (`trend`, the Trend view).
- One capture per target at a time: built in 3.4.
- Monitoring timelines in `session.json` and reopening a past run: built in 3.4.
- Diff growth by generation (`--growth-of`) and the per-row gate (`--fail-on-growth-per-row`): built in 3.3.
- Deleting snapshots and sessions with their caches, and cleaning up old sessions: built in 3.4.
- Retained bytes in snapshot diffs: built in 3.3 (`diff --retained`).
- A type growth detector across two snapshots: built in 3.5.

Swept 2026-10-31:
- Object set queries, set retention of a namespace or an assembly, sets narrower than a type (2.4 M14) and detector
  rows opening the objects they counted (2.6 M24): built in 3.1.
- A type's objects in the dominator tree (2.4 M1): answered in 3.1 by a set's Dominators view.
- A set's other snapshot (3.1 M6): built in 3.3 (`ObjectSetSpec.Baseline`).
- Record allocations while monitoring: built in 3.4.
- Pinned objects per heap: built in 1.6 (the `fragmentation` inspection).
- A generic `VirtualRowList` and sorting by column name (`TypeSummarySort` retired): built in 1.4.

Sprint 3.10:
- Charts and data-named colors redrawn on a theme change (the 3.2 review's L14): built (ADR-040, `ThemeChangeTests`).

Sprint 3.11:
- The key file read that failed while another process moved the key into place (from the tests that failed now and then):
  built (`IndexCacheKey.LoadOrCreate`, `SignedCacheTests`).

## Open

Phase 4 is planned in [SPRINTS.md](SPRINTS.md); peer review 4.5 added sprints 4.6 to 4.9 to it.

**After the outside trial** (owner, 2026-12-23: the order to consider them in, unless the trial's answers change it)
1. The whole process (M): why a process holds far more memory than its .NET heap, from a full dump: in use, free inside the heap,
   kept by the GC, code, stacks and the rest. It says where to look next; it does not find native leaks.
2. A report to share (M): the shared analysis export (ADR-026, under Medium below) as one HTML file that works offline.
3. Leaks ASP.NET Core developers meet (M): a `MemoryCache` without a limit, a `DbContext` that lives too long, cancellation
   registrations that pile up; first, known answers for the `HttpClient` and service scope detectors, which have none.
4. An AI assistant (S, then M): first a text file that teaches one the command line, then a connector if people use it. Results would go to
   whichever assistant the user runs, usually in the cloud, so the owner decides first and it needs an ADR.

**Parked** (owner, 2026-12-24)
- .NET 6 as a tested version (M): 14 percent of .NET developers used it regularly in 2025 (.NET 7: 7 percent; JetBrains, The State of
  .NET 2025), and vendors sell support for it since Microsoft's ended in 2024. The fixtures build for it with one null check. A
  partial run of the known answers on 6.0.36 found two differences to look into: string literals are not in a frozen segment there
  (that came with .NET 8), and the unbounded dictionary's path has another shape. LeakyApi, the detectors and Linux were not
  run. To do when a user asks for it.

**High**
- From the sprint 4.8 review (deferred, decided autonomously; [reviews/sprint-4.8.md](reviews/sprint-4.8.md)): the error id as error data
  in the protocol (`ErrorDetails`, a protocol bump) instead of read from the message's text, kept by an injectable service, not the
  static `ErrorIds` (M7); the JSON rows' keys pinned per command in docs/cli-output.md and `CliJsonContractTests`, or a stable key
  per column apart from its header (M8); a `PrivateFiles.Copy` that gives ownership under sudo, an architecture test against raw
  `File.Copy` and create modes in src, and a capture in CI's sudo check (M9); a failed `InvokingUser.Give` logged once and said in
  the capture's result (M13); a symbol server locator that answers DAC requests only and reads the opt-in at each request, so a reader
  already open honours one withdrawn (the re-check of M5), or texts naming every module it may ask for, checked against ClrMD (M16); the capture refusal's sudo advice with the full path on the command line (M12, the rest).
- Live sessions in a process of their own (from peer review 4.5 M5, sprint 4.8; M): one worker does both, so a snapshot whose load
  ends the worker (a damaged dump, a DAC that crashes) stops a live session too, and Restart worker stops both. Kept in one
  process on purpose (sprint 4.8, decided autonomously): a second process would hold its own runtime and caches (256 MB idle by
  `FirstLoadEstimate.WorkerIdleBytes`), start a second time, and need its own pipe, protocol checks and crash handling; a crash
  is said on the banner, which now stays until dismissed, and Restart worker in the status bar ends a stuck one. Worth
  splitting when a crash of one is seen to cost the other in a trial.
- The reader in a sandbox (from peer review 4.5 M3, sprint 4.8; L): reading a full dump runs the runtime's DAC, native code, with
  the user's rights (security-privacy.md). A worker for untrusted dumps that runs with fewer rights (a restricted token or
  AppContainer on Windows, a user namespace with seccomp on Linux) would contain a dump made to attack it. 4.8 documents it and
  notes an elevated open.
- Growing static collections without a baseline (5.4 review M10): a plain array in a static field cannot grow in place, yet a large one is
  listed as "1 found". Leave plain arrays out when there is no baseline, or word them apart, with a test on the fixture's publishers.
- The WPF detectors' follow-ups (sprint 4.12): an x:Name detector (deferred: the name scope's map holds the element for certain, but
  an element taken out of the tree to be shown again looks the same as a leaked one; it needs both `_parent` fields, logical and
  visual, and a rule for the scope's owner); the binding rows naming the bound property (the descriptor's name, a string read from
  the dump); retained bytes on the WPF rows (they count the kept objects' own bytes, like the 2.6 detectors); what WPF keeps for an
  IBindingList (a DataView, a BindingList), now left out unverified, with its own cause and fix if it is kept. Built in sprint
  4.13: the holders checked on .NET 8 and 9's WPF, and handlers piling up on an element still in use. Left from its review: weak
  handler wrappers (a subscriber holding the real one through a WeakReference) told apart from a pile-up; a pile cut at
  `MaxHandlers` tested and counted in Unread; an integration run on a .NET 8 heap dump of LeakyWpf (the refusal, tested by its
  rule only); a pile of several view model types on one element (review of 4.13, L13).
- Capabilities beyond snapshots (peer review 4.5 M12, its other half; sprint 4.12 built "applies" for inspections only): platform and
  environment requirements for features and lessons (a WPF lesson on Windows only, capture or live sessions per system), said as
  the inspections say "does not apply".
- The tutorial's follow-ups (built in sprint 3.13, ADR-042): pre-built tutorial files (captures and traces shipped, so a
  lesson runs without starting the sample, and where capture is not available); a lesson on reading an object's
  fields (the Inspection scenario has none yet); a per-lesson platform or capability requirement, with the first lesson that
  needs one (a WPF scenario on Windows only); a capture of a sample tagged with its scenarios and catalog version in the
  session; answers that name a method or call site, not only a type (sprint 3.13 review L7).
- A contribution policy before any outside contribution is accepted (from ADR-022; 2026-10-30, the repository is
  public). A contribution stays its author's, licensed to HeapScope under the AGPL only, which would end commercial
  licensing of any file it touches. Until a contributor agreement exists (a CLA that grants the owner the right to
  license contributions commercially, or a copyright assignment; a lawyer's review), `CONTRIBUTING.md` says outside
  contributions are not accepted, and no outside pull request is merged: code, tests or docs. The agreement's terms
  (product owner, 2026-10-30): contributors are 18 or older; each contribution's ownership (copyright) passes to the
  owner; contributors are credited.
- Tests that failed now and then (2026-11-03; the gate's `artifacts/gate/history.csv` records every failed test, CI
  keeps TRX results 14 days): `DenseHeapTests` once in CI (2026-11-02, release PR #45; ClrMD's default DAC lookup in
  the test helper failed where HeapScope's loader had just opened the dump; the helper is local-only since 2026-11-03
  and explains any failure); under full local load only, passing alone: `LiveWorkflowTests` (an allocation trace for a
  run's whole length; again 2026-11-13, 45 ms past its deadline, 2026-11-14 in the wrap's full run, and 2026-11-17 in CI,
  release PR #66, the push run only: its wait ended 64 ms past its deadline; the rerun passed),
  `UiResponsivenessTests.Ui_stays_responsive_during_a_5M_synthetic_job` and `PageCostTests` (2026-11-14, the wrap's full run
  beside four reviewers and a build; both passed alone), `AllocationTraceTests` (2026-11-15, the 3.13 wrap's full Debug run:
  its shared recording failed, so its 12 tests failed at once; all passed alone), `CounterMonitorTests` (again 2026-11-15), `AllocationTraceTests` in CI (2026-11-21, PR #78: its recording's session did not start within 60 s; the rerun passed. Explained in sprint 4.7, task 12: the recording was written through a 64 KB buffer, so an idle target's file stayed empty and the test's wait for bytes ran out; written unbuffered since), `DiffTests` (leak deltas short of the known answers), `CliCancelTests` (2026-11-13: its fixture took 90 s to grow its heap and missed its ready wait), `SampleTests` churn scenario (2026-11-26, the 4.7 gate: its recording did not start within 60 s; passed alone). Three gate runs on sprint
  3.10 (2026-11-04), each failing differently, each test passing alone: `DiffTests` again and `LeakyApiGrowthTests` (growth a
  little short of the known answers, for example `System.Byte[]` 4,973 of 5,000), `UiResponsivenessTests` (one operation of at
  most 159 ms as a job ended, 17 ms alone), and all 12 `AllocationTraceTests` (their fixture's setup canceled). `DiffTests` has
  now recurred. `SignedCacheTests.Processes_creating_the_key_at_once_end_with_one_key` twice on the same sprint (2026-11-05). The second time gave the cause, a
  real if tiny bug: `IndexCacheKey.LoadOrCreate` first reads the key outside its lock, so a read while another process moves the key into place
  throws a sharing violation. Fixed in 3.11: an `IOException` there goes on to the lock and reads again. On 3.10 (2026-11-05): `DiffTests` and `LeakyApiGrowthTests` measured growth of types the framework also uses, whose own objects in the first dump
  can die before the second. A GC before each dump did not cure it: CI still came up 1 to 4 short of thousands. This cause fits the numbers but
  was not traced to the objects. They now check each dump's count, which a leak that frees nothing must reach, so the framework's objects cannot
  fail them. `LiveWorkflowTests`' allocation trace was stopped while its session was still starting, reported as a failure (a product fix; the
  test waits for bytes). Its `A_monitoring_run_takes_a_snapshot...` failed once on 3.10 with no message captured, cause unknown. Act on any that recurs: find the cause before adding a retry. Fixed: `TraceTests` cancel (2026-11-03, Avalonia PR #48's CI): a 1 s cancel
  landed before EventPipe had started the session; the test now checks both outcomes (canceled before the start keeps
  nothing; after it, the trace stops early and is kept). Sprint 3.11's wrap (2026-11-10), one full Release run, each passing
  alone: three `ProcessesViewModelTests` read the machine's free memory (0.6 GB of 31.7 GB during the run), so opening a capture
  asked the low memory question first; fixed, the test gives `SnapshotSession` a fixed `PhysicalMemory`, and since sprint 3.12
  (task 2) every test opens dumps through `TestSessions`, which never reads the machine's. `CaptureTests.Canceling_a_real_capture_leaves_no_dump_behind`: the capture
  finished before the wait saw "Writing dump" (the wait also ends on completion), so the cancel came too late; since sprint 3.12
  (task 11) `HeldDumpWriter` holds the capture while it writes. `CounterMonitorTests`: the first sample's
  `gc-heap-size` was negative (-0.77 MB, from the target's runtime, with Gen0 at 1.8 MB); HeapScope passes it on as is, so the
  chart and the size rules can read a negative heap (dropped and logged since 3.12, task 10).
  The wrap's second full run: all 12 `AllocationTraceTests` again (as on 3.10's gate), their fixture's session start canceled;
  again in sprint 3.12's final run (2026-11-15: the session did not start within 60 s under full load; all 12 passed alone).
  Cause: the fixture started the load a fixed second after the recording and stopped the recording when the load ended, so a
  start slower than the load was canceled. Fixed: the load starts once the trace's partial file has bytes, as
  `LiveWorkflowTests` already waits. Sprint 3.12 (2026-11-12), the first integration run after a build, on a loaded machine: `GcDumpSnapshotTests.Cli_inspect_of_an_unavailable_inspection_on_a_gcdump_fails_with_the_reason` exited 1 for another reason: the CLI's worker (started 1.1 s into the run) did not open its pipe within 30 s and logged nothing. The first start of a freshly built binary is slow on this machine (a smoke run's first window took 10 s right after a build, 1 s after), so a scan of the new files is likely; not confirmed. It passed alone and in two reruns. If it recurs, log the worker's own start time to tell a slow process start from a slow pipe.
- From the 3.9 review (product owner, 2026-11-01): a worker start failure shows its stack trace on the CLI's console
  (`LogWarning(ex, ...)` reaches the console logger; keep stacks in the file log, M11); capturing or finding one of
  HeapScope's own processes says "No running .NET process with id N was found" and logs nothing (say "pid N is
  HeapScope's own" and log the rule that matched, M13); a `--log-level` option for the CLI (today only the environment
  variable `Logging__File__MinimumLevel`, M14).
- A documented CI leak check for users' pipelines: a sample workflow running `heapscope-cli diff --fail-on-growth` on
  two fixture dumps.
- Testing on macOS (2026-10-31): CI has no macOS runners (owner: their minutes cost about ten times Linux's), so the
  macOS packages are built on Linux and never run, and the macOS core dump checks (known answers, DAC trust) no longer
  run. Since 3.10 releases attach them marked untested (ADR-039). Before that mark comes off, the product owner picks a way
  to test them: a Mac of their own, or macOS runners for a release only.
  Sprint 4.2 built capture for macOS without one. Unconfirmed there, to check first: the libproc struct sizes
  (`MacProcData`; the log's self-check line shows them), how a region walk ends, which memory a full dump holds (the estimate
  beside the size written; the shared cache is added), the DAC found beside a macOS dump, the not-found reasons, and how
  long a list takes (a region walk per process). `build/capture-check.sh` runs the captures; a Mac owner's `dotnet test` runs
  the reads (`MacFactsTests`).
  Standard hosted runners are free in public repositories, and HeapScope is public; the owner checks the billing
  report before macOS runners come back (2026-10-31).
- Objects finalized between two snapshots: the baseline's finalizable objects whose finalizer has not run, matched by
  address (ADR-032) against the later dump (from 3.5's scope). By address it is an upper bound outside gen2, LOH and POH
  (moved objects count as dead), and it needs a bit per object of each snapshot: add a memory reservation callback to
  `InspectionContext` first (3.5 review M3). Plain `Task` objects that never complete, without an async method waiting
  on them (3.5 names the async methods).
- From the 3.5 review (decided autonomously): type growth with a column of old-generation (gen2, LOH, POH) growth, and
  required, so load alone cannot look like growth (M13); the finalizer queue counted into a bit set and a memory
  reservation for detector runs (M14); the finalizer thread's state read from the dump (its top frames) to back a
  backlog (M11); timings and memory of the three detectors on Medium in section 10 (M6, L8); finalizer backlog's own
  gcdump refusal text (L5).
- From the 3.6 review (decided autonomously): a planted-DAC test through a real worker (refusal, trusted open, a field
  read, a reopen after a restart), which needs a test-only worker switch for its installed runtime folders (M8); the
  private DAC copy folder from the worker's options, cancellable hashing with a size cap (L10); the symbol server tried
  before an untrusted DAC beside the dump is refused when downloads are on (L8); `VerifyDacOnWindows` set explicitly and
  tested with an unsigned DAC (L12); the image match repeated on the private copy (L13); pruning private copies whose hash
  is no longer trusted (L9); the gate reading counts and failed names from the TRX files (L5); the cost of the DAC check
  on every full-dump cache open measured on Medium, and skipped when the cache's recorded DAC still comes from a trusted
  folder (re-review); an option for the trust file's folder, so front ends started by tests keep it in their own root
  (L30).
- From the 3.12 re-review of task 9 (Lows, listed): with the symbol server on, a failed download is retried on every
  read and fails a whole page of string instances (`ClrMdObjectReader.EnsureOpen`, `InstancesSource.Value`: keep the
  failure until the snapshot reopens, and turn it into the refusal reason); references on a refused snapshot
  shown as #1, #2 without a note (`ReferencesSource`); the baseline refusal's "Choose a full dump" suffix on a full dump
  whose values are refused (`InspectionRunner`); the reopen-after-restart message chosen whenever an older cache exists,
  not only when the snapshot came from it; the "user answered" lines outside a job activity; the opener's test hooks by
  constructor, `IndexState` in its own file, and the ClrMD exception types out of the kind-neutral opener (for a second
  kind that loads native code); opener tests per cache refusal reason for an older cache (foreign key, damaged section);
  a trusted DAC beside the dump that fails to load leaves the dump unopenable until it is untrusted, and the app has no
  way to untrust a DAC; the command line end to end on a refused snapshot; a query on the snapshot while Trust this DAC and
  reopen runs starts a reopen of its own beside the new open, which can leave a worker snapshot unclosed, or close the one
  just rebuilt with a wrong "index cache was rebuilt" error (a swap inside the
  session: open, update the handle, then close the old one); a user cancel during a symbol server download on a first
  open reported as a missing DAC (ClrMD's locator takes no token).
- From the 3.7 review (decided autonomously): a cache next to the dump that is untrusted or cannot be replaced written to
  and read from the user's cache folder instead (M4); checks behind the checksums on cache open (monotonic edge starts,
  index ranges, sorted addresses, sidecars; M9); gcdump counts checked against the bytes left with each COM record's
  real minimum (M8); locked restores for publishes and release builds, runtime identifiers for the CLI and the worker, a
  fixed SDK feature band, a lock file drift check after publish (M12); one ownership check for HeapScope's data folders
  with a next step (M3); SBOMs per runtime identifier from the published output (M7); tests: a cache fuzz mode that
  recomputes checksums and signs, an untrusted sidecar per kind, deterministic gcdump count tests with an allocation
  bound, a builder error through `Load` and the worker's error path, the capture's not-private warning reaching
  `CaptureResult`, the budget tripped by the root walk alone (M10, Lows); the root walk queuing a pseudo node once
  (gc-specialist Low); monitoring cards showing a capture's warning (support Low).

**Medium**
- From sprint 4.7 (decided autonomously; [reviews/sprint-4.7.md](reviews/sprint-4.7.md) M10 to M13): a reverse index whose sidecar could
  not be written is built in memory without a reservation; the inspections that list rows other than Duplicate strings (sparse arrays,
  large arrays) estimate a byte per object; a virtual display mode of the smoke run that exempts its timing gates as the headless run
  does, so the X11 run in CI can require exit 0; a lowered trace limit said in the stop's text; a parent cgroup's lower memory limit;
  the worker refusing a first load that does not fit when the open says it may not overcommit (a protocol field); the 1 GB trace
  reader replaced by one streaming reader (H8, L); a real Linux desktop run of the app (claude-dev-3); the cause of a live recording's
  late start once in the 4.6 gate (`AllocatedBetweenTests`), which the file buffer of 4.7 does not explain (explained in 5.1:
  the test process was too busy; see "Built in sprint 5.1" above).
- From sprint 4.6 (decided autonomously; [reviews/sprint-4.6.md](reviews/sprint-4.6.md) M15 to M19 and H5): the settings and lesson progress
  saves off the UI thread; the unread counts as data in the inspection DTO; the event handler detector, the disposed objects detector with no
  flag readable, and the collection inspections with an items field unread saying what they could not read, with a test per detector with
  fields missing; collections inside struct statics checked; a stop let go after its wait logged everywhere; an open allocation trace keeping
  its session; tests of H10's thread, the worker crash race, a throwing sample listener, a recording's session in use, Retainers and Object
  retry, hidden Trend, and a forced collection of a suspended process.
- Capture on Linux, what sprint 4.1 left out (decided autonomously): finding a process whose diagnostics socket is in
  another temp folder (discovery looks only in this user's `TMPDIR`; the refusal says which `TMPDIR` to start HeapScope
  with); a run on a real Linux machine besides CI (none on the development machine; the owner's planned Ubuntu laptop
  could take it); capturing as root another user's process whose `TMPDIR` differs from root's; and the Linux texts' own
  screenshots. The per-system split (4.1 review M6) was made whole in 4.2. Later: a full dump as root of another user's process into HeapScope's
  folders (stage it in a folder owned by that user, then move it; 4.1 refuses it and says how), a socket removed by a
  temp cleaner (systemd-tmpfiles), a target in another pid namespace, and the review's Low findings.
- Learning from use, without telemetry (product owner, 2026-11-15): a closed loop that shows where users wait, get stuck or
  miss a feature, so performance work and new features follow real use. HeapScope uploads nothing and has no telemetry
  (ARCHITECTURE 12), and that stays the default; the idea must not read as data collection for profit. Direction to design:
  local first (a usage summary kept on the user's machine: which pages and inspections were used, how long operations took,
  refusals and errors met, lessons finished or abandoned, never dump contents, type names, paths or filter text); shown to
  the user before anything leaves (a "Usage report" page or file they can read in full, as the logs are today); sent only
  when they choose, each time or by an opt-in they can turn off, to a destination they can see; with a plain promise in the
  app and the docs (what is collected, why, how long it is kept, never sold or shared, deleted on request) and the code that
  writes it public. Open questions: what is worth knowing (the longest operations by page, features never found, lesson
  steps where users stop), anonymous or tied to a support request, where reports go and who may read them, whether a
  support bundle (log plus usage summary, attached by the user to an issue) covers most of the need with nothing new to
  trust. Needs an ADR and the owner's approval of every user-facing word.
- The Retainers tab's first show is about 14 ms slower with the prewarm on (sprint 3.12, task 4; median about 100 ms against
  86 ms of longest operation in A/B smoke runs of 2026-11-14), with or without the tab among the prewarmed views: find why.
- From the 4.4 review: the Allocations page filtered by method table, now that samples keep it; the flush before a gcdump checked on .NET 8
  and 9; a bound on an interval's edges from the ticks' heap index.
- From 4.4: rows in Compare for types that were allocated between two snapshots and have no object in either; `monitor --record-allocations`
  on the command line; a capture that says when another tool's session keeps a gcdump from naming its types; a trace recorded on the
  Processes page linked to the snapshots it lies between.
- From the 4.3 review: the names of a run's start kept for a trace whose process exited without a rundown; the delay measured across a
  suspend or clock step; a 32-bit target's live call stacks; live wordings for two refusals (its Lows).
- From 4.3: a stall of 140 to 170 ms, with no processor time used by the UI thread, in some runs of the live smoke runs on a real
  window (3 of 11, with and without the live allocations, none headless): find what it waits for.
- From 3.8 (decided autonomously; the workspace per snapshot, P21, came in 4.9 with ADR-044): the Object view,
  the inspections page, the allocation trace page and the icicle loading through the query runner (P8's second wave);
  `OfTypeKeys` and `TypeGroups.MatchTypes` as one matcher (S5, both normalize the module since 3.8).
- From the 3.8 review (decided autonomously): view models reading cells by column name and refusing a missing required
  column, as the CLI does (M6); CLI refusals written through a `CliContext` helper that logs which check refused (M10);
  `SnapshotHandle`'s descriptor and generation swapped as one record; the grid base's load through `QueryRunner`; the
  inspections page and page reads logging their refusals, with the error code on "shown as" lines; the Unreachable
  objects button disabled with its reason rather than hidden; the large object heap scope gated by generations; the
  `ConcurrentDictionary` field names in `RuntimeLayouts`; the frozen scan's span hoisted and the type growth fill
  without per-member hashing; `ObjectSetCache.Evicted` raised outside its lock; the derived slots' linked cancellation
  sources disposed; the `recorded` and `attach` callbacks guarded; a per-user, per-run test data folder; the contract,
  static state and doc link tests tightened; the type summaries and touched files brought to the S8 and S9 rules; a
  separate-process live tail with stack folding measured (ADR-037's gate for Phase 4).
- From the 3.4 review (decided autonomously): `session.json` runs read one by one, an unreadable run kept as its JSON
  so the session still opens and nothing is lost on save, with the rule that new run members are optional (M8); serializing the Allocations page's recording with a gcdump of the
  same process, with an integration test counting induced collections across a gcdump and a trace's start and stop on
  .NET 8 and 10 (M5); the allocation trace's size per minute and the target's slowdown measured on LeakyApi and a
  high-allocation target, added to section 10 (L17); a reopened run downsampled over its whole length so every marker
  shows, read as a stream (L1).
- From the 3.3 review (decided autonomously): the address match kept per snapshot pair with the snapshots (and its
  reservation held as long), and a Medium measurement of a matched and retained diff against the budgets (M12); the CLI
  trend aggregating each dump and closing it before the next, measured with 20 dumps (M13); the other snapshot bound per
  spec node, so an inspection row inside a compared set keeps its own baseline (M9); a type's retained bound per key,
  not summed per method table (M10, L20); a Frozen delta column (L1); `ObjectChange` in the contract mirror tests (L11);
  the New and Dead switch disabled from the descriptors with the reason (L13); the Trend view's interface grouping and
  group note (L14); CLI validator refusals logged (L15); a `TypeTrendRequest` round trip (L19);
  process start time compared when a dump records it.
- From the 3.2 review (decided autonomously): which grouping needs which snapshot feature declared in Contracts, so
  every front end disables it the same way (M6); the reverse index info on `SimilarRetentionResult` (M12); a test that a
  weak-handle-only referrer is not a retainer (M8); a reservation around `KeyPaths.ForTypes` and `ForMembers` (from 2.2);
  interfaces kept in a sidecar so a reopen does not read them again (L16); a dependent-handle marker on path steps (L1);
  interface rows keyed by name and module (L3); the diagram cached and its back edges inside its bounds (L13); a request with both a type and a set refused (L15); the `MaxReferrers` constants tied by a
  test (L12); diagram toggles logged (L5); from the re-review: an exact back pointer test (the member dominates the
  referrer, or entry and exit numbers over the shortest-path tree) instead of the 256-step climb (M13); module metadata
  released after the interface table is built (L20); the (group, type) set in the reservation (L22); a cheap check
  before fingerprinting every pattern (L23); Compare's matching total hidden for interface rows (L24).
- From the 3.1 review (decided autonomously): the memory reservations evicting the object set cache before they
  refuse (M2); a view model test of a set replayed after a worker restart, a ClrMD check of a set's Generations
  and Dominators views, and a test that a set's worker lines carry the UI's trace id (M15); the set dominators of a few
  objects by climbing their dominators instead of walking the tree, and one retention pass shared by the Retained view
  and "open as set" (L2); a set's frozen members said apart in its Retained view (L3); the CLI logging `--address` like
  the worker (L12); an `IOpensAsSet` interface for the shortcut, one type key builder, and one session query helper (L18); from the re-review:
  a concurrency test of the shared set resolution and a worker test of `MaxTypes + 1` (M15); keeping only the mask of a set
  too large to cache (L20); an event row's bytes counting a shared target once (L21); the cache add and a snapshot's
  close made one step (L22); progress and a log line for a query that joins a running resolution (L23); exact arrays
  for the detectors' member lists (L24); the path step id in the set's log line (L25).
- From the 2.3.5 review (decided autonomously, deferred; the Compare baseline and the Windows CI dump step were done in
  2.3.6):
  - Unix file semantics stated by tests: replacing or deleting a mapped index cache on Linux and macOS succeeds and
    the open graph keeps reading the old file; the Windows-only tests skip there today. (Capture.Tests joined the Linux
    CI job in sprint 4.1, and the light integration tier in 4.7.)
- gcdump survivors without a recorded root as path and dominator sources (from the 2.3 review M6; agreed with the
  product owner on 2026-10-25 to defer the fix). Today they retain nothing, and the note beside retained sizes gives their
  count and bytes. The fix marks them "root not recorded" sources in `PathRoots.Sources` (so paths and dominators keep
  agreeing, ADR-024), bumps `PathRoots.SemanticsVersion` so saved dominators are rebuilt, and needs a product decision on
  how such roots are shown in paths. **Revisit when:** the "gcdumps at scale" item below is scheduled (do them together:
  sampled gcdumps are where these survivors appear), or as soon as a real gcdump shows a note with more than a few MB.
- Confirm the mapped dominators on a real 16 GB machine (from the 2.3 review M14; a capped run on 2026-10-25 showed no
  thrashing, see ARCHITECTURE.md 6.4, but trimmed pages there came back as soft faults, not disk reads). **Revisit
  when:** a 16 GB machine is available, or before ADR-004's 16 GB baseline is claimed for Phase 2 in a release.
- Reconsider a live in-memory graph's memory mode when an optional index is computed (from 2.3 decision 4, the 1.9
  decision): today dominators that do not fit next to an in-memory graph are refused with a suggestion to reopen
  mapped; switching the open snapshot to mapped (graph and indices) would compute them without asking.
- gcdumps at scale (from 1.8, ADR-023 in 1.9, amended by ADR-037 in 3.8: capture stays in the front end until a
  measurement says otherwise): measure moving gcdump capture into the worker (the capturing front end peaked at
  1,191 MB near the 10 million node cap), then raise the cap (a vendored change) after measuring a gcdump capture and
  load of the Medium dump against the budgets (section 10). Do the "gcdump survivors without a recorded root" item
  above with it.
- gcdump lost-events check (from 1.8): count the EventPipe session's lost events and fail or mark the capture.
- gcdump loader memory (from 1.8 review): presize from `NodeIndexLimit`, add references by index rather than address,
  release the MemoryGraph before the build.
- Generations for gcdumps (from 1.8): place objects by the GC's generation ranges when a writer records them.
- A warning when an expected runtime counter never arrives (1.7 M11).
- A `System.Runtime` Meter counter source for .NET 9 and later targets (`dotnet.gc.last_collection.heap.size`,
  `dotnet.gc.pause.time`), EventCounters kept for .NET 6 to 8 (1.7 M12).
- Inspection results kept per snapshot (compact rows) so an evicted set re-query rebuilds only the result set, with
  progress shown (from the 1.6 review M3).
- Sparse arrays: count dependent-handle edges apart from fields; a fixture array that is a weak table key (1.6 M12).
- Pinning: expand async pinned handles to their user buffers; overlapped I/O and stack pin fixtures (1.6 M13, M14).
- Collection inspections: field offsets resolved once per type, bulk reads under one lock, shapes shared by the empty
  and oversized inspections; a single string larger than the reader's lock budget read in several acquisitions (1.6
  M15, M18).
- A types row opens only its own method table's objects (from the 1.5 review M3): a hidden snapshot-local type index
  on summary rows and an optional index on `InstancesRequest`; diff rows keep the name and module key.
- Slow the dispatcher watchdog's 25 ms probe while the window is idle or in the background outside smoke runs (from
  the 1.5 review M7, ADR-019).
- Capture with an induced full GC first (for CI gates), where the target allows it (from 1.4).
- A diff on the 16 GB profile with neither index cache present: the second first load next to the first snapshot,
  peak and chosen modes recorded (from 1.4).
- View model tests on a single-threaded synchronization context, and a `TimeProvider` for the filter debounce
  (from 1.3).
- Capturing service targets whose account cannot write the user's session folder: write into a folder that grants the
  target's account write access, then move the dump into the session (from 1.1; today the error names the cause and
  suggests `--out`).
- Process list details for single-file apps (runtime version from the diagnostics IPC) and x86 or NativeAOT targets
  marked as not supported before capture (from 1.1).
- A LeakyConsole fixture with a collectible `AssemblyLoadContext` holding statics, to test that collectible statics
  are recorded without `Retaining` (and whether .NET 9 and 10 also report them through the static storage root) (from
  1.2).
- Per-object generation assertions in the known answers (an object promoted to gen2, a fresh gen0 object) (from 1.2).
- A configurable memory budget fraction (`Worker:MemoryBudget`) (from 1.2).
- Heap completeness summed over all segments too, so a truncation that removes many small regions is caught; a
  truncation test cut point that keeps the runtime structures and asserts incomplete segments (from 1.2).
- Antivirus scanning of a freshly written index cache, and the 1.2 numbers on a 16 GB machine if available (from
  0.5; the cold page cache reopen was measured in 1.2: mapped 1.0 s, in memory 0.8 s).
- Log when a snapshot is disposed while leases are outstanding, so a leaked lease is visible (from 0.5).
- Storage-owned metadata DTO instead of serializing Core's `SnapshotInfo` directly, so Core can evolve without
  silently changing the cache format (from 0.5).
- Large scale tier (8 GB+, 100M+ objects): 64-bit edge offsets, chunked disk-backed building.
- String content search across every type's fields.
- Shared analysis export (ADR-026, from 2.3.5; replaces "HTML report export"): one export model, analysis only by
  default, written as HTML, JSON or CSV where the user asks; opening a JSON export in HeapScope without the dump. Sprint
  2.7 wrote the first form, a grid as CSV; the export of a whole analysis (several views, the snapshot's metadata) and
  JSON and HTML remain.
- From the 2.7 review (decided autonomously): a column projection on page requests, so an export without values never
  reads or sends them (M2, a protocol change); measuring front end and worker memory with three Medium snapshots open, each with a
  full analysis path, and trimming the row lists of subjects and workspaces not shown (M3; sprint 4.9 made the worker
  evict the sets of snapshots not shown first, ADR-044); export marks for a gcdump's sampled counts (L17).
- From 4.10 (decided autonomously): "open in a new tab" from a row of a grid or the path (tabs start at the types grid now).
- From the 4.11 review (decided autonomously): measure the allocation tree and its chart queried together (each runs the interval's
  samples and, for back traces, the grouping) on the 600 s trace and a large synthetic one, in the `allocations` benchmark, and record
  it in budgets.md (M6; the grouping's allocations were trimmed in 4.11); the allocation call tree and back traces in the CLI
  (`allocations --view calltree|backtraces`), which has none yet (ADR-046). The 4.11 review's Lows are listed in docs/reviews/sprint-4.11.md.
- More channels and formats (sprint 3.9 decided GitHub Releases with a Windows `.zip`, a Linux `.tar.gz` and the CLI's
  dotnet tool, ADR-039; product owner, 2026-10-31):
  - nuget.org for the dotnet tool: since 3.13.1 the owner uploads the release's package by hand (ADR-039). Next: publish
    from a manual workflow with Trusted Publishing (no stored API key), run with the owner's OK per release.
  - winget: the files are made and tested (5.4); the first pull request to Microsoft's winget-pkgs waits for the owner. Once it is
    accepted, README and INSTALL.md say `winget install RayKlundt.HeapScope` (info-text.md, "Sprint 5.4 additions", has the text).
  - Linux packages: rpm first, then deb or AppImage; and an `install.sh` that links the commands into `~/.local/bin` and
    adds a desktop menu entry.
  - A single-file Windows build (the app as one exe, the worker beside it) instead of the folder.
  - A macOS app bundle with signing and notarization (needs a paid Apple developer account); see "Testing on macOS".
  - Smaller builds: the app and the worker each carry the runtime (about 356 MB unpacked for win-x64 with ReadyToRun;
    the zip is about 143 MB).
- .NET Framework target support.

- `ValueBound.Approximate` and caveat codes (from the 2.4 review M3, an ADR-024 amendment): a result on an incomplete
  graph or a gcdump says its retained values may be overstated through the column, not only in free text.
- One type entry among several with one name and module (from the 2.4 review M12): the set and the tree's Type grouping
  take every entry of the name; naming one entry (an unloaded `AssemblyLoadContext`'s stale copy) is an additive field.
- Reveal an icicle bar's row by opening its dominator path (from the 2.4 review M13).
- The tab's history across its page tabs, keyed by `NavigationTarget`, so Back returns from the Retainers tab (from the 2.4
  review L14; with 2.7's history; since 4.10 each analysis tab owns its path, ADR-045).
- Extract the type grid toolbar (2.3.7 M14 rest, from 2.4): group by, filter and totals are repeated on the types
  grid and the Compare tab; extract it when a third grid needs it.
- Typed fake rows for the older fakes (2.3.7 M15 rest, from 2.4): the type, instance and reference fakes still take
  positional rows; the 2.4 fakes are typed.

- From 2.5 (decided autonomously at /start-sprint and while building): .NET 10's randomized allocation sampling as a
  second source (better statistics on runtimes that have it); a streaming trace reader for long, busy traces
  (TraceEvent's conversion cannot be canceled and holds about 2 bytes per file byte while it runs; 72 MB read in 1.9 s);
  choosing a timeline interval from the keyboard (2.7's keyboard work).
- From the 4.2.1 review (decided autonomously): traces of nettrace version 6 (newer tools write it; refused since 4.2.1, as
  nothing checks them): extend the check and test it against a recorded one. One handle held from the check to the conversion.
  The `allocations` benchmark before and after a change of the sample loop, recorded each time.
  The tools that compared two TraceEvent versions (compiled code, sound and damaged traces) kept in `perf/`, and TraceEvent left
  out of Dependabot's group.
- From the 2.5 review (decided autonomously): extract one flattened-tree builder (children order, batches, "more"
  rows, the row limit) and one set of tree keys and limits in Contracts from the dominator and allocation trees when a
  third tree arrives (2.6 or Compare's link), with their view models' shared parts (M5); progress on the timeline,
  types and stacks queries (a protocol change; milliseconds on the traces measured) (M4); a tick's type id and module
  for two types of one name (M6); the smoke step's interval and type checks (L17); the client logging which answers it
  applied (L27).

- From 2.6 (decided autonomously): leak detectors on gcdumps where the graph alone suffices (timers and events need
  field values); measuring the detectors on a Medium-sized dump of the current runtime (the sample dumps need a runtime
  no longer installed).
- From the 2.6 review (decided autonomously): the growth detector counting `ConcurrentQueue` (its segments),
  `ConcurrentBag`, `ConcurrentStack`, `LinkedList`, sorted collections and `Collection<T>`, with one collection layout
  table shared with the oversized collections inspection and `InspectionRows.ByType` reused (M5, M17); leaky HttpClient
  and undisposed scope fixtures with known answers (M9); leaving out scopes a request or a Blazor circuit holds, and a
  row for the root scope's tracked disposables (M7); unit tests for growth exactly at the thresholds and a field missing
  from the baseline (M10); an `InspectionNeeds` description with a cached derived-data accessor instead of one flag per
  input (M16); the rule version and parameters on `InspectionInfo` and Kind, elapsed time and baseline in the CLI
  summary output (L6, L7).
- From the 3.11 review (product owner, 2026-11-09): the info text wording test checks placement, not only presence: map
  each Table 3 row to its view file and control, so a text on the wrong control, or on one of several controls only,
  fails (M7). Mark a Type or Namespace group row's retained bytes in the Retainers tree, and in its CSV export, as a lower
  bound: they add up the members' own, and what several hold together is counted in the row above (a per-row bound, or a
  group-only column; the tree's Retained column has the "Exactly this much" note, `ValueBoundTexts.Exact`, for every row; M6).

**Low**
- The analysis worker's start under a heavy CPU load (review 5.1 M9): with twice as many busy threads as processors, a CLI
  `diff --allocated` failed every time with "The analysis worker did not open its pipe within 30 s" (3 of 3 on 24 processors,
  10 of 10 on 2). Look into it only if a user reports that message: log the worker's start times (process start, runtime ready,
  pipe open) and its GC heap count, then decide whether the 30 s or the worker's start should change.
- A more patient recording start (owner, 2026-12-06: a reminder, not planned): ask for the recording's start once more (60 s
  in all) before "did not answer the start of a recording". Do it only if a user's log shows a start that gave up while the
  target was alive and not stopped in a debugger: the line "the allocation trace's start took these steps" (a monitoring run)
  or "the trace's start took these steps" (the CLI, the Allocations page) with "recording session given up (target alive; ...)",
  from a user's log, not from a test. The share of the processors the asking process used and its thread pool (queued work
  items) hint whether it was busy; the user's word says whether a debugger held the target. Why not now (sprint 5.1): nothing but an overloaded test process has
  shown it; a target that is really frozen would be reported after 60 s instead of 30; the message's wording changes and needs
  the owner's approval. The sprint's review left open whether the target or the asker held such a start up (gc-specialist M7);
  native dumps of both at a give-up in the load reproduction would settle it. With it, the same trigger covers a start after a
  names stop that was let go (the target still writing that rundown while the recording's 30 s run): give the recording's start
  more time then, or skip it with a reason (review 5.1 M8).
- From peer review 4.5 (2026-11-25; its High and Moderate findings are planned as sprints 4.6 to 4.12): its Low findings and what its fixes
  left: a time limit for the second walk of GC handles, and the handles it found kept when a limit stops it
  ([reviews/peer-review-4.5.md](reviews/peer-review-4.5.md)).
- Visual design, left out of sprint 3.10 (product owner, 2026-11-04; ADR-040): inline data bars in grids, dimmed namespaces
  in type names, a collapsible snapshot rail, the icicle chart colored by application versus framework code.
- WinForms specific leak inspections.
- Unmanaged/native memory overview.
- Reading a dump on another system or architecture than the one that took it (cross-system DACs; a Linux x64 dump on Windows opens since
  5.3), and a Linux arm64
  worker (from the 2.3.5 review; ADR-025: a dump is read by a worker of its own system and architecture).
- Attach to processes in containers.
