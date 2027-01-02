# HeapScope release notes

Each sprint sets the version to its number (sprint 3.5 is version 3.5.0); a version between sprints raises the last number (5.5.1). A version is released when the owner says
so: it is merged into `main`, tagged `vX.Y.Z` and published as a GitHub Release whose notes are the sections since the
previous release, after a first line pointing to [INSTALL.md](INSTALL.md), which takes you from download to a first
snapshot. Versions without a release are listed too, so every change can be traced to its sprint. The CLI's package on nuget.org carries notes of its own, the changes to the CLI
since its previous version there (`src/HeapScope.Cli/package-release-notes.txt`); every version updates both.

| Version | Released |
|---|---|
| 5.6.0 | 2026-12-31, `v5.6.0` |
| 5.5.3 | 2026-12-30, `v5.5.3` |
| 5.5.2 | 2026-12-29, `v5.5.2` |
| 5.5.1 | 2026-12-26, `v5.5.1` |
| 5.5.0 | 2026-12-25, `v5.5.0` |
| 5.3.1 | 2026-12-24, `v5.3.1` |
| 5.1.0 | 2026-12-06, `v5.1.0` |
| 4.13.0 | 2026-12-01, `v4.13.0` |
| 4.12.0 | 2026-12-01, `v4.12.0` |
| 4.5.0 | 2026-11-25, `v4.5.0` |
| 4.2.1 | 2026-11-24, `v4.2.1` |
| 4.2.0 | 2026-11-24, `v4.2.0` |
| 3.13.2 | 2026-11-20, `v3.13.2` |
| 3.13.1 | 2026-11-19, `v3.13.1` |
| 3.13.0 | 2026-11-17, `v3.13.0` |
| 3.9.0 | 2026-11-02, `v3.9.0` |
| 3.8.0 | 2026-10-31, `v3.8.0` |
| 3.5.0 | 2026-10-29, `v3.5.0` |
| 2.2.0 | 2026-10-25, `v2.2.0` |

Everything else was built on `develop` and first shipped in the next release above it.

## 6.1.0: The whole process (sprint 6.1)

- **Memory tab.** When the system says a process is large, a full dump now shows what all of its memory is used for: objects, free space and heap memory
  kept without objects, the runtime's data, compiled code, thread stacks and everything else. A line at the top names the largest part and where to look next.
- **Which part grew.** Choose an earlier dump to compare with, and each part shows its change.
- **On the command line:** `heapscope-cli memory app.dmp`, with `--baseline before.dmp` to compare, as text, JSON or CSV.
- **What a dump cannot tell, it says.** A Linux dump records what was mapped, not how much of it was in use. A dump of .NET 6 or 7 does not name what
  the garbage collector keeps empty. A Windows and a Linux dump compare by their objects only. A gcdump records none of this.
- A DAC that is not trusted, for a .NET that gets no security updates any more: the message no longer suggests installing that .NET.

## 5.6.0: .NET 6 and 7 (sprint 5.6)

- **HeapScope now supports .NET 6 and 7**, for the apps still running on them. Its answers are checked against known results on every change, on
  Windows and Linux, as for .NET 8 to 11. A dump of either opens without the note that its answers are not checked.
- **It says when it cannot tell whether two dumps are of one run of an app.** From .NET 8 on, HeapScope notices when an app or its container restarted
  between two dumps. A dump of .NET 6 or 7 does not show that, so the growth checks, Compare and `set --compared-with` ask you to check.
- **A failed full dump of .NET 6 on Linux names the likely cause.** .NET 6 gives only an error number, so HeapScope looks at the system's settings, and
  tries once more when nothing there explains it.
- **A missing DAC is named by a version you can look up**, such as .NET 6.0.36, not only 6.0.3624.51421. For a .NET that gets no security updates any
  more, HeapScope suggests downloading that one file from Microsoft instead of installing the old .NET.

## 5.5.3: Downloads ask for the missing DAC only

- **Fixed: with Download missing DACs from Microsoft turned on, HeapScope could ask Microsoft's symbol server for more than the DAC.** A request could
  name any module of the dump, your own libraries included, even when the DAC was already on your computer. HeapScope now asks only when the DAC is
  missing, and only for the DAC. The setting is off by default, and a dump's contents were never sent.

## 5.5.2: A full dump on Linux could fail by chance

- **Fixed: about 1 in 700 full dumps of a .NET 8 or 9 app on Linux failed, and HeapScope wrongly blamed the output folder.** .NET itself is
  sometimes refused access to the app's memory for a moment. HeapScope now tries once more by itself. If that fails too, it says what happened and
  suggests a gcdump, which does not need that access.
- A full dump also gets a second try when a thread of the app ends just as .NET is stopping it, which is rarer still.

## 5.5.1: Some .NET 9 dumps could not be opened on Linux

- **Fixed: about 1 in 100 dumps of a .NET 9 app on Linux could not be opened.** "The analysis worker stopped unexpectedly" came back each time the
  same dump was opened. Nothing is wrong with those dumps: they open with this version. It affects 4.12.0 to 5.5.0.
  We saw it with .NET 9 on Linux only; newer .NET versions and Windows could be hit too.

## 5.5.0: Memory checks in builds (sprint 5.5)

- **Fixed: opening a full dump of a Server GC app could use up all memory.** This happened on Linux, with full dumps of web apps, since 4.5.0:
  HeapScope read past the end of one of .NET's own lists, and could go on without end. It now counts the list first and never reads past it. If you
  use 4.5.0 to 5.3.1 with such dumps, update.
