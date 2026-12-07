# HeapScope sprints: Phase 5 (the owner's trial)

Closed sprints of Phase 5 moved here from [SPRINTS.md](../SPRINTS.md) when they closed; each keeps its goal, tasks,
decisions and review summary as they stood then. The phase's plan stays in SPRINTS.md. Reviews are in
[docs/reviews/](../reviews/).

## Sprint 5.1: Steady CI: the recording start and the churn test

Closed 2026-12-06 (started the same day, on the owner's word), tag `sprint-5.1`.

Goal in one sentence: the tests that wait for a live recording stop failing now and then, and a recording's start says in
the log where its time went, whether it starts or gives up.

Found at the start: the two flaky tests are one failure. The churn test failed on PR #112 with the same reason as the
`RecordedRun` fixture on #101 and `LiveWorkflowTests` on #114: "did not answer the start of a recording within 30 s". A live
recording first records a short names session, then starts the recording; the first guess was that the names session's rundown
held the recording's start up in the target.

Found by the load reproduction (task 2; 10 runs each, the churn test's steps, before any fix):
- 24 processors, two busy threads per processor inside the test process: no recording failed to start; each start took under 2 s,
  the names session's rundown under 1 s.
- 2 processors, four busy threads per processor inside the test process: 2 of 10 did not start. In one, the names session's start
  was not answered in 15 s and then the recording's not in 30 s: nothing was answered, and no rundown was involved. In the other the
  run's counters were not answered either and the run ended at 30 s.
- 2 processors, four busy processes per processor outside the test process: none failed; starts took 1 to 3 s.
Most likely the process that asks, not the target: starts failed only with the load inside the test process, and in CI that is
the test process, running many integration tests side by side (all the failures were in Windows CI). Not proven (the sprint's
review, gc-specialist M7): 2 of 10 against 0 of 10 is a small sample; in the failed run the asking process marked both give-ups
on time, which a starved process would not; and a target whose diagnostics server (one request at a time) is held up fits the
evidence too. Running those tests alone helps whichever it is, and a give-up now logs whether the target was alive and how busy
the asking process was, to tell the two apart if it happens again. Option A (the recording first) would not have helped, and was
dropped with the owner.

Tasks:
1. [x] Each step of a recording's start is logged with its time, whether the start succeeds, fails, gives up or is stopped:
   the names session's start, its stop (answered, or let go when the names' 15 s run out, which now bound the stop too), and the
   recording session's start; a give-up also says whether the target was alive and how busy the asking process was (its
   processors, the share of them it used since the start, its thread pool). The steps
   travel on the exception that ended the start, and the monitoring run and the trace service (the app's and the CLI's traces)
   log them. Tests: `A_live_trace_can_be_read_beside_its_recording_and_ends_whole` (the steps in order),
   `A_start_the_target_never_answers_gives_up_with_its_steps` (a frozen target, Windows), `A_start_that_fails_logs_the_steps_it_took`,
   `A_start_that_is_stopped_logs_the_steps_it_took` and `A_live_trace_canceled_before_its_session_starts_keeps_nothing`.
2. [x] A load reproduction, `LoadedStartTests`, that runs only on request (`HEAPSCOPE_LOAD_REPRO`): N runs of the churn test's
   steps beside busy threads inside the test process or busy processes outside it, on a number of processors; it reports each start's steps, the first counter sample, an early
   gcdump and the diff, and fails when a recording did not start. Measured as above; how to run it is in DEVELOPER.md.
3. [x] The tests that wait for a live recording (`TraceTests`, `FollowedRecordingTests`, `SampleTests`, `LiveWorkflowTests`,
   `AllocatedBetweenTests`, and `LoadedStartTests` when it runs) run alone within the integration tests, after the others, in
   `LiveRecordingCollection`, in the light tier so Linux runs them too (owner's option 1). Test: the gate and CI.
4. [x] What else waits under load: the first counter sample came up to 29 s late with the load outside the test process, but
   always came; an early gcdump took up to 19 s and never failed. No change (decision 4).
5. [x] The churn test's `diff --allocated`: in the reproduction every diff failed. Rerun with the failure captured (review M9;
   3 runs, 24 processors, two busy threads per processor in the test process): each recording started within 1.4 s, and each
   diff failed because the analysis worker did not open its pipe within 30 s. Any load here keeps twice as many threads busy as
   the machine has processors, which starves the worker's start; in CI, where the churn test's diff passes, it does not.
   Running the churn test alone (task 3) keeps its 2 min bound; no change (decision 5). The worker's start under such a load is
   in BACKLOG.md.
6. [x] The tests that wait for a recording wait 120 s, longer than the recorder's own give-up, and say on a failure what the run
   logged about its start (`MonitorLogs`) or the steps the failed recording carries (`LiveStart`).
7. [x] Docs: logging.md (the start's steps), DEVELOPER.md (the collection and the reproduction), BACKLOG.md (the flaky item
   explained; a more patient start as a reminder), the release notes and the CLI package's notes.

**Decisions**
- Owner, 2026-12-06 (the recommended defaults): option A, the recording first and the names after; ADR-037 is amended for it;
  evidence first (task 1 and the load reproduction before the fix); the counters and captures are fixed only if the reproduction
  shows them failing; the churn test's diff is measured there and its bound set from the measurement; the user-facing text stays
  as it is (any new wording is a draft for the owner); the owner grants this sprint phase 4's autonomy: a green sprint PR is
  merged and tagged without asking, and releases wait for the owner's word.
- Owner, 2026-12-06, after the reproduction: option A is dropped (ADR-037 stays as it is). Option 1: the tests that wait for a
  recording run alone; the product is unchanged but for the logged steps. Option 2, a start asked once more (60 s in all) before
  "did not answer", is a reminder in BACKLOG.md, to do only if a user's log shows a start that gave up while the target was alive:
  it would report a target stopped in a debugger after 60 s instead of 30, and nothing but an overloaded test process has shown
  the problem.

**Review summary:** [reviews/sprint-5.1.md](../reviews/sprint-5.1.md). Three High (H1 to H3) and eleven Moderate (M1 to M11), all
fixed and confirmed by the reviewers that raised them (M8 in part); 28 Low listed. A start's steps travel on whatever ends it
(a failure, a give-up, a stop) and are logged by the monitoring run and by the trace service, the CLI's included; a give-up adds
the target's state and the asking process's processors, CPU share and thread pool; the names' stop is bounded by their 15 s. The
cause is worded as most likely the asking side, not proven. `TraceTests` and the followed recording joined the collection, the
tests wait 120 s with the start's steps on a failure, a frozen-target test proves the real give-up, and the reproduction has an
in-process mode and leaves no busy process behind. Deferred to the Backlog: a start after a names stop let go (with the more
patient start), the worker's start under twice as many busy threads as processors (every diff failed there, with "did not open
its pipe within 30 s"). Measured: a frozen target gives up in 45 s with "names given up" and "recording session given up (target
alive; ...)".
