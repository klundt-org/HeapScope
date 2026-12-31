# ADR-010 Diagnostics libraries (amended in sprints 1.8, 3.12, 4.5, 5.2 and 5.5)

- Context: reading dumps and talking to runtimes is complex; Microsoft's libraries are the reference.
- Decision: ClrMD, Microsoft.Diagnostics.NETCore.Client, TraceEvent, latest stable at sprint 0.1.
- Consequences: versions verified at 0.1 (section 14); upgrades are deliberate.
- Amendment (sprint 1.8): TraceEvent ships no gcdump reader or writer; that code exists only as MIT source in PerfView
  and dotnet-gcdump. HeapScope vendors dotnet-gcdump's copy (`src/HeapScope.ThirdParty.GcDump`, dotnet/diagnostics
  `b1a4548`, from PerfView `76dc28af`) with the changes listed in its `CHANGES.md` (five by sprint 3.7), listed
  in `THIRD-PARTY-NOTICES.md`. An update replaces the files from a newer commit and reapplies the listed changes.
- Amendment (sprint 3.12, R4 and task 8; the review's M1): the full dump loader walks the heap's objects itself, beside
  ClrMD, since ClrMD's per-object type factory was the largest part of a first load. ClrMD still opens the dump, finds the
  segments, allocation contexts, roots, handles and types, and reads every reference. The walk assumes CoreCLR's object
  layout, as ClrMD reads it: the method table in the first pointer of an object, its two low bits the GC's marks; an array's
  or string's component count a 32-bit value at one pointer; a string's size counting its terminator; no object smaller than
  three pointers; objects aligned to a pointer, and to 8 bytes on large and pinned segments; a thread's allocation context
  ending one minimum object before the next object. These are CoreCLR's rules for .NET 5 and later on 64- and 32-bit Windows,
  Linux and macOS, with segments or regions; CI verifies them on 64-bit .NET 10 with regions, on Windows and Linux, and
  the rest is assumed. An object whose method table maps to no type hands the rest of its segment to ClrMD's walk; a
  length that runs past its segment counts as unreadable and marks the segment incomplete. ClrMD yields no reference from an
  object of a collectible type to its LoaderAllocator, which the GC marks, so the loader adds it. A runtime that changes the
  layout (or .NET Framework, if it is ever read) needs this walk changed or turned off; a ClrMD upgrade is checked by
  `LoaderKnownAnswerTests` (every object's address, type, size and finalizer flag and every count against ClrMD's own walk,
  and a walk handed to ClrMD in mid-segment, on Windows) and `WalkComparisonTests` (every object, on each CI system's own
  fixture dump, Linux's core dump included).
- Amendment (sprint 4.5, peer review C1): a load of a Server GC dump walks the GC handles a second time (`HandleTables`), through a second
  ClrMD runtime whose reader shows Microsoft's debugging library one number of the dump as another: the heap count. Why: the runtime
  keeps a handle table per processor, the library walks one per heap, and nothing else gives the rest. Alternatives: reading the
  tables ourselves (their layout changes between versions and is not documented), or only refusing what rests on them (every answer
  about ASP.NET Core services would be in doubt). Assumed: the heap count is a 32-bit number of the runtime's or GC's module that the
  walk reads, and a table past the last gives nothing. Nothing is assumed about where it lies: the place is found by what it does, each
  added handle must be of the heap's objects, and what cannot be shown ends as `Unknown`, with a note and the unreachable set refused.
  Verified on 64-bit .NET 10 on Windows and Linux; other versions are not (peer review H1). `Worker:SecondHandleWalk` turns it off. A
  ClrMD or runtime upgrade is checked by `HandleTablesTests` (Windows, 1, 2 and changing heap counts against the process's own counts)
  and `build/check-handles.sh` (Linux, in CI).
- Amendment (sprint 5.2): .NET 11's debugging library walks one handle table per processor itself, unless the process loaded a separate
  GC older than that, so no heap count drives its walk and every Server GC dump of it ended as `Unknown`. When no place
  equal to the heap count ends the walk, the number that does is now looked for among the larger ones, up to 1,024, that the walk reads in
  the same modules, by the same test, and the same search from it shows that the walk ended where the tables do. Never a smaller number: a
  process has a table for each heap, so one that ends the walk sooner would call a walk that left handles out whole. Verified on .NET 11.0.1 on Windows by `HandleTablesTests`, and
  in CI on Linux by `build/check-handles.sh`. No new loader version: only .NET 11 dumps opened before 5.2 are affected, their note stays
  true for their cache, and it says how to check them again.
- Amendment (sprint 5.5): "a table past the last gives nothing" was wrong, and the search for the last table by walking past it is gone. The
  library takes whatever lies there for a table; on Linux that can lead it in a circle for ever, and it keeps all it reads before it gives the
  first handle, so no limit of HeapScope's can stop it: the process grew until the machine had no memory left (at least 10 of 16 CI machines in one
  measurement; since 4.5). The tables are now counted first, and no walk goes past them: each starts with the same nine flags, one per kind of
  handle, in the source of .NET 8 to 11 (checked on dumps of all four, and of .NET 6 and 7 since 5.6), and the list the runtime's own walk read is followed as long as it points to
  tables. So two things of the runtime are now relied on: the start of a table, and that a list has no gaps. A runtime that changes the first
  ends as `Unknown`; for the second, a table within 64 entries after the end, one whose memory the dump does not have, and
  fewer tables than heaps or recorded processors do. (A Linux core records no processors.) The number that drives the walk is the one that, shown as another, has the walk read that many tables. .NET 11's own walk
  reads them all, which the count shows. No new loader version: the old search said `Recovered` or `Complete` only after a walk that gave all of the
  runtime's own handles and one more count that gave none, so it had reached the last table; an `Unknown` cache keeps its note, which says how to check it again.
