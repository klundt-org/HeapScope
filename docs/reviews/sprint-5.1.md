# Sprint 5.1 review: Steady CI: the recording start and the churn test

Reviewers: solution-architect, senior-dev, gc-specialist, support-engineer (2026-12-06), on the sprint's changes against `develop`.
The owner granted this sprint phase 4's autonomy: Moderate findings take their recommended decision, marked "decided autonomously".

## High

- H1 (senior-dev) A source comment in `AllocationRecording.OnEnded` cited "(sprint 5.1)", which `SourceCommentTests` refuses (no
  sprint or review ids in src comments); the gate failed on it. Fixed: the comment went with H2's change, and the reason stays
  in `LogStartSteps`'s summary. Status: Fixed.
- H2 (support-engineer; senior-dev and gc-specialist as Moderates, solution-architect as a Low) The steps reached the log only
  for a start that succeeded or one whose recording session gave up after 30 s. A start that failed another way (the target
  exited: `Translate`; a pipe or file error), or was stopped (the user's Stop, a run ended by its counters), logged no steps: one
  of the two reproduced failures had "no steps logged". Fixed: the steps travel on whatever exception ends the start, under
  their own key in `Exception.Data` (`TraceRecorder.StartStepsOf` reads them through wrapping); a stop is marked "stopped while
  starting", a failure "recording session failed: {type}" or "failed: {type}"; `AllocationRecording` logs them when the trace
  faults, and in both of `StopAsync`'s catch blocks (a start that is stopped, and one that fails as it is stopped). Tests:
  `A_start_that_fails_logs_the_steps_it_took` (a real failed start through `TraceService`), `A_start_that_is_stopped_logs_the_steps_it_took`
  (a real stopped start: the canceled task keeps its exception), `A_live_trace_canceled_before_its_session_starts_keeps_nothing`,
  `A_start_the_target_never_answers_gives_up_with_its_steps`. Status: Fixed.
- H3 (support-engineer) The CLI's `trace` (and the Allocations page's recording) timed nothing: the plain recording passed no
  steps, so a trace that did not start logged neither where its time went nor the failure's steps, and BACKLOG's trigger "from
  the app or the CLI" named a log line the CLI never wrote. Fixed: the plain recording times its start as the live one does, and
  `TraceService` logs "the trace's start took these steps" for any start that did not reach the recording (into the CLI's log
  file and the app's); the BACKLOG trigger names both lines. Test: `A_start_that_fails_logs_the_steps_it_took` goes through
  `TraceService`. Status: Fixed.

## Moderate

- M1 (solution-architect, support-engineer) The steps rode on `TargetUnavailableException.Evidence`, which also holds the Linux
  capture rules' evidence: a Linux start could log platform evidence as "steps", and `Translate`'s exception dropped them.
  Fixed with H2 (decided autonomously): a key of their own; `Evidence` keeps its one meaning. Status: Fixed.
- M2 (solution-architect, senior-dev) Tasks 3 and 6 were applied in part: `TraceTests` and `AllocationTraceTests` also wait for a
  live recording but were not in `LiveRecordingCollection`; `TraceTests` asserted the exact step sequence, which a busy machine
  can change (a stop let go, names given up); two tests in the collection waited 60 s with no evidence, about the recorder's own
  worst case before it gives up. Fixed (decided autonomously): `TraceTests` joins the collection (its tests are short); the
  worker-restart test moves out of `AllocationTraceTests` (81 s of tests, most not waiting for a start) into
  `FollowedRecordingTests`, in the collection, with a LeakyApi of its own; the step assertion keeps the steps that are there
  whatever the load, in order; the waits are 120 s (`LiveStart.Wait`) and say on a failure what the run logged (`MonitorLogs`) or
  the steps the failed recording carries (`LiveStart.WaitAsync`, which also ends the wait as soon as the recording fails).
  Status: Fixed.
- M3 (senior-dev) `A_start_that_gives_up_logs_the_steps_it_took` built the wrapped exception by hand, so neither the recorder's
  give-up nor the trace service's wrapping was proven. Fixed (decided autonomously): the unit tests use real starts (a pid no
  process has; a start stopped before it connects), and a Windows test freezes a LeakyApi (`ProcessSuspension`, now shared with
  the frozen-recording test) and checks the real give-up: "names session asked, names given up, recording session asked,
  recording session given up", the target alive, in under 60 s. Status: Fixed.
- M4 (senior-dev) The reproduction's busy processes could outlive it: one that failed to start left the earlier ones running,
  one failed kill skipped the rest, and a killed test host left them spinning at full load. Fixed (decided autonomously): the
  constructor disposes what it started when it fails, `Dispose` goes on past any failed kill, and each busy process ends by
  itself once the test process is gone (PowerShell checks for it now and then; `sh` loops on `kill -0`). Status: Fixed.
- M5 (senior-dev; solution-architect as a Low) `LoadedStartTests` ran beside every other integration class when requested, its
  processor mask and load slowing them and their load confounding it. Fixed (decided autonomously): it is in
  `LiveRecordingCollection`, and DEVELOPER.md gives the exact command that runs it alone. Status: Fixed.