- **A memory check for your builds**: copy one file into your GitHub repository, change a few lines, and a pull request that makes your web
  app's memory grow too much fails, with the types that grew. See [Memory checks in builds](docs/memory-checks.md), which also has the
  commands for other build systems.
- **`diff --fail-on-growth` no longer decides on an incomplete capture**: it used to warn and still pass or fail; now it ends with 1 and asks
  for new captures.

## 5.4.0: An easy first run (sprint 5.4)

- **Try it with one line**: with the .NET 10 SDK, `dnx HeapScope.Cli -- <command>` runs the command line without installing it. The
  README's "Get started" finds a leak that way, in HeapScope's own sample.
- **Tabs show their whole name**: the last letter of the selected tab was cut off since 5.2.0, and choosing a tab moved the others.
- **A log says when `dnx` ran HeapScope**, where it said a build from source.
- **README**: new pictures of today's app.
- "Why alive" says "1 path", not "1 paths".

## 5.3.1: The first full release, with no warranty said plainly

- **The first full release**: earlier ones were marked pre-release on GitHub. 5.3.0 was tagged but not published, so this one brings its
  changes too.
- **No warranty, said plainly**: the About page and the README say that HeapScope comes with no warranty, as its license always has
  (sections 15 and 16).

## 5.3.0: Linux dumps on Windows (sprint 5.3)

- **Linux container dumps open on Windows**: turn on "Download missing DACs from Microsoft" on the Settings page, or add
  `--allow-symbol-server`. HeapScope then gets the one file it needs from Microsoft; the dump's contents are never sent. This works for the .NET
  Microsoft builds, its Alpine images included. For a .NET that a Linux distribution builds, HeapScope says that Microsoft has no such
  file and that the dump opens on Linux.
- **A guide**: [docs/containers.md](docs/containers.md) has the commands to take a dump in Docker and Kubernetes.
- **Downloads are HeapScope's own**: they are kept in its data folder, used again with downloads off, and deleted by Purge all.
- **Growth between containers**: every container's app is process 1, so HeapScope now looks at the objects that never move to tell two
  runs apart, and says so. A Linux dump does not record when it was taken, so HeapScope compares such dumps in the order you give and
  asks you to check it, where it could refuse a copied file before.
- **.NET 8 to 11** is what HeapScope promises to analyze. Older versions from .NET 5 still open, with a note.
- A module path in a dump can no longer make HeapScope contact a network share.

## 5.2.0: .NET 11 dumps, and running on .NET 11 (sprint 5.2)

- **.NET 11 dumps**: HeapScope's answers are now checked on every change against dumps of .NET 11, as they are for .NET 8, 9 and 10.
- **Async calls of .NET 11**: a project can have its async methods compiled the new way (runtime async), which leaves no state machine in
  the dump. The "Async methods that never complete" detector counts these calls too, by method. Those it cannot name are said as not
  checked, never as "0 found".
- **Event handlers**: .NET 11 keeps the subscribers of an event elsewhere, so 5.1 did not see those of an event with more than one, and its
  WPF value-changed detector stopped with an error. Both read .NET 11 now. If a later .NET moves them again, the detectors say what they did
  not check.
- **Server GC processes on .NET 11**: 5.1 always said it could not check all their GC handles, and refused the unreachable objects and
  type growth. Now it can. A dump first opened with an older version keeps the old answer until you run
  `heapscope-cli open <dump> --rebuild`; its note says so.
- **The dotnet tool on .NET 11**: `heapscope-cli` runs on a newer .NET when .NET 10 is not installed. It still uses .NET 10 where it is there.
- **Show in dominator tree** is off for a row that names no type or object, where it did nothing.
- Limited: a runtime async method of a generic type shows T for a type argument that is a class, since the dump does not say which.

## 5.1.0: Steady CI: the recording start and the churn test (sprint 5.1)

