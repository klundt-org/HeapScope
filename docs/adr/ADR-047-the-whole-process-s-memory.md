# ADR-047 The whole process's memory (added in sprint 6.1)

- Context: a person who sees a large process does not know whether the .NET heap is the place to look. Every view before this one
  starts from the heap's objects, so a process that grew in thread stacks, generated code or native memory looked healthy. A full
  dump records the process's memory regions, and the runtime knows which of them are its own, so the question can be answered
  from a file that is open already.
- Decision:
  - **Eight parts that add up** (`ProcessMemoryBreakdown`, Analysis): objects, free space between them, heap memory kept with no
    objects, the GC's own data, the runtime's data, compiled code, the used part of thread stacks, and everything else. The total is the
    memory committed by the process outside mapped files; files are shown beside it, not in it. What is not accounted for
    is a part of its own and never spread over the others.
  - **Each byte once**: the runtime's lists overlap (loader heaps listed twice, heap segments inside reserved ranges) and name reserved
    ranges whole, gigabytes of them. A region the dump says is committed is the only thing that counts, and a byte several
    lists claim goes to the first of a fixed order (heap, empty heap regions, GC data, stacks, compiled code, runtime data). Executable
    memory outside files that nothing claims counts as compiled code.
  - **What the loader reads, per system** (`IProcessMemoryReader`, Core; `MinidumpMemory` and `ElfCoreMemory`, Loaders.ClrMd): a
    Windows dump lists every region with its state and kind, and the system's own counts of the process. A Linux core lists what was mapped,
    not what was in use, and no count by the system. So its total is mapped memory and the screen says so; a stack there is mapped
    whole, usually 8 MB, so the zero pages under the deepest one written are set aside and shown as a line of their own. That search stops after
    512 MB of stacks, and the answer says how many threads were not searched.
  - **A lead, not a verdict**: one sentence names the largest group of parts and where to look next. It compares groups (objects;
    empty heap; runtime data and code; stacks; everything else), and it never calls anything a leak: one dump shows a size, not growth.
  - **Growth by part** between two dumps of one system, each answered on its own and subtracted by the front end, so the worker
    holds no pair. Dumps of Windows and Linux are shown side by side with a note that only the object sizes compare.
  - **Full dumps only** (`SnapshotFeatureIds.ProcessMemory`): a gcdump has no regions, and the tab then says what it needs. Live processes
    are not covered.
  - **Where**: a fifth tab, Memory, on an open snapshot, and the command `memory`. No other view moved.
- Consequences: the dump file is read again for each answer (the heap's parts come from the loaded graph), 0.6 to 1.4 s for small dumps and
  2.8 s for a 4.4 GB one; nothing of it is kept in the index cache. "Everything else" holds some of .NET's own working memory too, since the runtime
  does not list all of it: with Server GC two equal blocks of 188 MB in the Medium dump, most likely its mark lists (not
  confirmed). The worker logs every part, the system's counts and the sizes of the largest ranges nothing claimed, never their content.
  A process's sharing of memory with others is not known from a dump, so the total can differ from what the system's tools show.
