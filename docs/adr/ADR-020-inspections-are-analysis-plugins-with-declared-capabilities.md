# ADR-020 Inspections are Analysis plugins with declared capabilities (added in sprint 1.6)

- Context: dotMemory's inspections (duplicate strings, sparse arrays, finalizable objects, fragmentation) are its
  quickest route to a finding, and Phase 2's leak detectors (sprint 2.6) take the same shape. Some need only the graph,
  others read values from the dump; gcdumps (1.8) cannot answer the latter.
- Decision: an inspection is an `IInspection` in Analysis: a CLI name, a title, a one-line cause and fix, the
  capabilities it requires, and a run over the graph and, when available, the typed reader. Its rows are a typed table
  formatted per page; hidden columns (`TypeName`, `Module`, `Scope`, or an `Address`) say what a row opens. The worker
  lists inspections with the reason each unavailable one cannot run and refuses to run those
  (`CapabilityNotSupported`); front ends show them as unavailable, never as empty. Results are result sets, computed
  on demand and not persisted.
- Requirements are capabilities and loader facts (`SnapshotFacts`); one rule (`InspectionAvailability`) explains a
  missing one for listing and for running. Contracts owns the names front ends rely on (`InspectionColumns`,
  `InspectionNames`); Analysis mirrors them, checked by the architecture tests.
- Consequences: new inspections and the 2.6 detectors are one class each, testable on synthetic graphs with known
  answers; the UI and CLI need no change to show them (fragmentation is also drawn as bars, by its contract name).
  Inspections that read the dump are bounded by the reader's speed (duplicate strings reads every string whose size
  occurs twice or more). The context grows additively for 2.x: derived data per snapshot (reverse references,
  dominators) through the context, an optional baseline snapshot for growth detectors, and requirements beyond
  capabilities; runs may become asynchronous then.

- Amended in sprint 2.6 (the leak detectors): an inspection has a kind (`Waste` or `Leak`); leak detectors name a leak
  pattern, its cause and its fix, and count reachable objects only (a walk from the roots, `Reachability`), since
  garbage not yet collected is no leak. The context grew as planned: an optional baseline snapshot (another open
  snapshot, matched by stable keys such as a static field's name, never by address, ADR-018) for the detectors that
  measure growth, and the incoming references for those that follow references back, both supplied by the worker only
  to the inspections that declare them; a baseline the inspection cannot read is refused. Detectors that read fields
  are unavailable on gcdumps, with the reason. Each threshold is a constant logged as the rule's parameters; the known
  answers name what each detector must report for each leak fixture, and a clean LeakyApi run must report nothing.
  Reachable means reached from a retaining root other than the finalizer queue (its objects are already dead), or
  frozen. Precision over recall (review): an event is a multicast delegate in a field of the publisher's own, or a
  single delegate in a field named as a field-like event; a timer is a periodic one in the queue; HttpClients count by
  the distinct handlers they own; what is left out is logged by reason with its most common keys. A detector row opens the type's reachable objects (`InstanceScope.Reachable`), never the whole
  type, so whole-type actions such as Retained by set stay with whole-type rows.
- Amended in 4.6 (peer review 4.5 H2): an inspection that reads fields says what it could not read (`InspectionResult.Unread`: how many of
  how many, and of what). The worker adds it to the answer's note ("N of M reachable timers could not be read, so they were not checked"),
  and refuses an answer that could read none of it: a clean answer means checked, but for the detectors the Backlog names (review of
  4.6, M17). The DTO keeps its shape; the counts reach clients as words.
- Amended in 4.7 (peer review 4.5 H6): an inspection declares the memory it works in (`IInspection.WorkingBytes`: a byte per object by
  default, Duplicate strings 49 bytes per string and its rows), and the worker runs it inside a memory reservation of that size,
  refused with the reservations' next step when it cannot fit. Duplicate strings lists the 10,000 values that waste the most and
  counts the rest in its totals and note (version 3).
- Amended in 4.12 (peer review 4.5 M12): an inspection says whether it applies to a snapshot (`IInspection.NotApplicable(graph)`, null
  by default), decided from the snapshot itself and before its capabilities: the WPF leak detectors apply when the snapshot shows WPF
  was loaded (below). One that does not apply is listed with why (`InspectionInfo.NotApplicable`; its
  `Unavailable` is then null, since there is nothing to look for either way) and, when run, answers no rows with that reason
  (`InspectionResult.DoesNotApply`, `InspectionResultDto.NotApplicable`, protocol 28), never "0 found": nothing was looked for. The
  worker logs it as it logs an unavailable one; the Inspections page shows the reason on the tile, does not run it and lists it last
  in its group, and `inspect` says "does not apply" with the reason and exits 0 (JSON: no count, null; CSV: the reason alone). A
  snapshot applies when one of its types comes from WindowsBase.dll or is named as one of WPF's own (a single-file app or a
  gcdump may record no module), and the reason says how many types were checked. "Applies" is a rule of inspections only; features
  and lessons with platform requirements are M12's other half (Backlog). The WPF detectors follow holders verified field by field
  in dumps of the WPF fixture (LeakyWpf), as the 2.6 detectors follow the runtime's, and count an object only when WPF's holders
  alone keep it: reachable from the roots, but not by a walk that avoids the holders (`Reachability.ComputeAvoiding`). A live
  binding, an items control on screen or a handler on a shown element keeps the same holders, so the fixture's `--live` look-alikes
  stand beside every leak and must not be counted (review of 4.12, H1). A value-changed handler counts only when its element is
  gone from the app, whatever keeps its subscriber, and a row holds objects of one type.
- Amended in 4.13 (review of 4.12 L29 and M16). On an element the app still reaches, the value-changed detector (rule version 2)
  counts a pile-up: 10 or more subscribers of one type that only WPF keeps, on one element (closed views' view models still watching
  the main window). The ambiguity x:Name was deferred for is narrowed here rather than accepted: a subscriber is judged by what it
  stands for (a closure by the object it was made in, a delegate by its target), and one whose object the app reaches, one holding
  another WPF element the app reaches (an input element by its interfaces, or a grid's or list view's column: a helper per column
  or item; a shared brush, image, style or command is no element), a closure made without an object and groups under 10 stay live,
  each reason with its groups named in the basis; a closure or delegate that could not be traced to its object is unread. Fan-out of 10 or more helpers that hold no live element can still be reported:
  a lead to check, as the guide says. The WPF detectors need the statics checked (`SnapshotFacts.StaticsChecked`): every holder
  hangs off a static, so a heap dump of .NET 8 taken on Windows is refused with what to capture, never "0 found". The holders are
  the same in the WPF of .NET 8, 9 and 10 (LeakyWpf built for each and checked in CI); .NET 8 needed no change, since the loader
  roots thread statics by their field (since 4.7). A holder's table that could not be read (a
  descriptor's, or none found) makes its holders unread, since the walk would take what it keeps for live. The walk reserves about
  5.25 bytes per object (`WorkingBytes`). A pattern whose leaked case cannot be told from a wanted one is deferred (x:Name),
  precision over recall as before.