- **Where a recording's start went**: an allocation recording's start (in a monitoring run, on the Allocations page or with the
  CLI's `trace`) logs each of its steps with its time, whether it starts, fails, gives up or is stopped. A start that gives up
  also logs whether the process was alive and how busy HeapScope was, which helps tell a frozen process from a busy computer.
- **A bounded names step**: the short session that names the methods compiled before a live recording takes 15 s at most, its
  stop included, so a process that does not answer is reported within about 45 s.
- **More tags on nuget.org**: the CLI's package lists the project's GitHub topics as its tags.
- Limited: a process that does not answer the start of a recording within 30 s is reported as before ("did not answer the start
  of a recording"); asking it a second time is kept for when a user's log shows the need.

## 4.13.0: WPF detectors on .NET 8 and 9, and handlers from closed views (sprint 4.13)

- **WPF on .NET 8 and 9**: the three WPF leak detectors are checked against the WPF of .NET 8, 9 and 10, with the same answers.
- **Handlers piling up**: the value-changed detector also finds handlers piling up on an element still in use, such as the view
  models of closed views still watching the main window: 10 or more of one type that only WPF keeps. A handler made by a lambda
  counts as the object it was made in, and helpers that hold another element in use (one per column, say) are not counted.
- **Said, not guessed**: what the detector could not read or trace is said as not checked, never taken for live; a dump without its
  static fields (a heap dump of .NET 8 taken on Windows) is refused by the WPF detectors with what to capture, instead of "0 found".
- Limited: weak event wrappers and piles of several view model types on one element are not told apart yet; where WPF's type
  information is missing from a dump, helpers cannot be told from a pile, and the answer says so.

## 4.12.0: WPF leak detectors (sprint 4.12)

- **WPF leak detectors**: in a dump of a WPF app, three new leak detectors find what only WPF itself keeps alive: binding sources
  without change notification (WPF binding leaks), collections without change notification bound to an items control (WPF
  collection binding leaks), and handlers added with DependencyPropertyDescriptor.AddValueChanged and never removed. What the app
  still reaches, such as the bindings of an open window, is not counted. Each reports a type once it has 10 such objects.
- **Does not apply**: in a process without WPF these detectors say they do not apply, with why and what to do, instead of "0 found":
  on the Inspections tab (listed last in their group, not run) and in `inspect` (exit 0; JSON without a count, CSV with the reason).
- Limited: x:Name leaks (an element out of the tree but still in its name scope) are not detected, since one kept out on purpose looks
  the same; the WPF holders were verified on .NET 10's WPF only; a DataView or BindingList bound to an items control is left out.

## 4.11.0: Sunburst (sprint 4.11)

- **Sunburst**: the Retainers tab draws what its focus keeps alive as an icicle or, by your choice, a sunburst of the same chart:
  the focus in the center and each level a ring around it, each arc's angle its share. Hover names an arc, a click selects it and
  a double-click focuses on it, as with the icicle's bars. Each tab keeps the shape you chose.
- **A chart of the allocation trees**: the Allocations page draws its back traces or call tree above the tree, as an icicle or a
  sunburst. A click on a segment opens its row in the tree, and a selected row lights its segment.
- Limited: the allocation chart shows six levels and leaves out frames under 0.1 percent of the sampled bytes with what lies below
  them (the tree lists every frame); a trace still being recorded has none; the shape is not kept across restarts.

## 4.10.0: Analysis tabs (sprint 4.10)

- **Analysis tabs**: open several tabs on one snapshot, each with its own types grid (filter, sort, grouping), analysis path and
  Retainers tab, to follow two leads in one dump without losing either. New tab (Ctrl+T, Cmd+T on macOS) starts at the types grid;
  Close tab (Ctrl+W) closes the one shown. The inspections run once per snapshot and are shared by its tabs.
- **Links land in their tab**: a link from a tab's views opens in that tab; a link into another open snapshot shows that
  snapshot's current tab.
- **The tab on screen keeps its results first**: the worker lets go of other snapshots' result sets first, then of the other tabs',
  and the log names the tab of every path step and link.
- Limited: at most 8 tabs per snapshot, and the last one cannot be closed (close the snapshot instead); tabs are not kept across
  restarts; opening a row in a new tab comes later.

## 4.9.0: Workspaces (sprint 4.9)

- **Each open snapshot keeps its own work**: switching between open snapshots shows each one's types grid (filter, sort,
  grouping), analysis path, inspections and Retainers tab as you left them, without running anything again. Inspections
  still running when you switch away stop, and run again when you come back.
- **A link into a snapshot you closed** (a bookmark, a Compare row, an inspection row) says so instead of opening in another
  snapshot; open the dump again to look there.
- **Fewer re-runs**: the worker keeps the results of the snapshot on screen first, and more of them (128 result sets), and lets
  go of a closed snapshot's at once.
- Limited: several analyses of one snapshot side by side (analysis tabs) come in 4.10.

## 4.8.0: Ready to release (sprint 4.8)

- **Getting help** has one place: HeapScope's issues on GitHub, with forms for a bug, a wrong result and a question, and SUPPORT.md
  saying what to include. Issues are public, so it asks for the lines of a log around a message, never a whole log. The About page
  links to it, and Copy details carries the id of the last unexpected failure.
- **A missing DAC is not a dead end**: the Settings page (and `heapscope-cli settings`) has the DAC folder and, off by default and
  asking first, downloads from Microsoft's symbol server. A folder HeapScope cannot search is refused or named, and INSTALL says
  where HeapScope looks and how to copy a DAC.
- **sudo on Linux** works as written: HeapScope keeps your data folder and gives you what it writes, the dump included; the advice
  gives the full path. Run that way, it ignores a DAC folder and download choice saved in the app, which your own programs could change.
- **The command line's JSON** is versioned: every `--format json` output starts with `"Format": 1` (docs/cli-output.md). `inspect`
  without a name now writes an object whose `Inspections` member is the list it wrote before.
- **The worker**: a crash banner stays until you dismiss it; Restart worker in the status bar ends a worker that stops answering
  (it asks first), and what it ends says so.
- **When something goes wrong**: the app writes a crash report and offers it at its next start; a log that cannot be written is said
  once; a full dump opened as administrator or root says its DAC runs with those rights.
- **Large dumps**: after a first load switches to mapped mode the worker returns the graph's memory (50 MB kept on a 2 GB dump, from
  743 MB).
- **Releases** are built, run and attested before they are public.
- **Limits**: the capture refusal's sudo advice does not give the full path yet; the macOS packages are still untested.

## 4.7.0: Runtimes, Linux and large heaps (sprint 4.7)

- **Dumps of .NET 8 and 9** are tested as .NET 10's are, on Windows and Linux. A dump of another version opens with a note that
  its answers are not tested; one from before .NET 5 says it is not supported and what to use instead.
- **A heap dump of .NET 8 taken on Windows** leaves out the memory that holds static fields. HeapScope now says so, and does not call
  what only statics hold unreachable or report a clean growing static collections check; a full dump has them.
