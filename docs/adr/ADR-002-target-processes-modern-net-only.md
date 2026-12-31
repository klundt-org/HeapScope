# ADR-002 Target processes: modern .NET only

- Context: the primary use case is ASP.NET Core; .NET Framework adds a second runtime model and attach path.
- Decision: support .NET 5 and later targets. .NET Framework is a backlog item.
- Consequences: process discovery uses the diagnostics IPC of modern runtimes only.
- Amended in sprint 4.7 (peer review 4.5 H1): the decision stands, and what is tested is said. The fixtures run on .NET 8, 9 and
  10 and the known answers are checked on each in CI, on Windows and Linux; a dump of another version (5 to 7, or one newer than
  10) opens with a note that its answers are not checked (`TestedRuntimes`), and one before .NET 5 (.NET Framework, .NET Core 3)
  with a note that HeapScope does not analyze it. Running the known answers on .NET 8 found that its heap dumps taken on Windows
  leave out the memory its statics are kept in (Linux's createdump keeps it): the loader says so (`SnapshotFacts.StaticsChecked`
  missing) instead of showing what statics hold as unreachable.
- Amended in sprint 5.2: .NET 11 is tested too. HeapScope stays built on .NET 10, the long-term support release, and only the fixtures
  are built for .NET 11, by its own SDK. Running the known answers there found three things .NET 11 changed: a delegate keeps its
  invocation list in a field it shares (`_helperObject`, an array of structs), which hid the subscribers of every event with more than
  one and stopped a WPF detector; runtime async (ADR-034); and the runtime's own walk of the GC handles (ADR-010).
- Amended in sprint 5.3 (owner, 2026-12-24): what HeapScope does with a dump of .NET 5 to 7 stands, and what it promises is what it
  checks: the docs say ".NET 8 to 11". Adding .NET 6 to the tested versions was looked at and parked.
- Amended in sprint 5.6 (owner, 2026-12-31): .NET 6 and 7 are tested too, for the services still on them, and the docs say ".NET 6 to 11". Running the known
  answers there found nothing HeapScope reads wrong. What differs: string literals are not in a frozen segment before .NET 8 (so the check for
  two runs of one process id, ADR-032's and the growth detectors' of ADR-034, has nothing to go by and says so), a `ConcurrentDictionary` keeps its nodes in a plain array, and a heap dump taken on Windows
  leaves out the statics on .NET 7 as on .NET 8, but not on .NET 6. .NET 6 keeps its heap in segments and 7 in regions: the object walk finds
  the same objects as ClrMD's on both. A dump of .NET 5, or of one newer than 11, opens with the note.
