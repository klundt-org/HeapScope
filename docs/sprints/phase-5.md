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

## Sprint 5.2: .NET 11, staying on .NET 10

Closed 2026-12-24 (started 2026-12-23, on the owner's word), tag `sprint-5.2`. Goal in one sentence: HeapScope, still built on .NET 10, gives checked answers on .NET 11
dumps, runs where only .NET 11 is installed, and never says "0 found" about async calls it did not look at.

Tasks:
1. [x] The dotnet tool rolls forward to a newer major .NET when .NET 10 is missing: the CLI, its worker and the sample. Test:
   `build/check-tool.sh` checks the packed runtime settings, and `build/check-roll-forward.sh` runs the CLI and its worker on .NET 11
   in CI; a run by hand with only .NET 11.
2. [x] The pending async detector counts runtime async's waiting calls and says it cannot name them, instead of "0 found".
   Tests: graph tests in `LeakDetectorTests`.
3. [x] The fixtures on .NET 11: built by the .NET 11 SDK in a step of its own, HeapScope and its lock files staying on the .NET 10
   SDK; a waiting method compiled as runtime async beside the compiler's. Tests: the known answer classes and the command line's
   check on net11.0, on Windows and Linux in CI.
4. [x] .NET 11 is a tested runtime: the open note and the docs say so. Tests: `TestedRuntimesTests`.
5. [x] The detector names the methods waiting in runtime async, read from the dump. Tests: the known answer of task 3 by method
   name. If three different attempts fail, it goes to the backlog and task 2's note stays.
6. [x] CI's Linux integration tests print each test as it ends, so a runner that shuts down says where (4 of 10 runs from
   2026-12-07 to 2026-12-18 did, about two minutes in; not memory or disk, measured on claude-dev-3).
7. [x] A script that brings THIRD-PARTY-NOTICES.md and ARCHITECTURE.md to the versions shipped, for Dependabot's updates. Test: it changes
   nothing on a current checkout, and restores a version set back by hand.
8. [x] Docs, and the backlog's list of what follows the trial.
9. [x] Found by task 3, what else .NET 11 changed: a delegate keeps its invocation list elsewhere, so an event's subscribers were not
   seen and the WPF value-changed detector stopped; and Server GC dumps always said their GC handles could not be checked, which
   refused the unreachable set and growth. Tests: `DelegateLayoutTests`, `HeapCountReaderTests`, `HandleTablesTests` and the known
   answers on net11.0.

**Decisions**
- Owner, 2026-12-23 (the recommended defaults): the .NET 11 SDK is installed beside .NET 10 on the development machine; the detector
  first says it cannot check, then names the methods if that can be done; .NET 8 and 9 stay checked; tasks 6 and 7 are in this sprint; 5.3 to
  5.5 and the order after the trial are recorded; the sprint runs on its own through to its merge into `develop`. Wording,
  releases and anything costly or hard to undo still go to the owner.
- HeapScope is still built with the .NET 10 SDK, and only the .NET 11 fixtures with the newer one: .NET 10 is the long-term
  support release, and the runtime a release carries is that of the SDK that built it (DEVELOPER.md 7).
- Task 5 worked at the first attempt, so task 2's note for calls that cannot be named is the existing "not checked" count.
- No new loader version for the handle walk (ADR-010): it would rebuild every user's index caches for the sake of .NET 11 dumps
  opened before 5.2, whose note already says how to check them again.

**Review summary:** [reviews/sprint-5.2.md](../reviews/sprint-5.2.md). Two High: H1, why a waiting call could not be named, is logged and
confirmed; H2, a call counted twice, was refuted by measurement. Eleven Moderate (M1 to M11), all fixed and confirmed by the reviewers that raised
them; 17 Low listed. Nothing deferred. Measured on .NET 11.0.1: the known answers pass on it as on .NET 10 (112 tests on each), and the CLI
and its worker run on it.

## Sprint 5.3: Linux dumps on Windows