- M6 (solution-architect, senior-dev, gc-specialist) The evidence the decision rests on (busy threads inside the test process
  against busy processes outside it) could not be rerun: only the outside mode was committed. And the mask is set after the test
  process's runtime has sized itself for every processor. Fixed (decided autonomously): a fourth field, `threads` or `processes`;
  the report's first line names the mode, the processors used (or "not pinned" on Linux) and what the test process's runtime
  sees; DEVELOPER.md says to set `DOTNET_PROCESSOR_COUNT` before the run to match a small runner. SPRINTS.md's evidence lines
  already name their mode. Status: Fixed.
- M7 (gc-specialist) "The asking process, not the target" was stated as a fact. 2 of 10 against 0 of 10 is a small sample
  (Fisher's p about 0.47); in the failed run the asking process marked both give-ups within 30 ms of their deadlines, which a
  starved process would not; "asked" is marked before the connect is queued; and a target whose single diagnostics server thread
  is held up fits the evidence too (two clients unanswered together in run 1). Option 2 was dropped on that reasoning. Fixed
  (decided autonomously): SPRINTS.md, BACKLOG.md, DEVELOPER.md and `LiveRecordingCollection` say "most likely the asking side,
  not proven"; a give-up logs whether the target was alive and the asking process's processors and thread pool (threads, queued
  work items), which tell the two apart next time. Native dumps of both processes at a give-up in the reproduction are named in
  the BACKLOG reminder as what would settle it. Option 1 helps either way and stands; the owner's option 2 reminder keeps its
  trigger (a user's log showing a give-up with the target alive), which this does not change. Told to the owner at the wrap.
  Status: Fixed.
- M8 (gc-specialist; senior-dev as a Low) The names' 15 s did not bound the names: the stop got 15 s of its own, so the names
  could take about 30 s before the recording was asked; and a stop let go leaves the target writing its rundown while the
  recording's 30 s run. Fixed in part (decided autonomously): the stop gets what is left of the 15 s, so "not done in 15 s" is
  true and a start gives up within about 45 s. Deferred: skipping or extending the recording's start after a stop let go changes
  how patient the start is, which the owner kept as a reminder (option 2); BACKLOG's reminder now holds it, and the logged steps
  show a let-go stop before a give-up. Status: Fixed in part; rest deferred to BACKLOG.
- M9 (gc-specialist) `diff --allocated` exited 1 in all 30 reproduction runs, the 10 on 24 processors with 2 busy threads per
  processor among them, where the reason was not captured; decision 5 called the load much harsher than CI's. Decided
  autonomously: rerun that setup with the failure text captured before keeping the churn test's bound. Result (3 runs, 24
  processors, two busy threads per processor in the test process): every recording started within 1.4 s; every diff failed
  with "The analysis worker did not open its pipe within 30 s". Twice as many busy threads as processors starve the worker's
  start wherever the load runs; CI's load does not, and the churn test's diff passes there. Decision 5 stands with its reason
  measured (SPRINTS.md task 5); the worker's start under such a load is a BACKLOG Low (log its start times and GC heap count if
  a user reports the message). Status: Fixed (measured); the worker's start deferred to BACKLOG.
- M10 (support-engineer) The BACKLOG trigger could not be checked from a log: it asks for a target alive and not in a debugger,
  but the line held no such facts. Fixed with M7 (decided autonomously): the give-up logs the target alive or not and the asking
  process's load; the trigger says which line and fields to read, and that the debugger is the user's word. Status: Fixed.
- M11 (support-engineer, at the re-review) The asking process's busyness was read from its thread pool alone, taken at the
  give-up: the load the reproduction found (dedicated spinning threads) starves the asker without queueing pool work, so it
  could log "0 queued" and be read as a frozen target, while the docs said the numbers "tell" the two apart. Fixed (decided
  autonomously): a give-up also logs the share of the processors the asking process used since the start began (its CPU time
  over elapsed time and processors); logging.md and BACKLOG.md call these numbers hints. Status: Fixed.

## Low

Listed only, not fixed (several are covered by the fixes above, as noted).

- L1 (support-engineer) `MonitorLogs.Trace()` keeps only lines that say "allocation trace", so a timeout message leaves out the
  run's other lines (counters, the run's end).
- L2 (solution-architect) The steps are a preformatted string, not structured fields: a reader parses "at {n} ms".
- L3 (solution-architect) Record the Windows light job's duration in CI after the collection change (close-sprint's numbers).
- L4 (senior-dev) The reproduction's diff failure text is cut from the string after CRLFs were replaced, which can throw on a short
  multi-line output.
- L5 (senior-dev, solution-architect, gc-specialist) The processor mask is `int` arithmetic (31 processors or more overflow; more
  than 64 are processor groups); 0 processors gives an empty mask; parse errors have no message; each busy process is a whole
  PowerShell (70 to 100 MB). Linux's "processors" report is addressed by M6.
