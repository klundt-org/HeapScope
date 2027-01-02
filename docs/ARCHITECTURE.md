# HeapScope Architecture

Status: living document. Every sprint updates it to match what was actually built.

## 1. Purpose, scope, non-goals

**Purpose.** HeapScope is a desktop memory profiler for .NET applications (.NET 6 to 11; 5 opens unchecked, ADR-002) on Windows,
Linux and macOS (ADR-025; capture on Windows and Linux, and on macOS built and checked on Linux, awaiting validation on a Mac). It serves one primary
workflow: a memory leak is suspected in an ASP.NET Core API, the developer runs the API locally, replays representative
traffic, takes snapshots over time, and uses HeapScope to find what is growing and why it is retained.

**In scope.**
- Discovering local .NET processes and capturing full dumps and gcdumps.
- Loading snapshots into a compact in-memory object graph, cached on disk for fast reopen.
- Type summaries, snapshot diffs, object inspection, simple inspections (duplicate strings, LOH, collections).
- Live counters, live allocations (sprint 4.3) and timed snapshots.
- Reverse references, retention paths, dominator tree, retained sizes, smart leak detectors.
- The dominator tree and the allocation trees as charts, an icicle or a sunburst of the same segments (sprint 4.11, ADR-046).
- What the whole process of a full dump used its memory for, the heap and the rest, and which part grew (sprint 6.1, ADR-047).
- A CLI with the same capabilities as the UI, usable in automation.
- Linux and macOS core dumps read on the system that took them (sprint 2.3.5, ADR-025); capture on Linux since sprint 4.1,
  on macOS since sprint 4.2 (built and checked on Linux, awaiting validation on a Mac).
- Sharing results as an exported analysis the user writes and passes on (ADR-026).

**Non-goals (for now).**
- .NET Framework targets (backlog).
- Reading a dump on another system than the one that took it (but a Linux dump on Windows, ADR-017), containers' own tooling, remote machines (backlog).
- Native memory analysis beyond an overview (backlog).
- Uploading anything. HeapScope never sends data off the machine; a shared result is a file the user passes on.
- Dumps larger than the Medium tier (see section 10). The Large tier is a backlog item.

## 2. Context

```mermaid
flowchart LR
    Dev([Developer])
    subgraph HeapScope
        UI[Desktop app, Avalonia<br/>HeapScope.UI]
        CLI[CLI<br/>HeapScope.Cli]
        W[Analysis worker<br/>HeapScope.Worker, 64-bit]
    end
    Target[(Target .NET process<br/>e.g. ASP.NET Core API)]
    Dumps[(Snapshot files<br/>.dmp / .gcdump)]
    Cache[(Index cache<br/>.hsidx next to snapshot)]

    Dev --> UI
    Dev --> CLI
    UI <-- named pipe, JSON-RPC --> W
    CLI <-- named pipe, JSON-RPC --> W
    UI -- discover, capture, counters --> Target
    CLI -- discover, capture --> Target
    Target -. writes .-> Dumps
    W -- reads --> Dumps
    W <-- reads, writes --> Cache
```

Capture (process discovery, dump writing, live counters) runs in the UI or CLI process through the
Application layer, because it is light and needs the caller's elevation. Everything that touches snapshot
contents runs in the worker.