Closed 2026-12-24 (started the same day, on the owner's word), tag `sprint-5.3`.

Goal in one sentence: someone on Windows with a dump from a Linux container can open it, is
told how when it is refused, and is told the truth when it cannot be done.

Found before the start (a run by hand, 2026-12-19): with downloads on, a dump of Microsoft's own Linux .NET opens on Windows and its known
answers match, since Microsoft's symbol server has a Windows DAC for it. The refusal never names that setting; a dump of Ubuntu's own
build gets a message that blames the network; the DAC goes to a folder outside HeapScope's; and once downloads are off again it is not used.

Tasks:
1. [x] The refusal of a Linux dump on Windows names the setting and the option that allow it, and what is sent. Tests: `DacLocatorTests`.
2. [x] A dump whose Windows DAC Microsoft does not have (a Linux distribution's own build) says so, and to open it on Linux. Tests:
   `CrossSystemDacTests` on a real Linux dump.
3. [x] Downloaded files are kept in HeapScope's data folder, and Purge all deletes them. Tests: `SettingsViewModelTests`,
   `HeapScopeFoldersTests`.
4. [x] A DAC downloaded before is used without downloads on: nothing leaves the machine. Tests: `DownloadedDacsTests`, and task 5.
5. [x] End to end in CI: a job on Linux captures the fixture in a container, a job on Windows opens the dump: refused, then opened with
   downloads on, the known answers, opened again with downloads off, and purged.
6. [x] A guide to capturing in a container (docs/containers.md), whose commands task 5's job runs.
7. [x] The docs say ".NET 8 to 11" where they said ".NET 5 and later"; the fixtures build when the SDK calls .NET 8 and 9 out of support.
8. [x] Docs, ADR-017 amended, the wording drafts for the owner.
9. [x] Found on the way: a download from Microsoft was logged as information, not as the warning ADR-017 asks for (since 3.12). Test:
   `build/check-linux-dump.sh`.

**Decisions**
- Owner, 2026-12-24: the end to end test's dump is made by CI and passed between two jobs as an artifact, an exception to "a dump is never
  uploaded" for this one: it holds a fixture run in a container of its own, nothing of the runner, and is deleted after a day. A
  downloaded DAC is used after downloads are turned off. The container guide's commands are tried on GitHub's Linux runners. The sprint
  has 5.2's autonomy: through its merge into `develop`; wording, releases and anything costly or hard to undo go to the owner.
- Owner, 2026-12-24: the docs promise .NET 8 to 11; .NET 6 is parked in BACKLOG.md with what a first run found; .NET Core 3.1 is not needed.
- Downloads stay off by default (ADR-017 stands).
- Found by the reviews: growth and object matching trusted a container's process id and a copied file's time (ADR-032, ADR-034).

**Review summary:** [reviews/sprint-5.3.md](../reviews/sprint-5.3.md). One High (H1, the log could not back up a refused Linux dump) and 20
Moderate (M1 to M20, four of them from the second round), all fixed; 20 Low listed. Nothing deferred. Measured by hand on Windows: container
dumps of .NET 8.0.34, 9.0.23, 10.0.16 (Alpine and Server GC too) and 11.0.1 open with the known count.

## Sprint 5.4: An easy first run

Closed 2026-12-24 (started the same day, on the owner's word, with 5.3's autonomy), tag `sprint-5.4`.

Goal in one sentence: someone who has just heard of HeapScope runs it with one line, on Windows gets the app the way they get
their other programs, and sees in the README what it looks like today.

Tasks:
1. [x] The one line run: `dnx HeapScope.Cli -- <command>` (.NET 10 SDK) runs the command line without installing it. Tests:
   `build/check-tool.sh` runs the package that way too, its worker included, on Windows and Linux in CI and in a release.
2. [x] winget: `build/winget-manifest.sh` writes the three manifest files for a released version, from its zip's address and checksum.
   Tests: `winget validate` on them.
3. [x] CI installs HeapScope with winget from those files on Windows, upgrades it, runs both commands and the worker, and removes it
   (`build/check-winget.sh`), so a release that winget cannot install is found before it is out.
4. [x] The README's ten pictures captured again: they date from sprint 3.11. By hand: `build/screenshots.sh`, then looked at one by one.
5. [x] README "Get started" and INSTALL.md lead with the shortest way for each reader; the wording drafts for the owner.
6. [x] Docs: ADR-039 amended, DEVELOPER.md's release checklist gets the winget step, BACKLOG.md.
7. [x] Found with the pictures: the selected tab's last letter was cut off. Test: `TabTests`.
8. [x] Found after the 5.3.1 release: `main`'s release table showed a release only with the next one. The row now goes in before the release,
   and CI refuses a PR into `main` without it.

**Decisions** (decided autonomously, 2026-12-24, unless it says otherwise)
- Submitting to Microsoft's winget-pkgs is a public pull request from the owner's account, with Microsoft's contributor agreement: the
  owner's step, on the owner's word. The sprint ends with the files ready and tested.
- The docs name winget only once Microsoft has accepted the package: a command that fails is worse than none.
- The package is `RayKlundt.HeapScope`: the publisher the license names. It cannot be renamed easily later. Confirmed by the owner on 2026-12-24 (5.5), with plain `heapscope` in every command.
- winget installs the release's own zip as portable programs and puts its folder on the PATH (`ArchiveBinariesDependOnPath`), since the
  app and the command line need the files beside them. No installer, so nothing new to build or sign.
- The README keeps the same five pictures, in both themes. A recording belongs to the marketing plan.
- Signing: not yet (owner, 2026-12-23).
- An upgrade by winget removes the old version first: winget 1.11 to 1.29 otherwise leaves the programs off the PATH (found by the check).
- In a release run a winget failure only warns; in CI it fails.
- The docs give one form of the one line run, with `--`, so every option reaches HeapScope.

**Review summary:** [reviews/sprint-5.4.md](../reviews/sprint-5.4.md). One High (a sprint number in a comment, which a test refuses) and 11 Moderate,
all fixed and confirmed, but the detector part of M10 (plain arrays under "Growing static collections"), which is in the backlog; 10 Low listed.
Tried on GitHub's Windows Server 2025 with winget 1.11.510: install, upgrade, both programs, a fixture dump and removal, with the 5.3.1 zip.
Open for the owner: the wording drafts (info-text.md, "Sprint 5.4 additions"), the package id, and sending the files to Microsoft.

## Sprint 5.5: Memory checks in builds

Closed 2026-12-25 (started 2026-12-24, on the owner's word, with 5.4's autonomy), tag `sprint-5.5`.

Goal in one sentence: a team copies one file into its GitHub repository, changes a few lines, and from then on a pull request that makes
the app's memory grow too much fails, with the types that grew.

Tasks:
1. [x] CI's Linux machine was shut down in the middle of the integration tests (7 times since 2026-11-26): find why by measuring it, and
   stop it. Found: a defect of HeapScope's since 4.5, not GitHub's machine. To read a Server GC dump's GC handles it looked for the last handle table by
   walking past it, and on Linux what lies there could lead the debugging library in a circle for ever; the process grew until the machine had no
   memory left. The tables are counted first now, and no walk goes past them (`HandleTables`, ADR-010). Tests: `HandleTablesTests` (unit; integration on
   dumps of .NET 8 to 11), `HeapCountReaderTests`, 16 CI machines side by side before and after; `build/watch-machine.sh` stays beside the
   tests.
2. [x] The workflow, `docs/memory-check.yml`: builds and starts the app, warms it up, captures, sends the load, captures again, and fails over
   the limit. It shows the growth by type in the run's summary and never uploads a dump.
3. [x] CI runs the workflow's own steps, as written, on LeakyApi: without a leak it passes, with one it fails and names the type, and with failing
   requests it stops before it compares (`build/check-memory-workflow.sh`).
4. [x] A page about it, `docs/memory-checks.md`: what to change, how to choose the limit, what to do when it fails, other build systems.
   Linked from the README, the user guide and the package's page. Wording drafts for the owner in info-text.md.
5. [x] winget's instructions use `heapscope`, not the package id; the 5.4 wording is marked approved (owner, 2026-12-24).
6. [x] Docs: DEVELOPER.md, code-map.md, BACKLOG.md (the sample workflow item is done).

**Decisions** (decided autonomously, 2026-12-24, unless it says otherwise)
- A file to copy, not an action or a reusable workflow of ours: the team sees and owns every step, nothing of theirs depends on this
  repository's tags, and there is no new interface to keep compatible.
- The file names the version of HeapScope it installs, so a release never changes a team's builds; `--fail-on-growth` does not decide on an
  incomplete capture (exit 1), where it used to warn and decide (review M14).
- It compares two gcdumps of one run: taking one runs a full GC first, so garbage not yet collected does not count, and it is small. One more is taken
  before each, so that finalizers run and what only waits for them does not count either. The first is taken
  after a warm-up, so caches and compiled code that fill once are not growth.
- It never uploads a dump, and the page says why: a dump holds the app's type names, a full one its secrets, and a public repository's artifacts are public.
- GitHub only, on Linux. The page gives the four commands for other build systems.
- `RayKlundt.HeapScope` stays the winget package id, and every command shown is plain `heapscope` (owner, 2026-12-24).

**Review summary:** [reviews/sprint-5.5.md](../reviews/sprint-5.5.md). One High (a mistyped number of requests passed the check for ever) and 19 Moderate, all
fixed and confirmed; 10 Low listed. Measured on 16 of GitHub's Linux machines side by side: before, at least 10 were shut down with one process at 13 to
15 GB; after, all passed with 11.5 GB or more free. The workflow, run on GitHub on the sample's leak: +109 MB over 5,000 requests, and it failed as it should;
without a leak, +4 to +10 KB over 1,000.
Open for the owner: the wording drafts (info-text.md, "Sprint 5.5 additions"), under which terms people may copy docs/memory-check.yml, and a release, since 4.5.0 to
5.3.1 have the memory fault. The workflow installs 5.5.0, so it works for users only once that version is on nuget.org.
