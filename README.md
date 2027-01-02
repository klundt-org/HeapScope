<p align="center"><img src="docs/images/logo.png" width="88" alt="HeapScope logo: a lens over stacked blocks"></p>

# HeapScope

**See what is filling your .NET heap, why it is still there, and what grew.**

Powered by [HeapScope](https://github.com/klundt-org/HeapScope) by Ray Klundt.

A free, open source memory profiler for .NET 6 to 11, as a desktop app and a command line tool. It runs on Windows and
Linux, with macOS packages built and checked on Linux and awaiting validation on a Mac, and your memory dumps never leave your machine.

[Website](https://klundt-org.github.io/HeapScope/) | [Install it](INSTALL.md) | [User guide](docs/USER-GUIDE.md) | [Release notes](RELEASE-NOTES.md)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/inspections-dark.png">
  <img src="docs/images/inspections-light.png" alt="The Inspections tab: leak detectors listed on the left with what each found, and the selected one with its cause, fix and rows on the right">
</picture>

<sub>The pictures here are real captures of HeapScope. The app in them is its test fixture, a small service that leaks on
purpose.</sub>

## What it does

### Leak detectors: memory keeps climbing, and you don't know why?

Open a dump and read the list. HeapScope looks for event handler leaks, timers, disposed objects still referenced, growing
static collections, undisposed service scopes, piles of `HttpClient`, async methods that never complete, a finalizer
backlog and, in WPF apps, bindings and value-changed handlers that WPF keeps alive.

It checks for waste too: duplicate strings, oversized collections, sparse arrays and fragmentation. Each finding gives you
the likely cause and a fix, and a leak detector's row opens the objects behind it (for a growing collection, the collection
itself, not its elements). A finding is a lead to check, not a verdict, and it says so where a pattern can also be normal.

### Why alive: this object should be gone, so who is holding it?

Follow the chain from the GC roots down to any object or type, as a list or as one merged diagram. Framework steps fold
away, so your own types stand out.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/why-alive-dark.png">
  <img src="docs/images/why-alive-light.png" alt="The retention diagram: GC roots at the top, the types that hold on to the objects in the middle, and the target type at the bottom">
</picture>

### Retainers: which objects are really holding the memory?

The biggest type is not always the culprit. The dominator tree ranks the objects that alone keep the most memory alive, and
the icicle chart shows the shape of it at a glance. Click down until you reach the one reference worth removing.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/retainers-dark.png">
  <img src="docs/images/retainers-light.png" alt="The Retainers tab: an icicle chart of what holds the memory, over a tree of the biggest retainers with their retained bytes">
</picture>

### Memory: is the .NET heap the problem at all?

A large process is not always a large heap. The Memory tab splits everything a full dump's process used into objects, empty heap
space, the runtime, thread stacks and the rest, says which part is largest, and shows which part grew since an earlier dump.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/memory-dark.png">
  <img src="docs/images/memory-light.png" alt="The Memory tab: the process's memory as eight bars, from objects to everything else, each with its size and how much it grew since an earlier dump">
</picture>

### Compare: what grew between this morning and now?

Put two dumps side by side and sort by growth, per type, in objects and bytes, retained bytes or generation. Two dumps of
the same process also match objects by address, so you can open what is new, what died and what survived. That is an estimate,
most reliable for older objects, since a GC moves young ones. Trend view lines
up to 20 snapshots side by side and shows how often each type grew.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/compare-dark.png">
  <img src="docs/images/compare-light.png" alt="The Compare tab: two dumps side by side, with each type's growth in objects and bytes">
</picture>

### Allocations: which code is creating all this?

Record a trace while your app runs, then see the top types and their call stacks. Drag across the timeline to look at just
the moment that matters. Byte counts are estimated from allocation samples, and the page says so.

### Live: the leak only shows up after hours?

Watch a process's heap by generation, and let rules catch it for you: capture a dump on a schedule, when the heap passes a
size, or when it has grown by a set amount. Come back to dumps from before and after, ready to compare.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/live-dark.png">
  <img src="docs/images/live-light.png" alt="The Live page: a chart of a running process's heap by generation, growing over 45 seconds, and under it what the process allocates, by type">
</picture>

### Learn: never profiled memory before?

The Learn page teaches HeapScope on a sample process of its own, with leaks and waste planted on purpose. Each lesson starts
the sample, shows you where to look, and checks your answer against what was planted. Without the app:

```bash
heapscope-cli sample start --scenarios StaticCache
heapscope-cli capture --pid <the pid it printed> --open   # in a second terminal
```

### Command line: want memory checks in CI?

`heapscope-cli` does the analysis without a window, with table, CSV and JSON output. Fail a build when a dump grows too much:

```bash
heapscope-cli diff before.dmp after.dmp --fail-on-growth 50MB
```

It exits with code 2 when the growth is over your limit, and 0 when it is not. A full dump also counts garbage not yet
collected, so for a stable gate capture after a full GC in the target, or compare gcdumps.
[Memory checks in builds](docs/memory-checks.md) has a ready-made GitHub workflow for a web app: copy one file, change a few lines.

### Private by design: dumps are full of secrets?

A dump holds everything the process had in memory, passwords included, so HeapScope never uploads one. Analysis runs on your
machine, and the logs never hold field values or strings read from a dump unless you turn that on in Settings (it is off by
default, and asks you to confirm); the text you type in filters is logged unless you turn that off in Settings. The one thing it can fetch is a runtime component a dump needs (the DAC), from
Microsoft's symbol server, and only if you allow it. That request sends the DAC's name and the build id, or time stamp and size, that
identifies it to Microsoft, never the dump's contents.

### Built for big dumps: tired of your profiler freezing?

Analysis runs in a separate worker process, so the window keeps responding, and if the worker crashes you can restart it
from a banner. Measured on 3.10, three runs each, on a 24-core machine with 32 GB of RAM (since 3.12 a 4.4 GB dump of 58
million objects loads first in 13.0 to 13.3 s, with a peak of about 2.7 GB):

| Dump | First load | Reopen | Peak memory, first load |
|---|---|---|---|
| 4.0 GB, 55 million objects | 35 to 48 s | about 1 s | 2.2 to 2.5 GB |
| 4.0 GB, 49 million objects, as densely linked as a real application | 54 to 75 s | about 1 s | 2.4 GB |

Retained sizes take more: computing them in memory peaked at about 3.3 and 3.9 GB on dumps of this size when last measured.

### Results you can check: someone doubts a number?

The log records why each result was produced, with no field values or strings from the dump in it unless you turn that on,
so a finding can be backed up later. The
test suite checks results against fixture dumps whose answers are known.

## What to expect

What works, and what to know first:

- **Windows and Linux: everything.** Capture dumps, record allocations, watch the Live page and analyze the results.
  On Linux, HeapScope captures the processes that run as your user; another user's process needs HeapScope run as that
  user, or as root for all but a full dump into HeapScope's own folders.
- **macOS: built and checked on Linux, awaiting validation on a Mac.** Capturing and analyzing are built for macOS, but they have not been run on a Mac yet. If capturing
  fails, take a dump with `dotnet-dump` and open it. Each release has macOS packages, built and checked on Linux; they have not been run on a Mac yet.
  They are not signed or notarized, so macOS may refuse them. You can also build one on your Mac with `build/publish.sh`,
  which awaits validation on a Mac too.
- **Unsigned builds.** Windows SmartScreen will warn you. [INSTALL.md](INSTALL.md) shows how to check a download against its
  checksums and build provenance.
- **.NET 6 to 11.** Its answers are checked on every change against dumps of these versions. A full dump of .NET 5, or of
  a newer version, opens with a note that its answers are not checked. .NET Framework and .NET Core are not supported. A heap dump of
  .NET 7 or 8 taken on Windows (`dotnet-dump collect --type Heap`) leaves out the static fields: take a full dump.
- **A size limit.** It is built for dumps up to about 8 GB and 50 million objects, and measured so far up to 4.4 GB and 58
  million objects. Larger ones are not a target yet.

## Get started

**The quickest look**, on Windows or Linux (x64), with the [.NET 10 SDK](https://dotnet.microsoft.com/download) and nothing to install.
HeapScope's own sample leaks on purpose, and the command line finds the leak:

```
dnx HeapScope.Cli -- sample start --scenarios EventHandler
```

It prints its process id and keeps running. In a second terminal, with that id:

```
dnx HeapScope.Cli -- capture --pid <pid> --out sample.dmp
dnx HeapScope.Cli -- inspect sample.dmp event-handler-leaks
dnx HeapScope.Cli -- sample stop --pid <pid>
```

`inspect` answers `Event handler leaks: 1 found`, with the cause, the fix, and the 2,000 subscribers the event `Changed` keeps alive. `dnx`
downloads the command line from nuget.org the first time and may ask you to confirm. Where HeapScope says `heapscope-cli`, use
`dnx HeapScope.Cli --`.

**The app**: download a release for Windows or Linux, with no .NET needed. The CLI is in it too, and is also a `dotnet tool`. macOS packages, built and checked on Linux and
awaiting validation on a Mac, are there too. [INSTALL.md](INSTALL.md) takes you from download to your first snapshot.

Your first answer in the app, in a few minutes:
1. Open the app and go to **Learn**, choose a lesson and press **Start lesson**: it starts HeapScope's own sample, a process
   that leaks on purpose, and takes you through finding the leak; nothing of yours is needed.
2. Then your own process: on **Processes**, choose it and press **Capture dump** (or `heapscope-cli capture --pid <pid> --out app.dmp`).
3. Read the **Inspections** tab first: each finding says its likely cause and fix. The **Snapshot** tab shows what fills the
   heap by type, and **Retainers** why it is still there (or `heapscope-cli inspect app.dmp` and `heapscope-cli paths app.dmp --type <type>`).

When something does not work, [Getting help](SUPPORT.md) says where to ask and what to include.

Or build it from source:

- Build: `dotnet build HeapScope.sln`
- Test: `dotnet test --solution HeapScope.sln`
- UI: `dotnet run --project src/HeapScope.UI`
- CLI: `dotnet run --project src/HeapScope.Cli -- --help`

## Documentation

- [User guide](docs/USER-GUIDE.md): how each part works, the shortcuts and filters, logs and getting help.
- [Install](INSTALL.md) and [release notes](RELEASE-NOTES.md).
- [A dump from a container](docs/containers.md): taking one with Docker or Kubernetes, and opening a Linux dump on Windows.
- [Memory checks in builds](docs/memory-checks.md): a GitHub workflow that fails a pull request when your app's memory grows too much.
- [Trying HeapScope](docs/trial.md): what to try, how to report it, and what is known not to work.
- [The command line's JSON output](docs/cli-output.md): what a script can rely on.
- [Developer guide](docs/DEVELOPER.md), [architecture](docs/ARCHITECTURE.md) and [how to contribute](CONTRIBUTING.md).
- [Security policy](SECURITY.md).

## Getting help

Questions, problems and results that look wrong: open an issue on [HeapScope's issues](https://github.com/klundt-org/HeapScope/issues).
[SUPPORT.md](SUPPORT.md) says what to include, and which lines of HeapScope's log to paste (issues are public). Never attach a memory dump.

## License

Copyright (C) 2026 Ray Klundt.

HeapScope is licensed under the [GNU Affero General Public License, version 3 only](LICENSE), with
[additional terms](ADDITIONAL-TERMS.md) under Section 7 of that license. In short, and the files themselves govern:

- **Copyleft, including over a network.** If you distribute a modified version, or let people use one over a network, you
  must offer it under the same license with its source code.
- **Attribution.** Every work based on HeapScope must keep the notice "Powered by HeapScope by Ray Klundt" (or "Based
  on HeapScope by Ray Klundt"), with HeapScope linked to https://github.com/klundt-org/HeapScope. In a user interface it
  must be readable on the main screen (or a splash screen shown for at least five seconds): real text on an opaque
  background, at least 4.5:1 contrast, no smaller than the body text. Command line tools show it in help, version and
  startup output where applicable, and in their primary documentation. Modified versions must be marked as such.
- **AI and machine learning (Section 6).** Models trained, fine-tuned or evaluated with HeapScope code, screens, or
  processes must credit it in their documentation, and code that an AI system produces from HeapScope is a work based on
  it, carrying the attribution and the same license. Text and data mining rights are reserved.
- **Commercial licenses** that waive some or all of these requirements are available; see [COMMERCIAL.md](COMMERCIAL.md).

HeapScope is free under the AGPL and comes with no warranty, to the extent the law allows. See sections 15 and 16 of the
[license](LICENSE).

Third-party components keep their own licenses; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