- **Thread statics** root what they hold, struct ones included, on every runtime.
- **Large dumps use less memory**: opening an 8 GB dump for the first time peaked at 3.6 GB, down from 5.3 GB; its references go to
  a private temporary file while it loads (about 4 bytes each), deleted when the snapshot closes. Opening one checks the memory it
  needs against what the machine has, read the same way on Windows, Linux (cgroups included) and macOS.
- **Recordings start at once** on an idle process (one could wait a minute before its first bytes), and a recording's limit is
  512 MB by default, lowered to fit the machine.
- **Linux**: the app's tests run there in CI, its window under a virtual display.
- **Limits**: a snapshot kept in memory keeps the references' file until it closes; after a large dump switches to mapped mode the
  worker keeps about 1 to 2 GB it no longer needs (Backlog, 4.8). Older index caches are rebuilt when opened again.

## 4.6.0: Right answers (sprint 4.6)

- **A clean answer means checked**: a leak detector that could not read some of what it checks says how many, and one that could read
  none of it says so instead of "0 found". The growing static collections detector also says how many collections of generic statics it
  could not check.
- **Grids show nothing of the snapshot before**: after another snapshot or pair is chosen, or when its query fails.
- **A process stopped in a debugger no longer hangs HeapScope**: stopping a recording, the counters or a forced collection, and closing
  the app, give up after a while and say so.
- **Struct statics are named by their field** in retention paths and roots. Opening a dump again rebuilds its index cache.
- **Try again** in Inspections, and an object's failed tab runs again when shown again. Compare and Trend work only while shown.
- **heapscope-cli** says an `appsettings.json` it cannot read with its file and line, and an object no root reaches is said as found,
  not as a fact.
- **Lesson progress, bookmarks and settings** are kept when two HeapScope windows write them at once.
- **Limits**: collections inside struct statics and in generic statics are not checked; three detectors can still give a clean answer
  when they cannot read their fields (Backlog).

## 4.5.0: GC handles of Server GC processes (sprint 4.5)

- **Wrong until now**: in full dumps of Server GC processes with fewer heaps than processors (most ASP.NET Core services, since
  the heap count changes by itself on .NET 9 and 10), objects held only by a GC handle could look unreachable, and so could
  everything they hold: they retained nothing, why alive found no path, and leak detectors left them out. This was so in every
  version. HeapScope now reads all handles, and rebuilds its index cache when you open such a dump again.
- **When it cannot tell** whether it has all handles, a note says so, unreachable objects are not listed, and nothing is called garbage.
- **Show in folder** starts Explorer, or Finder, by its full path. Before, a program named explorer.exe in the current folder could
  run instead.
- **Limit**: tested on .NET 10 only. Older caches opened without the dump's runtime (DAC) still lack them, and a note says so.

## 4.4.0: Allocated between two snapshots (sprint 4.4)

- **What was allocated between two snapshots**: when both were captured while one run on the Live page recorded allocations, tick
  Allocated between in Compare. Each row says about how many bytes of its types were allocated between the two, collected objects
  included, and "Show where it was allocated" opens the Allocations page at that time and type. On the command line:
  `diff --allocated`.
- **Gcdumps beside a recording have their types**: every gcdump but the first that was captured while a trace was recorded had types
  without a name.
- **A new lesson**, What was allocated between two snapshots, with its scenario in the sample.
- **Limits**: the figures are estimates from samples. Types without an object in either snapshot have no row; a note says their bytes.
  A gcdump is matched by type name only, and a name several types share has no row.

## 4.3.0: Live allocations (sprint 4.3)

- **What a process allocates, while it runs**: with Record allocations ticked, the Live page shows below its chart the bytes allocated
  over time, the types that allocated most, and on demand the call stacks. Drag across the bars to choose an interval. The figures
  are usually less than a second behind the process, and the trace is recorded as before.
- **A recording that ends by an error is kept** up to there.
- **A new lesson**, What a burst allocates, with its scenario in the sample.
- **Limit**: in a run of more than half an hour the bars stand for longer stretches, and an interval is counted in whole ones. The
  finished trace has every sample.

## 4.2.1: Damaged gcdumps and traces (sprint 4.2.1)

- **Traces that state more than they hold are refused before they are read**: what a `.nettrace` file says about its own
  contents must fit in it. A file that does not is refused with the byte and the reason, instead of taking a lot of memory or
  failing as a HeapScope error.
- **Damaged gcdumps**: a gcdump whose roots start outside its nodes is always refused as damaged. After many gcdumps opened in
  one run, it could be reported as a HeapScope error.
- **Too little memory is said**: a trace that could not be read for lack of memory no longer opens as a shorter one.
- **Refusals give a next step**, and the log says what each rests on.
- **Limit**: HeapScope reads traces of format version 4, which the .NET runtime writes. A trace of another version (some newer
  tools write version 6) opened unchecked before and is now refused with a message that says so.
- **TraceEvent 4.0.2** (from 4.0.0), which checks that the values it reads lie within their event. A trace with a damaged
  event can open with what came before it and a note that it may be cut short, so it can show fewer samples than in 4.2.0;
  record it again if it matters.

## 4.2.0: Capture on macOS (sprint 4.2)

- **Capture on macOS, untested**: the process list, full dumps, gcdumps, the Live page, allocation recording and the
  tutorial's sample are built for macOS as on Windows and Linux. They are built on Linux and nobody has run them on a Mac: if
  a capture fails, take a dump with `dotnet-dump` and open it. [INSTALL.md](INSTALL.md) says how to try every kind of capture
  with one script and report how it went.