- L6 (senior-dev) The reproduction writes its report file only at the end: a run that throws keeps only the test output.
- L7 (senior-dev, gc-specialist) A start given up after its wait abandons the client's start; if the target answers late, its
  session (256 MB buffer, allocation ticks) is never disposed and lives until the asking process exits.
- L8 (senior-dev) The `RecordedRun` fixture waits only for `TraceStarted`, not for `TraceStopped` or the run's end, so a start
  that gave up is reported after 120 s rather than at once.
- L9 (senior-dev) An unrelated assertion was appended to the give-up test. Gone with M3's rewrite.
- L10 (gc-specialist) "Run alone" holds within the integration assembly only. The docs now say so (M2).
- L11 (solution-architect) SPRINTS.md said the app's UI process "does no analysis". Gone with M7's rewrite.
- L12 (support-engineer) logging.md left out "names failed" and the starts without steps. Covered by H2's docs.
- L13 (support-engineer) Steps were not logged when the run was stopped at the moment its start gave up. Covered by H2.

Found at the re-review:

- L14 (senior-dev, support-engineer, gc-specialist) A monitoring run's failed start logs its steps more than once: `OnEnded`,
  then `StopAsync`'s catch when the run ends (and, for a stopped start, `TraceService` as well when it has a logger).
- L15 (senior-dev, gc-specialist, solution-architect) `StartSteps`' class summary was left above `StartStepsKey`, which now has two
  summaries while the class has none.
- L16 (senior-dev, support-engineer, gc-specialist) `Situation()` reports "target not found" when `HasExited` throws
  `Win32Exception` (access denied) or `NotSupportedException`, though the target may be alive.
- L17 (senior-dev) `LiveWorkflowTests.A_recording_leaves_the_run_s_interval_as_it_is` does not end its wait on `TraceStopped`, so a
  start that gave up is reported after 120 s (as L8).
- L18 (support-engineer) The CLI's `trace` writes a refusal before the start (file exists, elevation) to stderr only; the log
  has no reason.
- L19 (support-engineer) A monitoring run's `TraceService` has no logger, so the Linux and macOS evidence of a recording start
  "not answering" is not logged there.
- L20 (gc-specialist) SPRINTS.md's "most likely the asking side" rests on the 2 of 10 split alone and leaves out the near-misses
  with the load outside (counters at 24 to 29.5 s, a gcdump at 19 s); decision 2 and the BACKLOG reminder still say as fact
  that only an overloaded test process has shown the problem.
- L21 (gc-specialist) The `threads` mode spins dedicated threads: it models CPU contention in the test process, not a thread pool
  backlog of blocked work items; `GC.GetTotalPauseDuration()` in the give-up would rule the asker's GC pauses in or out.
- L22 (gc-specialist) SPRINTS.md says starts took "1 to 3 s" with the load outside; the report has one at 4.2 s.
- L23 (gc-specialist) A names stop answered right at the 15 s deadline is logged as "names given up" though its rundown was
  written; the step order shows it.
- L24 (solution-architect) Tests that wait for a plain recording's start (the `LeakyApiAllocations` fixture, the frozen-recording
  test's fixed 1 s before it suspends, `GcDumpTests`, `TraceStartTests`) still run in the parallel pool.
- L25 (solution-architect) Decision 2 says the product is unchanged but for the logged steps; the names' stop is now bounded by
  what is left of the 15 s (task 1 says so; the release notes should too).
- L26 (support-engineer) The CPU share counts the asking process only: a machine loaded by other processes can starve it while
  its share stays low.
- L27 (support-engineer) `OwnCpu()` runs unguarded when a start's steps begin: if the platform refused it, a value for the log
  would stop the recording.
- L28 (support-engineer) BACKLOG's "Built in sprint 5.1" told a CI reader to judge the thread pool only. The sweep brought it in
  line with the code (the CPU share, as hints).

## Confirmations

Each fix went back to the reviewer that raised it (2026-12-06), who read the changed files:
- senior-dev: H1, H2, M2, M3, M4, M5, M6 and M8 (the part in scope) Confirmed.
- support-engineer: H2 and M1 Confirmed; H3 and M10 Confirmed for what they were about, the rest found as M11 and L18, L19;
  privacy Confirmed (the give-up holds the target's state and the asking process's counts only). M11 Confirmed.
- gc-specialist: H2, M6, M7 and M8 (the part fixed) Confirmed; M9 measured above.
- solution-architect: M1, M2 and M6 Confirmed; the public `StartStepsOf` read by Application is within the layering
  (ARCHITECTURE.md 3.1), the same pattern as `AllocationTraceReader.RefusalDetail`.

## Markdown sweep

After the fixes, every tracked Markdown file was checked against the changed names and facts (the moved test classes, the
start's steps and their log lines, the names' 15 s, `Evidence`, test totals, the review process). Changed: SPRINTS.md (the 5.1
section), BACKLOG.md (the flaky item, the reminder, the worker's start), DEVELOPER.md (the collection, the reproduction),
docs/architecture/logging.md (the start's steps), docs/architecture/threading.md (the names' 15 s). The reviewer briefs and
skills needed nothing. No em or en dashes in the changed files.