Capture and sessions (sprint 1.1):
- `HeapScope.Capture`: `ProcessDiscovery` lists processes with a diagnostics port
  (`DiagnosticsClient.GetPublishedProcesses`) with name, working set, private bytes, start time, command line
  (`NtQueryInformationProcess`, limited query rights), runtime version and folder (the loaded `coreclr.dll`; single-file
  apps have none) and elevation. HeapScope's own processes (this pid, and executables under its installation folder,
  the worker included) are never listed or captured, matched by path, not name; the tutorial's sample, in the
  installation's `sample/` folder, is the exception, since it is there to be captured (sprint 3.13, ADR-042). A detail that cannot be read stays
  empty. `WindowsElevationProbe` reads token elevation for targets and for HeapScope itself (one rule): a token that
  cannot be opened for query (elevated, or another user's, such as services running as SYSTEM) or that reports
  elevation means only an elevated HeapScope can dump it. Capture runs on Windows, Linux [4.1] and macOS [4.2] (built and checked on Linux, awaiting validation on a Mac; ADR-025):
  elsewhere `CapturePlatform.EnsureSupported` refuses discovery and capture with a message naming `dotnet-dump`.
  Off Windows `CapturePlatform.ElevationProbe()` gives `UnixElevationProbe` (`Environment.IsPrivilegedProcess`) [2.3.5],
  which on Linux and macOS compares effective user ids: another user's process needs HeapScope run as that user (on Linux
  also as root), since its diagnostics socket is that user's [4.1]. A process's facts come from `/proc` on Linux (`LinuxProcessFacts`) and from libproc and sysctl on macOS (`MacProcessFacts`), and a
  refusal names its Linux cause (`LinuxCaptureRules`: `ptrace_scope`, a container without `SYS_PTRACE`, another
  `TMPDIR`, diagnostics turned off) or its macOS one (`MacCaptureRules`: createdump's `task_for_pid`, a protected folder,
  another `TMPDIR`, diagnostics turned off) [4.2].
- `DumpCapturer`: checks elevation and free space before asking the runtime for a full dump (`DumpType.Full`: module
  images are in the dump, so it never depends on finding the exact module files). The estimate is measured, not
  guessed: the target's committed readable pages from a `VirtualQueryEx` walk (on Linux, since 4.1, the readable
  mappings in `/proc/<pid>/maps`; on macOS, since 4.2 and awaiting validation on a Mac, libproc's regions or, when larger, the physical footprint's
  fallback, plus the shared cache) plus 16 MB of streams; when the walk is denied, private bytes x 1.1 + 384 MB for images
  and mapped files + 16 MB. Free space comes from `GetDiskFreeSpaceEx` on the folder itself (UNC paths and mount points;
  elsewhere `DriveInfo` on the folder, which asks its file system), and 1 GB is always left free, plus room for the dump's index caches (0.9 of the dump, `DumpCapturer.ReserveFor`, since 4.7). The capture's log line
  names the estimate beside the size written, so each system's margin shows in the logs. The dump is
  written to `<name>.dmp.partial` and renamed only on success; an existing file is never overwritten. The runtime's
  createdump runs inside the target under the target's account and cannot be stopped safely, so a cancel waits until
  it has written the file and then deletes it (measured: a 200 ms cancel used to leave a complete 203 MB dump). The
  front ends keep the process alive for that: the CLI gives Ctrl+C up to an hour (System.CommandLine's
  `ProcessTerminationTimeout`; its 2 second default would exit with the dump on disk, and null would turn Ctrl+C off),
  and closing the UI cancels running jobs and waits for them. As a safety net for killed runs, half-written
  `*.dmp.partial` files older than 10 minutes and no longer held are removed when capture starts.
  On Linux a write that failed by chance (the runtime was refused the target's memory and no setting explains it, or a thread
  ended while createdump was stopping it: `LinuxCaptureRules`) is asked for once more, and the log says what the first one was judged by [5.5.2].
  Failures are specific: `ElevationRequiredException`, `InsufficientDiskSpaceException`, `TargetUnavailableException`,
  `DumpFileExistsException`, `DumpWriteFailedException` (runtime errors decoded: disk full, or the target's account
  cannot write the folder, with `--out` as the next step). Progress says the target is paused while its memory is
  written.
