# ADR-034 Runtime leak detectors and the unreachable set (added in sprint 3.5)

- Context: 2.6's detectors name application patterns (static collections, events, timers, disposal). Missing are
  what the runtime holds for an app that misuses it (waiting async calls, a stuck finalizer), the types that
  grow, and the garbage a dump still holds.
- Decision: three leak detectors over the graph. `pending-async-methods` counts reachable `AsyncStateMachineBox<T>`
  objects (and the debugger's `DebugFinalizableAsyncStateMachineBox<T>`) whose task has not ended (`m_stateFlags`, so
  full dumps only), by async method, from 1,000 calls; the framework's own methods wait by design and are left out and
  logged. `finalizer-backlog` counts the objects the finalizer queue roots (ready for finalization), from 1,000, with a
  row per type of at least 100. `type-growth`, with a baseline, counts reachable objects per type key (ADR-018: name and
  module), framework types (by namespace or module) left out, from 1,000 more and 50% more; both snapshots must have a
  complete graph and exact counts (full dumps: a gcdump names nested types differently and may be sampled), and a
  baseline captured later is not compared. Each row opens its objects as a set. `ObjectSetKind.Unreachable` is the
  complement of `Reachability.ComputeFromPathRoots`, the retention views' roots (ADR-024, finalizer queue included), so no
  member has a path or retains anything; the leak detectors keep `Reachability.Compute`, which does not start from the
  finalizer queue (objects waiting for their finalizer are dead for them). Refused for gcdumps and incomplete dumps; its
  log line says how much only the finalizer queue holds. Protocol 19.
- Consequences: async calls that wait by design (requests in flight, background loops) count too, so the note says to
  compare with the work in flight. A blocked finalizer thread is named by its effect, not its stack (which needs a
  debugger). Type growth by type misses growth in framework types, which the growing static collections detector and
  Compare cover; type growth counts young objects too, so load alone can add some (old-generation growth is in the
  Backlog). Pooled `ValueTask` boxes have no task state and are not counted; methods compiled with .NET 10's opt-in
  runtime async have no box. Objects finalized between two snapshots are not reported: it needs the address match
  (ADR-032) of the baseline's finalizable objects not yet run, and is in the Backlog.
- Amended in 4.5: the unreachable set is also refused for a full dump without the fact `HandlesChecked` (GC handles that could not all be
  checked, or a cache from before loader version 5), every detector that counts reachable objects says it in its note, and `type-growth`
  refuses a baseline unless both snapshots have it (what a dump lacks depends on its heap count when it was taken).
- Amended in 4.7: the same for a full dump without the fact `StaticsChecked` (none of CoreLib's reference statics read, as in a heap
  dump of .NET 7 or 8 taken on Windows, or a cache from before loader version 8); the growing static collections detector, which finds
  collections by the static fields that hold them, is refused there.
- Amended in 5.2: runtime async is read. .NET 11 compiles a method so when its project opts in (`runtime-async=on`); it has no state
  machine box, and each suspended call is a continuation object named by its layout (`Continuation_16_0_2`), which the runtime
  drops when the call ends. `pending-async-methods` (rule version 2) counts the reachable ones with the boxes, by the method the
  object's `ResumeInfo.DiagnosticIP`, an address in its code, belongs to (`IObjectReader.ReadSuspendedMethod`). A call whose
  method cannot be read counts as unread, never as none, with the reason in the basis (the layout, memory the dump lacks, or an address
  in no method), and a continuation type without a module is read too. A row of such calls opens the calls it counted and names no type:
  many methods share one. Measured on 11.0.1, cold and after 120,000 warm-up rounds: a runtime async method that awaits a state machine
  method, directly or through an interface and returning `Task` or `ValueTask`, leaves one box and one continuation, each under its own method, so no
  call counts twice. A type argument that is a reference type reads `T`: the code is shared.
- Amended in sprint 5.3: a baseline is refused as captured later only when both dumps recorded their time. A Linux core dump does not, so its
  time is its file's, which a copy changes: `type-growth` (rule version 2) compares then, and says to check the order. Both growth
  detectors also say when the two dumps are of different runs with the same process id and name, as every container's process 1 is:
  under half of the baseline's frozen objects are at their addresses (`RunCheck`, ADR-032's rule).
- Amended in sprint 5.6: with too few frozen objects to go by (a dump of .NET 6 or 7 has none) both growth detectors say that HeapScope cannot
  tell whether the dumps are of one run, instead of taking them for one.