- **Who can capture whom on macOS**: a process that runs as your user. Another user's process is marked "Needs its user".
  macOS may refuse a full dump of an application that is not signed to allow it; a gcdump does not need that. When a capture
  is refused, HeapScope says what to change, and changes nothing itself.
- **Dumps that cannot be written (Linux)**: a folder the runtime may not write is named as that, no longer as a ptrace refusal,
  when the runtime reports "Operation not permitted" for the dump's file.
- **The log says more (every system)**: what a full dump's size estimate rests on and the free space, whether the DAC was copied
  beside the dump, and on Linux why a listed process did not answer.

## 4.1.1: Hide processes HeapScope cannot capture (sprint 4.1.1)

- **The process lists show what you can capture**: the Processes page and the Live page hide the processes HeapScope
  cannot capture as it runs now (those that run elevated or as another user; on Linux, other users' processes), and a
  note says how many. Check "Show elevated processes" (on Linux, "Show other users' processes") to list them, marked with
  what they need. Run HeapScope as administrator (or as root) and every process is listed.
- **Unchanged**: `heapscope-cli list` lists every process with its mark, so scripts keep working.

## 4.1.0: Capture on Linux (sprint 4.1)

- **Capture on Linux**: the Processes page and `heapscope-cli` list the .NET processes you can capture, take full dumps
  and gcdumps, watch the Live page and record allocations on Linux, as on Windows. The tutorial's sample and lessons run
  there too.
- **Who can capture whom on Linux**: a process that runs as your user, yes. Another user's process is marked "Needs root or
  its user": run HeapScope as that user, or as root (`sudo`) for everything but a full dump into HeapScope's own folders
  (the runtime writes a full dump as the process's user; on the command line, `--out` can name a folder that user can
  write).
- **Refusals that say what to change**: when the system stops a capture (`kernel.yama.ptrace_scope`, a container without
  `SYS_PTRACE`), the process turned its diagnostics off, keeps its socket in another `TMPDIR` or has its own `/tmp` (a
  service with PrivateTmp), HeapScope says so and what to change. It never changes system settings itself, and its log
  keeps what each refusal rests on.
- **Limits**: capture on macOS is not built yet (sprint 4.2): take a dump with `dotnet-dump` and open it. Linux was
  proven in CI on Ubuntu; HeapScope finds a process only through the diagnostics socket in its own temp folder.

## 3.13.2: Dump values in logs, by consent (sprint 3.13.2)

- **Include dump values in logs**, a new check box on the Settings page: HeapScope's logs can now hold the values it reads
  from your dumps (field values and string text), to back up a result in full. It is off by default, and turning it on asks
  you to confirm. The logs stay on your machine; turn it off and use Purge logs before you share one.
- **On the command line**: `heapscope-cli settings --dump-values-in-logs on --yes` (without `--yes` it only says what it
  would do), and `off`.
- **Each log says what it holds**: its first lines name both logging settings, and a change is logged when it happens.
  Turning dump values off starts a new log file, so Purge logs can delete the one that holds them.
- **The tutorial, clearer** (found by the owner trying the first lesson): the steps name the sample's row by its Kind column
  and say to open the dump when asked; the Snapshots page says when a dump is open and where to go next; and a bar moves
  above the Types, Instances, Referrers and Retainers grids while they load, since the first Retained sizes can take a minute.

## 3.13.1: The CLI on nuget.org

- **`dotnet tool install --global HeapScope.Cli`**: the CLI's dotnet tool package is ready for nuget.org. Its license file
  now holds the additional terms and the commercial terms with the AGPL, so nuget.org shows all of them, and it has a readme
  and release notes. The app and the CLI are unchanged from 3.13.0.
- **The additional terms, section 6.1**: it now says first that it concerns the use of HeapScope itself as data, and gives
  no rights to any data of HeapScope's users.

## 3.13.0: Tutorial (sprint 3.13)

- **Learn HeapScope hands-on**: a new Learn page (Ctrl+7) holds twelve lessons, one per memory problem: a cache that never
  lets go, event handlers never removed, timers never stopped, async methods that never finish, wasted collections, large
  arrays, where allocations come from, and more. Each lesson starts a small sample process of HeapScope's own with that
  problem planted, shows the steps beside every page while you work, and checks your answer against what was planted.
  Finished lessons are remembered.
- **A sample process to practice on**: the Processes page's Sample process section starts the sample with the problems you
  tick, optionally growing every second for Live, Compare and Trend; its row is marked Sample, ready to capture or record.
  It runs as you, at most three at once, stops growing at 512 MB and stops when HeapScope closes.
- **On the command line**: `heapscope-cli sample list`, `sample start --scenarios ...` (until Ctrl+C) and `sample stop --pid`.
- **Limits**: the lessons start with a capture, which runs on Windows for now, so on Linux and macOS the Learn page says so
  and starts none. The sample adds about 77 MB to each package. Pre-built tutorial files are not shipped.

## 3.12.0: First-show performance and refactor analysis (sprint 3.12)

- **Faster first loads**: HeapScope now reads a dump's objects itself instead of asking for each one's type, so a 4.4 GB dump
  of 58 million objects loads in about 13 s instead of 21 s, with the same memory and the same results.
- **Pages ready when you open them**: after the window appears, HeapScope prepares its pages in the background ("Getting
  pages ready" in the status bar), so the Snapshots page opens without the first-time pause.
- **A Settings page**: choose whether the text you type in filters is written into HeapScope's logs (on by default), delete
  the logs, or delete everything HeapScope keeps (Purge all asks first and never touches dumps you opened from your own
  folders). The command line has the same: `heapscope-cli settings` and `heapscope-cli purge logs|all`.
- **Dumps whose runtime component is gone**: when a dump's DAC (Data Access Component) cannot be used, HeapScope opens the
  index cache an older version wrote instead of refusing the dump. Everything the graph holds works; field values and strings
  are refused with the reason, and Trust this DAC and reopen reads them once you trust the DAC beside the dump.
- **Clearer failures**: an unexpected failure in the analysis worker shows a fixed message with an id that finds it in the
  log, never a raw exception; requests the worker refuses still say why.
- **More precise results**: objects of types from an unloadable context now keep their context alive in the graph, a damaged
  array or string length is counted as unreadable instead of misread, group rows in Retainers mark their retained size as a
  lower bound, and every inspection's log line says what it scanned and left out.
- **Paths on macOS** compare without case, as on Windows, so one file is never opened as two snapshots.
- Limited: a snapshot opened from an older index cache cannot read field values or strings until its DAC is usable.

## 3.11.0: Screens that explain themselves (sprint 3.11)

- **Info icons**: every page and tab has an (i) beside its title that says what it is for, when to use it and how to start, and
  groups of settings have one too. Hover, click, Enter or Space opens it, and it works beside a button that is turned off.
- **Tooltips that say why**: a button, menu item or input that is turned off still shows its tooltip, and many say what they
  need. Texts that were wrong or incomplete were fixed, and every text was checked against the code.
- **Plainer words about memory**: what a root is, what New and dead objects means (an address reused by an object of the same
  type and size can count as survived), what the POH holds, and that a Retainers group row's retained bytes are a lower bound.
- **Opening a dump again**: after a refused reopen, opening the dump again shows its row and notes afresh, keeps your Compare
  pair and Trend ticks, and runs them again on the new snapshot.
- **Retainers chart**: bars too thin to point at are grouped into one "+N smaller" bar that says how many it holds and their size.
- **New and dead objects**: a pinned object the GC moved to a younger generation now counts as survived, not as dead and new.
- **Fixes**: the Processes page's CSV export names its columns, and reading the cache key no longer fails while another process
  writes it.
- **Limited**: an unpinned object the GC moved to a younger generation still counts as dead and new. A Retainers group row's
  lower bound is not marked on screen yet.

## 3.10.0: Visual design and README (sprint 3.10)

- **A new look**: one design on every page, in both themes: slate neutrals and one indigo accent, the Inter font with
  numbers that line up, tighter grids, and HeapScope's own logo and icons. Charts now follow a theme change.
- **Fixes you can see**: Compare and Allocations keep type names readable, selected text is easier to read, columns no longer
  clip or sit blank, and the Live chart has gridlines and a time axis. Fit to width on the retention diagram follows the page.
- **Clearer messages**: empty pages say what to do next, failed jobs keep their reason, and the next steps fit the system you are on.
- **Rows that open more**: a leak detector's row with no type or address, such as a timer's static method, now opens its
  objects on double-click, and can be asked what those objects retain.
- **Process names you can trust**: a dump's process name comes from the executable's path the dump records, and the log says
  which rule chose it. It could be a library's name before, which could refuse New and Dead for two dumps of one process.
- **A new README and a user guide**: the README shows real captures in your GitHub theme, and `docs/USER-GUIDE.md` holds the detail.
- **macOS packages, untested**: releases attach `osx-arm64` and `osx-x64` packages. They are built on Linux, not on a Mac, and have
  not been run. INSTALL.md says how to build on a Mac with `build/publish.sh`.
- **Live says when it cannot help**: a process it may not monitor gets a warning that stays, with what to do, and a process that sends
  no samples gets one after about 10 seconds, since some trimmed apps turn off the runtime events Live reads.
- **A chart you can read**: hover over any bar in the Retainers chart for its name and size, and a line above the chart says how to read it.
- **Allocation traces say why there is none**: stopping a run while its trace is still starting no longer reports a failure. The
  run says there is no trace and how long it had been waiting.

Limited:
- **Each full dump's index cache is rebuilt once after upgrading**, so its first open takes as long as a first load. The process name
  fix changed what the loader records (loader version 4): the name and the rule that chose it.
- **That rebuild needs the dump's DAC.** Until sprint 3.12, a dump whose DAC is gone, or which you declined to trust, does not open
  when its cache is from an older version, and the error says what is missing. This qualifies 3.6.0's "After a "no", a dump with
  an index cache still opens": that holds for a cache written by this version.
- After a reopen is refused, opening the dump again works, but the Snapshots page can keep showing "Open it again" and the old
  notes. Sprint 3.11 fixes this.
- Capture stays on Windows, and nothing is signed.

## 3.9.0: Packaging and distribution (sprint 3.9)

Install HeapScope without building it: see [INSTALL.md](INSTALL.md), from download to a first snapshot.
- **Windows and Linux downloads**: each release has a `.zip` for Windows (x64) and a `.tar.gz` for Linux (x64) with the
  app and the CLI. They carry their own .NET, so nothing else needs installing; Linux needs ICU and fontconfig, which
  most systems have.
- **The CLI as a dotnet tool**: with the .NET 10 SDK, `HeapScope.Cli` installs from the release's `.nupkg` file, on
  Windows and Linux. It installs from that file only (INSTALL.md shows how), since HeapScope is not on nuget.org yet.
- **Checked like a user would**: every build is unpacked and run on a machine without .NET before it ships, and every
  file a release attaches is listed in `SHA256SUMS` with a build provenance attestation.
- **Clearer support**: each log names the build form (release archive, dotnet tool, source build) and its folder; a
  worker that cannot start says why and what to do; the license files of third-party components have a README saying
  whose they are.
- Limited: macOS is not shipped (untested), nothing is signed (Windows SmartScreen and Smart App Control warn or block;
  INSTALL.md explains), and the tool is not on nuget.org or winget yet (Backlog).

## 3.8.0: Modularity (sprint 3.8)

From the peer review of 3.5.0: the same answers, in a structure Phase 4 can build on.
- **Snapshots say what they can answer**: each open snapshot lists its optional features (the unreachable set,
  interface grouping, field values, string values, generations, the finalizable scope) as available or not, with the
  reason, and the app offers only what the list allows. A dump whose object graph is incomplete no longer offers
  Unreachable objects. Worker protocol 21.
- **Steadier monitoring**: an allocation trace stops at its size limit again (the limit had stopped working in 3.7),
  and a listener that fails never changes a job, an open or a run.
- **Past runs say why**: a past run's timeline or trace that HeapScope will not open says which check refused it.
- **Texts shared by the app and the CLI**: retained sizes, object identity and scope read the same in both; a gcdump's
  summary header no longer claims unreachable objects.
- **One data folder**: every HeapScope data folder moves with `HEAPSCOPE_DATA_FOLDER`, and each log names the folder in
  use.
- Limited: the Live page's view model and an analysis workspace per snapshot stay as they were (Backlog); live
  allocations are decided (ADR-037), not built.
- Also in this release (after the sprint): builds no longer contain Adobe's DNG SDK or Google's piex. They ship
  HeapScope's own SkiaSharp native library built without them (ADR-038); HeapScope never reads camera raw images.

## 3.7.0: Hardening (sprint 3.7)

From the peer review of 3.5.0.
- **Crafted files are refused, not obeyed**: a gcdump, minidump or index cache built to hang HeapScope or exhaust its
  memory is refused with a reason in bounded time. Mutation tests run on every pull request and nightly.
- **Index caches are signed with your key**: a cache that arrives next to a dump, or one written by another user or
  machine, is never used; the dump is read again and the snapshot's notes say why. Every cache written before 3.7 is
  rebuilt once.
- **Your files stay yours**: files HeapScope creates are readable by you only (on Windows from the moment they are
  created), a finished dump is made private, and the capture says so when it cannot be. Trace conversion no longer uses
  the shared `/tmp` on Linux and macOS.
- **A session from someone else cannot reach out**: snapshots on a network path are never looked at or opened, and a
  run's timeline opens only when it is a CSV file inside the session folder, reached through no link.
- **Supply chain**: packages from nuget.org only with lock files, Actions pinned to commits, Dependabot, `SECURITY.md`,
  and release builds with SBOMs, checksums and build provenance attestations.
- Limited: locked restores cover CI's builds, not yet publishes for a platform; a dump is private only once the capture
  ends, since the runtime writes it.

## 3.6.0: Urgent fixes (sprint 3.6)

From the peer review of 3.5.0.
- **Session records are no longer lost**: reading `session.json` never makes another program's save fail, and a session
  that cannot be read stops with the reason and what to do instead of moving your next captures into a new session.
- **A DAC that came with a dump is not loaded without your say**: a data access component found only next to a dump is
  native code from whoever made the dump. The app asks, naming the file and its SHA-256, and remembers a yes; the CLI
  refuses and names `--trust-dac <sha256>`. A DAC HeapScope's own capture copied is trusted (unless HeapScope ran
  elevated). After a "no", a dump with an index cache still opens, without field values.
- **Builds carry their licenses**: every published build holds HeapScope's license files and each shipped package's own
  license and notice files under `licenses/`, and leaves out two TraceEvent native binaries nothing uses.
- **CI checks more**: the integration tests run on every pull request, test results and HeapScope's logs are kept for
  14 days, and CI and the local gate (`build/gate.sh`, now bash) share their scripts.
- Worker protocol 20.

## 3.5.0: Leak detection depth (sprint 3.5)

- **Pending async methods**: async methods that started and never finished, by method, with their count and bytes.
  The framework's own waiting work (for example Kestrel's connection loops) is left out and logged.