- Application: `SessionLibrary` keeps sessions under `%LOCALAPPDATA%\HeapScope\sessions` (`Sessions:Root`; a relative
  root is under `%LOCALAPPDATA%\HeapScope`), one folder per session (`yyyyMMdd-HHmmss[-name]`, claimed by creating its
  `session.json` exclusively, so parallel runs never share one) with `session.json` (format version 1: name, created,
  last opened, snapshots with id, file, label, kind, source, process, runtime version and folder, capture time, size, and since 4.4 its heap's time;
  since 3.4 `Runs`, the monitoring runs with their process, interval, rules, kind, start and end, timeline and trace
  files, the ids of their snapshots and forced collections, and since 4.4 how far the clock moved against the recording; unknown members are kept on save, on the document and on
  each run, so an older build never drops what a newer one wrote). Since 3.4 a snapshot of a session is deleted with
  its index caches and sidecars (next to it and in the fallback folder, named by Core's `IndexCachePaths`), and a session
  whole; only files inside the session folder are deleted (no link is followed; dumps a session records elsewhere are
  kept and listed), a session written into by a capture or a run (`MarkInUse`) or the current one is refused, the
  front end refuses open snapshots, shows the files (`PlanSnapshotDeletion`, `PlanSessionDeletion`) and confirms every
  deletion, and a file that cannot be deleted is reported with `session.json` kept so the session stays listed. Every change is a
  read-modify-write under a cross-process lock file (`session.lock`) with a unique temporary file flushed to disk.
  Since 3.6 (peer review P1) one type, `SessionDocumentFile`, owns the document's file protocol: readers take no lock
  and open it sharing read, write and delete (a reader never makes a writer's replace fail; before, a reader made the
  replace fail on Windows and the capture or run went unrecorded) and retry briefly when another program holds it; the
  replace retries for up to 5 seconds; `Read` says whether a folder's document is read, missing or unreadable and why.
  The current session is replaced by a new one only when its folder or document is gone: an unreadable one (damaged,
  held, another format version) fails with `SessionUnreadableException` and a next step instead of moving the next
  captures into a new session. The current folder has its own gate, never held across file work, so `CurrentFolder`
  answers while an update waits for `session.lock`.
  The current session is created when the first capture passes its checks (a refused capture leaves no folder), or
  chosen with `Open` (Home's Open, CLI `--session`). `CaptureService` (behind `ICaptureService`) lists processes off
  the calling thread, runs captures as tracked jobs with collision-free file names into the session that was current
  when the capture started, copies the target's DAC (`mscordaccore.dll`; on Linux `libmscordaccore.so` with
  `libcoreclr.so`, sprint 4.1; on macOS `libmscordaccore.dylib` with `libcoreclr.dylib`, 4.2) to `dac\<file version>\` next to the dump (the loader searches every `dac` folder
  there; the dump stays readable after the runtime on this machine is updated, for self-contained apps, and with several
  runtimes in one session) and, since 3.6, trusts that copy by its SHA-256 (`TrustedDacs`, ADR-035),
  records the snapshot, and logs start, end and failures. Every capture states that the dump
  contains secrets and where it was written. Front ends see only Application types: `ICaptureService`, `ProcessEntry`
  (with `ProcessElevation` and `NeedsAdministrator`) and `CaptureFailedException` with a `CaptureFailure` reason (the
  architecture test caught the first draft using Capture types in UI and CLI).

## 3. Solution layout and layers

```
HeapScope.sln
build/                         Shared MSBuild targets (worker and sample deployment next to UI and CLI); the gate, test, fixture
                               dump, publish, license, package and SkiaSharp native scripts shared by CI and the local
                               gate (sprint 3.6, ADR-038); release archives, the CLI's dotnet tool and the checks that
                               run them as a user would (sprint 3.9, ADR-039); the demo data, screenshots and the
                               app's icon, by hand (sprint 3.10, ADR-040)
src/
  HeapScope.Core               Domain model: snapshot abstraction, capability model, compact graph,
                               type table, root model, string table; the data folder, private files and the user's
                               settings every process shares (sprint 3.12); the machine's and the process's memory
                               (SystemMemory, ProcessMemory, sprint 4.7); a load's references in a mapped
                               private temporary file (EdgeStore, 4.7). No dependencies at all.
  HeapScope.Analysis           Algorithms over the compact graph.
  HeapScope.Storage            On-disk index cache format, versioning, read/write.
  HeapScope.Capture            Process discovery, dump/gcdump capture, live counters, timed snapshots.
  HeapScope.Loaders.ClrMd      Full dump -> compact graph.
  HeapScope.Loaders.GcDump     gcdump -> compact graph (sprint 1.8).
  HeapScope.Loaders.Trace      EventPipe trace -> sampled allocations (sprint 2.5, ADR-028), also while it is recorded (ADR-037).
  HeapScope.ThirdParty.GcDump  Vendored MIT gcdump reader and writer from dotnet/diagnostics (PerfView code), sprint 1.8.
  HeapScope.Contracts          IPC DTOs and service interfaces shared by UI, worker and CLI.
  HeapScope.Worker             Out-of-process analysis host (64-bit).
  HeapScope.Application        Use cases: worker client and lifecycle, job tracking, sessions, capture
                               orchestration. UI-agnostic.
  HeapScope.UI.ViewModels      View models and the services they use, without a UI toolkit (sprint 2.3.6).
  HeapScope.UI                 The desktop app on Avalonia (Windows, Linux, macOS; sprint 2.3.6, ADR-025): shell,
                               views, controls, smoke runs. Executable HeapScope.
  HeapScope.Cli                Command line front end.
  HeapScope.Sample             The tutorial's sample (sprint 3.13, ADR-042): executable heapscope-sample, a .NET process
                               with problems planted on purpose, scenario by scenario, shipped in sample/ beside the app
                               and the CLI. References fixtures/Leaks.
tests/
  Shared/                      Helpers compiled into every test project (the repository root finder, sprint 1.9; the
                               per-test data folder, sprint 3.8)
  SharedSession/               Compiled into the integration, view model and UI tests: `TestSessions`, the one way a test
                               opens a snapshot session, with a fixed memory budget (sprint 3.12).
  SharedCapture/               Compiled into the tests that capture: `HeldDumpWriter`, which holds a capture while it writes
                               so a cancel or a second capture meets it there (sprint 3.12, task 11).
  SharedSample/                Compiled into the Application and view model tests: `FakeSampleStarter`, the tutorial's
                               sample as tests see it (sprint 3.13).
  HeapScope.Core.Tests
  HeapScope.Analysis.Tests     Synthetic graphs with known answers.
  HeapScope.Storage.Tests
  HeapScope.Loaders.ClrMd.Tests DAC lookup (local only) with real PE files; the load meter; on each CI system's fixture dump
                               the missing DAC rules and the object walk against ClrMD's (sprint 3.12). The loader's
                               known answers run in Integration.Tests.
  HeapScope.Capture.Tests      Capture preflight (elevation, disk, partial files) with fakes; the real probe.
  HeapScope.Application.Tests  Job tracking, logging and worker client logic with fakes.
  HeapScope.Cli.Tests          The CLI in process: usage errors, tables as text, cells by name (sprint 3.8).
  HeapScope.Worker.Tests       Worker internals: result set store, progress throttling, error mapping; the trace file check [4.2.1].
  HeapScope.UI.ViewModels.Tests View model tests (no windows are shown; they run on every system).
  HeapScope.UI.Tests           The app's views on Avalonia's headless platform: every page, the grids over 1.5 million
                               rows, the attribution markup and the themes (sprint 2.3.6).
  HeapScope.Architecture.Tests Enforces the dependency rules below.
  HeapScope.Integration.Tests  Real worker processes, fixtures, real dumps, known answers. References Storage,
                               Analysis and the three loaders to test them in process, and runs the built CLI and app.
                               Targets net10.0 and runs on Windows and, since sprint 4.7, Linux (light tier; the tests
                               of what only Windows has skip there and say why).
  HeapScope.Benchmarks.Tests   The benchmarks' rules on recorded numbers (`UiStallAttribution`, sprint 3.12).
  HeapScope.Sample.Tests       The sample's scenarios and command line, and the Learn page's lessons against them and the
                               wording table (sprint 3.13).
perf/
  HeapScope.Benchmarks         Console benchmarks against the budgets (synthetic 50M-object graph etc.) and the
                               trace readers (`trace-report`, `ui-stalls`, `cpu-profile`).
.github/workflows/ci.yml       CI on GitHub's runners: Windows and Linux, and the builds per system (sprints 2.3.5,
2.3.6; no macOS runners since 2026-10-31).
.github/workflows/fuzz.yml     Nightly mutation tests with more iterations (sprint 3.7).
.github/workflows/release.yml  Release builds (win-x64 .zip; linux-x64 and macOS .tar.gz, the macOS ones awaiting validation on a Mac; the CLI's dotnet tool), SBOM, checksums
                               and attestations (sprint 3.7; ADR-039); a draft, built and run, published last (sprint 4.8).
.github/workflows/skia-native.yml SkiaSharp's native library built without the DNG SDK and piex (ADR-038).
fixtures/
  Leaks                        Shared leak implementations and semantic fixtures (namespace Fixtures.Leaks).
                               Leaks, LeakyApi and LeakyConsole build for net6.0 to net10.0 (sprints 4.7 and 5.6;
                               HEAPSCOPE_FIXTURE_RUNTIME picks the one the tests run), and for net11.0 by its own SDK
                               (build/net11-fixtures.sh, sprint 5.2).
  LeakyApi                     ASP.NET Core API with switchable, scalable leaks.
  LeakyConsole                 Minimal console leaker for fast tests.
  LoadGen                      Load generator for LeakyApi; also captures dumps for the scripts.
  DenseHeap                    Grows a dense heap of real Roslyn compiler objects (about 3 references per object)
                               to a target size and waits to be dumped (sprint 1.2).
  LeakyWpf                     A WPF app in code only (no window shown) that makes the WPF leaks and their live look-alikes
                               (sprint 4.12); net6.0 to net10.0 (4.13, 5.6) and net11.0-windows (5.2) with Windows targeting, run on Windows only.
  KnownAnswers                 One JSON file per leak: what the analysis must find.
  scripts/                     Scripts producing Small and Medium sample dumps.
```

Changes from the kickoff layout, with reasons:
- `HeapScope.Application.Tests`, the UI tests and `HeapScope.Architecture.Tests` were added so
  that each concern has a fast, focused test project. The architecture test is its own project so that it
  can reference every source project without blurring any other test project's purpose.
- `perf/HeapScope.Benchmarks` holds measurements that are too slow or too memory hungry for the unit test run.
- `fixtures/KnownAnswers` makes the known answers a first-class, shared input of tests and detectors.
- `build/` holds the target that places the worker beside the UI and CLI executables (section 3.1).

The code map, what each project holds and the sprint that added it, is in
[architecture/code-map.md](architecture/code-map.md).

### 3.1 Dependency rules

```mermaid
flowchart TD
    UI[UI] --> VM[UI.ViewModels]
    UI --> App[Application]
    UI --> Con[Contracts]
    VM --> App
    VM --> Con
    Cli[Cli] --> App
    Cli --> Con
    Smp[Sample] --> Lk[fixtures/Leaks]
    App --> Con
    App --> Cap[Capture]
    App --> Core
    Wk[Worker] --> Con
    Wk --> Ana[Analysis]
    Wk --> Sto[Storage]
    Wk --> LC[Loaders.ClrMd]
    Wk --> LG[Loaders.GcDump]
    Wk --> LT[Loaders.Trace]
    LT --> Core
    LG --> TP[ThirdParty.GcDump]
    Cap --> TP
    Wk --> Core
    Ana --> Core
    Sto --> Core
    LC --> Core
    LG --> Core
    Cap --> Core
```

| Project | May reference (solution) | May reference (packages, besides Microsoft.Extensions.*) |
|---|---|---|
| Core | nothing | nothing |
| Analysis | Core | System.IO.Hashing (duplicate strings, sprint 1.6) |
| Storage | Core | System.IO.Hashing |
| Capture | Core, ThirdParty.GcDump | Microsoft.Diagnostics.NETCore.Client, TraceEvent |
| Loaders.ClrMd | Core | Microsoft.Diagnostics.Runtime |
| Loaders.GcDump | Core, ThirdParty.GcDump | Microsoft.Diagnostics.Tracing.TraceEvent |
| Loaders.Trace | Core | Microsoft.Diagnostics.Tracing.TraceEvent (sprint 2.5) |
| ThirdParty.GcDump | nothing | Microsoft.Diagnostics.NETCore.Client, TraceEvent (vendored code, sprint 1.8) |
| Contracts | nothing (ADR-016) | StreamJsonRpc allowed for attributes; none referenced today |
| Worker | Core, Contracts, Analysis, Storage, Loaders.* | StreamJsonRpc |
| Application | Core, Contracts, Capture | StreamJsonRpc |
| Cli | Application, Contracts | System.CommandLine |
| UI.ViewModels | Application, Contracts | CommunityToolkit.Mvvm |
| Sample | fixtures/Leaks only (sprint 3.13, ADR-042) | none, not even Microsoft.Extensions.* |
| UI | Application, Contracts, UI.ViewModels | Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Controls.DataGrid, Avalonia.Headless, Avalonia.Fonts.Inter, CommunityToolkit.Mvvm (MIT packages, ADR-025; the Inter font in its package is SIL OFL 1.1, allowed for fonts only, ADR-040) |

Rules:
- Core references nothing, not even Microsoft.Extensions.*. It holds domain types and data structures, plus the data
  folder, private files and user settings every process shares, and (since 4.7) the readings of memory every process needs: it
  calls the system for those only (GlobalMemoryStatusEx, /proc and cgroup files, sysctl, proc_pid_rusage), and since 4.8, run with
  sudo on Linux, to know the invoking user and give that user what HeapScope writes (`InvokingUser`: /etc/passwd and `lchown`),
  nothing else. The
  graph builder may create a private temporary file and map it read-only (the base library's memory-mapped files, its only
  `unsafe` code), for a load's references (graph-format.md 6.3).
  ThirdParty.GcDump references no Microsoft.Extensions.* either.
- UI and UI.ViewModels never reference Loaders, Analysis, Storage, Capture, Worker or any diagnostics library directly
  (diagnostics libraries do load into the UI process, through Capture via Application). UI.ViewModels references no
  UI toolkit, so its tests run on every system.
- UI, UI.ViewModels and Cli use no Core types. Everything they show comes through Application or Contracts, whose wire
  vocabulary (snapshot kind, capabilities, capability descriptions) is defined in Contracts (ADR-016).
- A build-order-only reference (`ReferenceOutputAssembly="false"`) to the Worker project is allowed from
  UI, Cli and Integration.Tests; it ensures the worker is built and deployed next to them, without making
  any worker type visible. The same holds for the Sample project (sprint 3.13), deployed in `sample/`.
- `HeapScope.Architecture.Tests` checks every `src/**/*.csproj` against the table using the evaluated restore
  graph (`obj/project.assets.json`, so references added by imported props and targets count) plus build-order-only
  references from the project and the shared targets it imports. It also checks every compiled assembly reference
  (solution assemblies and the governed package assemblies) against the same table.

### 3.2 Page model (ADR-044, ADR-045)

The Snapshots page keeps an analysis per open snapshot (`SnapshotAnalysisViewModel`): its tabs, each a workspace
(`SnapshotWorkspaceViewModel`) with its own types grid, analysis path and retainers, and the inspections they share. The page
shows the selected snapshot's current tab, and its views bind through the page to it; switching snapshots or tabs shows them as
they were and queries nothing, and closing a tab or a snapshot disposes what it held. Compare, Trend and the bookmarks belong to
the page, across snapshots. Every link is a `NavigationTarget`: a tab routes a link of its snapshot into itself and hands one
into another snapshot to the page, which shows that snapshot's current tab and refuses a link of a snapshot no longer open. The
page tells the worker which snapshot and tab are shown, so the worker's result set store evicts the other snapshots' sets first,
then the shown snapshot's other tabs' (process-model.md). A view model file stays at 600 lines or fewer, split along its parts (DEVELOPER.md 4).

## 4. Process model and IPC

Three kinds of process (the app, the CLI, the analysis worker) and the tutorial's sample, how the worker is started, watched and restarted, the
JSON-RPC transport and its contracts with the protocol version history, progress and cancellation, and large result sets
read in pages. Full text: [architecture/process-model.md](architecture/process-model.md).

- 4.1 Processes
- 4.2 Lifecycle
- 4.3 Crash handling
- 4.4 Transport and contracts
- 4.5 Progress and cancellation
- 4.6 Large result sets

## 5. Snapshot abstraction and capability model

The snapshot abstraction every loader implements, the capability model that decides what a snapshot kind can answer, and
what a gcdump can and cannot show. Full text: [architecture/snapshots.md](architecture/snapshots.md).

- 5.1 Abstraction (HeapScope.Core)
- 5.2 Capabilities
- 5.3 gcdumps (sprint 1.8)

## 6. Compact graph format (ADR-005)

The compact struct-of-arrays object graph (ADR-005) with its root and reference semantics, the memory budget per object,
how it is built, how it extends, the in-memory and mapped modes (ADR-015) and its limits. Full text:
[architecture/graph-format.md](architecture/graph-format.md).

- 6.1 Data structures
- 6.2 Memory budget per object
- 6.3 Building
- 6.4 Extending without redesign (2.x)
- 6.5 Memory modes (ADR-015)
- 6.6 Limits

## 7. Index cache (ADR-006)

The index cache next to a dump (ADR-006): its layout, location, atomic writing, validation on open, signature (ADR-036),
memory modes and sidecars. Full text: [architecture/index-cache.md](architecture/index-cache.md).

## 8. Threading model

Which thread does what in the app, the CLI and the worker, and the rules that keep the UI responsive. Full text:
[architecture/threading.md](architecture/threading.md).

## 9. Worker memory and GC settings

The worker's GC settings, heap count and memory reservations. Full text:
[architecture/worker-memory.md](architecture/worker-memory.md).

## 10. Scale targets and budgets

The Small, Medium and Large tiers and the time and memory budgets measured against them. Full text:
[architecture/budgets.md](architecture/budgets.md).

## 11. Error handling and logging

Error codes and messages, the log files and what each area logs so a contested result can be backed up, and what is
never logged. Full text: [architecture/logging.md](architecture/logging.md).

## 12. Security and privacy

Dumps as sensitive and untrusted input, local-only operation, DAC trust (ADR-035), crafted input, signed caches, private
files, session paths, the supply chain and releases. Full text:
[architecture/security-privacy.md](architecture/security-privacy.md).

## 13. Architecture Decision Records

One file per ADR; the index with titles and amendments is [adr/README.md](adr/README.md).

## 14. Package versions
The table matches `Directory.Packages.props`, the authoritative list.

| Package | Version | License | Used by |
|---|---|---|---|
| Microsoft.Extensions.Hosting (+ Abstractions, Logging.Abstractions, Options) | 10.0.16 | MIT | Worker, Application, Capture, Cli, UI |
| System.IO.Hashing | 10.0.16 | MIT | Storage, Analysis |
| StreamJsonRpc | 2.26.154 | MIT | Worker, Application |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | UI.ViewModels, UI |
| Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Headless | 12.2.2 | MIT (natives: ANGLE BSD-3, SkiaSharp and HarfBuzzSharp MIT; SkiaSharp's native library in published builds is HeapScope's own build without the DNG SDK and piex, ADR-038) | UI, UI tests (2.3.6) |
| Avalonia.Fonts.Inter | 12.2.2 | MIT (the Inter typeface in it is SIL OFL 1.1, allowed for fonts; ADR-040) | UI (shipped since 3.10) |
| Avalonia.Controls.DataGrid | 12.1.2 | MIT | UI (2.3.6) |
| System.CommandLine | 2.0.16 | MIT | Cli |
| Microsoft.Diagnostics.Runtime (ClrMD) | 4.2.751201 | MIT | Loaders.ClrMd |
| Microsoft.Diagnostics.NETCore.Client | 0.2.756701 | MIT | Capture |
| Microsoft.Diagnostics.Tracing.TraceEvent | 4.0.2 | MIT | Capture (Loaders.GcDump in 1.8, Loaders.Trace in 2.5) |
| Microsoft.CodeAnalysis.CSharp | 5.13.0 | MIT | DenseHeap fixture |
| xunit.v3 | 4.0.4 | Apache 2.0 | tests |
| Shouldly | 4.3.0 | BSD 3-Clause | tests |

Tests run on Microsoft.Testing.Platform (`global.json` opts in), which xunit.v3 4.x requires with the .NET 10
SDK; `Microsoft.NET.Test.Sdk` and the VSTest adapter are therefore not used.

## 15. Shared product information
`HeapScope.Contracts.ProductInfo` holds the product name and version (from the informational version without
source revision). It lives in Contracts because UI, CLI and worker all reference Contracts, and UI and CLI may not
reference Core directly. `heapscope-cli --version` prints exactly this value.

Executable names: the desktop app is `HeapScope` (`HeapScope.exe` on Windows), the CLI is `heapscope-cli`, the worker is
`HeapScope.Worker` (each with `.exe` on Windows). The UI and CLI names must differ by more than case, because Windows
file names are case insensitive and both assemblies meet in the architecture test's output folder.
