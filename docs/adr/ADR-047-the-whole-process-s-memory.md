# ADR-047 The whole process's memory (added in sprint 6.1)

- Context: a person who sees a large process does not know whether the .NET heap is the place to look. Every view before this one
  starts from the heap's objects, so a process that grew in thread stacks, generated code or native memory looked healthy. A full
  dump records the process's memory regions, and the runtime knows which of them are its own, so the question can be answered
  from a file that is open already.
- Decision:
  - **Eight parts that add up** (`ProcessMemoryBreakdown`, Analysis): objects, free space between them, heap memory kept with no
    objects, the GC's own data, the runtime's data, compiled code, the used part of thread stacks, and everything else. The total is the
    memory committed by the process outside mapped files; files are shown beside it, not in it, and so is mapped data (shared memory, and on
    Windows data files too, which a dump there does not tell apart), unless the runtime claims it. What is not accounted for
    is a part of its own and never spread over the others.
  - **Each byte once**: the runtime's lists overlap (loader heaps listed twice, heap segments inside reserved ranges) and name reserved
    ranges whole, gigabytes of them. A region the dump says is committed is the only thing that counts, and a byte several
    lists claim goes to the first of a fixed order (heap, empty heap regions, GC data, stacks, compiled code, runtime data). Executable
    memory outside files that nothing claims counts as compiled code.
  - **What the loader reads, per system** (`IProcessMemoryReader`, Core; `MinidumpMemory` and `ElfCoreMemory`, Loaders.ClrMd): a
    Windows dump lists every region with its state and kind, and the system's own counts of the process. A Linux core lists what was mapped,
    not what was in use, and no count by the system. So its total is mapped memory and the screen says so; a stack there is mapped
    whole, usually 8 MB, so the part no call reached is set aside and shown as a line of its own. The search goes down from each stack
    pointer and ends after 512 KB of zero pages; below them one page in 64 KB is looked at, so other memory under a stack counts as everything else. A thread costs
    what it used and about a megabyte, with 1 GB for all; the answer says how many
    threads were not searched to the end. Three things a core does that the reading allows for: a range without any rights is reserved address
    space (gigabytes of the GC's) and is left out; one range can run past the end of the file behind it, and is split there; and one range
    can hold a stack and other memory right above it, so a stack ends with the page that holds its thread's own data (x64).
  - **.NET 6 and 7** do not name the memory their GC keeps empty or uses itself. It counts as everything else, and the answer and the lead say so.
  - **A lead, not a verdict**: one sentence names the largest group of parts and where to look next. It compares groups (objects;
    empty heap; runtime data and code; stacks; everything else), and it never calls anything a leak: one dump shows a size, not growth.
  - **Growth by part** between two dumps of one system, each answered on its own and subtracted by the front end, so the worker
    holds no pair. Of a Windows and a Linux dump only the object sizes are subtracted, with a note why; of a .NET before 8 and a later one, not the parts that depend on
    the GC's memory being named. A baseline that cannot be read leaves the dump's own figures standing in the tab; the command ends with an error that names it.
  - **Full dumps only** (`SnapshotFeatureIds.ProcessMemory`): a gcdump has no regions, and the tab then says what it needs. A macOS dump is refused with its reason, and so is a
    Windows dump without a list of regions. Live processes are not covered.
  - **Where**: a fifth tab, Memory, on an open snapshot, and the command `memory`. No other view moved.
- Consequences: the dump file is read again for each answer (the heap's parts come from the loaded graph), 0.6 to 1.4 s for small dumps and
  2.8 s for a 4.4 GB one; nothing of it is kept in the index cache. "Everything else" holds some of .NET's own working memory too, since the runtime
  does not list all of it: with Server GC two equal blocks of 188 MB in the Medium dump, most likely its mark lists (not
  confirmed). The worker logs every part, the system's counts and the sizes and addresses of the largest stacks and of the largest ranges nothing claimed, never their content.
  A process's sharing of memory with others is not known from a dump, so the total can differ from what the system's tools show. A Windows dump records the
  system's own count of private memory, which is shown beside the total: within 2.3 MB of it on .NET 6 to 11, and 4,234 against 4,237 MB for the Medium dump (Server GC).