- **Finalizer backlog**: objects whose finalizer is ready to run but has not, by type; a queue that does not drain
  points to a blocked or slow finalizer thread.
- **Type growth**: types whose live object count grew between two full dumps of the same process, with the count and
  bytes then and now. Gcdumps are refused for it (they name nested types differently and hold no root details).
- **Unreachable objects as a set**: the objects a full dump still holds that no root reaches (garbage the GC has not
  collected yet), opened from the Types page or `heapscope-cli set --unreachable`. Full dumps with a complete graph
  only.
- Fixtures: LeakyApi and LeakyConsole can grow pending async and finalizer backlog leaks on request.
- Worker protocol 19.

## 3.4.0: Live workflow and housekeeping (sprint 3.4)

- **Live page**: Get snapshot, and Force GC (asks first; .NET 5 or later) beside the counters.
- **Allocation trace for a whole run**: recorded while monitoring, with a size limit (1 GB) and a free disk minimum;
  the run's notes say when and why it stopped.
- **Past runs**: a run's timeline is saved in the session and can be reopened.
- **One capture per process at a time**, across every page.
- **Deleting snapshots and sessions**, with their index caches: confined to the session folder, refused while a
  snapshot is open or a capture is writing, and every removed file logged. "Clean up old sessions" on the Home page
  proposes the sessions not opened for 30 days (or the days you pick).

## 3.3.0: Comparison depth (sprint 3.3)

- New, dead and survived objects matched by address between two full dumps; each count opens its objects as a set.
- Retained bytes in diffs: each type's retained size in both snapshots and the change.
- Trends across 2 to 20 snapshots of a session, and comparing snapshots of different sessions.
- Diff growth by generation.

## 3.2.0: Retention views (sprint 3.2)

- **Similar Retention**: a set's objects grouped by how they are retained, each group with its most different paths.
- **Key retention paths as a diagram**: the distinct paths to roots merged into one graph.
- Group by interface in the types grid and in Compare.

## 3.1.0: Object sets (sprint 3.1)

- Any selection becomes an object set with its own views (types, instances, dominators, generations, what it
  retains): several types, a namespace or assembly, a Compare count, an inspection or detector row (exactly the
  objects it counted), bookmarks, or the objects retained by another set.
- Sets are steps in the analysis path; the CLI gets `set`.

## 2.7.0: Navigation and polish (sprint 2.7)

- Full back and forward navigation history across views, object bookmarks, consistent links between views.
- Keyboard support throughout, and CSV export of any grid.

## 2.6.0: Smart leak detectors (sprint 2.6)

- Detectors that name the leak: event handler leaks, disposed but still referenced objects, timers keeping objects
  alive, static collections growing across snapshots, HttpClient instances created per use, undisposed service scopes.
- A clean LeakyApi workload with look-alike patterns, on which no detector fires.

## 2.5.0: Allocation tracking (sprint 2.5)

- Allocation sampling with call stacks over EventPipe, symbol resolution, top call stacks and types over a time range,
  in the app and the CLI. A 600 s trace reads in about 2 s.

## 2.4.0: Retention explorer UI (sprint 2.4)

- Drill-down dominator tree, biggest retainers, grouping by type and namespace, and links between the summary, diff,
  inspection and retention views.

## 2.3.7: Port peer review (sprint 2.3.7)

- A wider review of the Avalonia port. Logs now back up any result a user contests: a log file per process, a
  correlation id across the app, CLI and worker, and the inputs and rules behind each result (never dump contents).

## 2.3.6: Avalonia port (sprint 2.3.6)

- The app runs on Avalonia on Windows, Linux and macOS, at parity with the WPF app, which is retired. Capture stays
  Windows only; elsewhere, open a dump taken with `dotnet-dump`.
- CI builds and tests on all three systems and packages self-contained builds.

## 2.3.5: Cross-platform and sharing decision (sprint 2.3.5)

- The engine, worker and CLI run on Linux against Linux core dumps. The decision to move the UI to Avalonia
  (ADR-025), and what sharing results means without sharing dumps.

## 2.3.0: Dominator tree and retained size (sprint 2.3)

- Retained size per object and per type from a dominator tree, cached beside the snapshot.

## 2.2.0: Retention paths (sprint 2.2), released as `v2.2.0`

- Why an object or type is alive: shortest paths to GC roots, root kinds in plain language, the top distinct paths,
  framework noise collapsed. The first public pre-release (source only, Windows x64, WPF).

## 2.1.0: Reverse references (sprint 2.1)

- Who references an object or the instances of a type, from an index cached beside the snapshot.

## 1.9.0: Phase 1 hardening (sprint 1.9)

- Internal clean-up before Phase 2, a measurement of the Phase 2 indices against the memory budgets, and a local test
  gate.

## 1.8.0: gcdump support (sprint 1.8)

- Capture and open gcdumps beside full dumps; views a gcdump cannot answer stay visible, disabled, with the reason.
  Diffs across gcdumps and mixed kinds.

## 1.7.0: Live counters and timed snapshots (sprint 1.7)

- Live counters (heap size, GC counts, allocation rate) in a chart; snapshots every N minutes or above a heap size;
  a session timeline.

## 1.6.0: Simple inspections (sprint 1.6)

- One-click findings: duplicate strings, LOH contents, empty and oversized collections, large and sparse arrays.
  CLI `inspect`.

## 1.5.0: Object search and inspection (sprint 1.5)

- Instances of a type, field values (nested structs, arrays, strings), outgoing references, back and forward.

## 1.4.0: Snapshot diff (sprint 1.4)

- What grew between two snapshots, by type; CLI `diff --fail-on-growth` for builds.

## 1.3.0: Heap summary by type (sprint 1.3)

- Count, size and generations per type in a fast, sortable, filterable grid; CLI `summary` as a table, CSV or JSON.

## 1.2.0: Full dump loader (sprint 1.2)

- Open a full dump with progress and cancellation; reopen it quickly from its index cache.

## 1.1.0: Process discovery and capture (sprint 1.1)

- List local .NET processes and capture full dumps into a session library; CLI `list` and `capture`.

## 0.1.0 to 0.5.0: Foundations (sprints 0.0 to 0.5)

- 0.0: the charter, architecture and sprint process.
- 0.1: the solution skeleton with enforced layering.
- 0.2: the snapshot abstraction and the compact heap graph.
- 0.3: the worker process over named pipes, with progress, cancellation, paging and crash recovery.
- 0.4: the leaky fixture apps (LeakyApi, LeakyConsole) with known answers.
- 0.5: the index cache format.
