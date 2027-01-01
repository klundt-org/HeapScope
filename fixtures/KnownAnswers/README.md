# Known answers

One JSON file per leak or semantic fixture in `fixtures/Leaks` (ADR-013), and `Wpf.json` for LeakyWpf (sprint 4.12). They state what
an analysis of a dump of LeakyConsole, LeakyApi or LeakyWpf must find. Integration tests (`KnownAnswerTests`, `LeakyApiGrowthTests`,
`DisabledLeakTests`) verify every statement against real dumps with ClrMD; HeapScope's own analysis features are
then tested against the same files.

## Runtimes

Since sprint 4.7 the fixtures build for net8.0, net9.0 and net10.0, since 5.6 for net6.0 and net7.0, and since 5.2 for net11.0 (by the .NET 11 SDK, in a step of its own:
`build/net11-fixtures.sh`), and `HEAPSCOPE_FIXTURE_RUNTIME` picks the one the tests
and `build/fixture-dump.sh` run (net10.0 when unset). CI checks the answers on .NET 6 to 9 and 11 as well as 10, on Windows and
Linux (the known answer classes and `check-known-answers.sh`). An answer that differs by runtime is stated in its file: a delegate's size, and the unbounded dictionary's path. A string literal is in the frozen heap from .NET 8 on, which the tests of `RuntimeKinds.json` know. LeakyWpf (sprint 4.12) builds for the same runtimes since 4.13, so `Wpf.json` is checked on Windows with each.
A heap dump of .NET 7 or 8 taken on Windows leaves out the statics, so the tests take full dumps of .NET 6 to 8.

## Format version 1

| Field | Required for | Meaning |
|---|---|---|
| `formatVersion` | all | `1`. Bump on any incompatible change. |
| `name` | all | Leak name (`ILeak.Name`) or semantic fixture name; equals the file name. |
| `kind` | all | `leak`, `semantics`, `inspection`, `detected` (the 2.6, 3.5 and 5.2 detector leaks, outside the five `leak` fixtures: types, roots and detections only), `clean` (LeakyApi's clean workload: no detections) or `wpf` (LeakyWpf's leaks, Windows only: types, roots and detections, each detection exactly `perItem` per item made, and the `--clean` run none). |
| `description` | all | What the fixture does. |
| `types` | all | Fixture-owned types and instances per item (`perItem`). A dump of N items has exactly `N * perItem` instances. `types[0]` is the item type. |
| `census` | leaks | Every type an item creates, including BCL types. `exact: false` means other code creates the type too (or it is recreated, like dictionary nodes on resize), so only a lower bound on growth holds. `shallowBytes` is the x64 instance size where fixed, and `shallowBytesNet11` that on .NET 11 where it differs (sprint 5.2: delegates lost a field). |
| `roots` | leaks, rooted semantics, wpf | How items are kept alive: `kind` uses HeapScope's `RootKind` names; for static fields `declaringType` and `field`; `itemType` when the root retains a type other than `types[0]`. The named roots are the only retainers of their items, except in `wpf`, where a root (two are thread statics of WPF's) reaches at least its items and the live look-alikes too. |
| `runtimeRoot` | leaks | How the runtime itself roots the static storage: GC root kind and the container that references the static value. |
| `growingCollection` | leaks | The object that grows with the leak (what a "growing collection" detector names). |
| `pathShape` | leaks, rooted semantics | Expected retention path from the first root to an item (grammar below). |
| `pathShapeBeforeNet8` | where it differs | `pathShape` on .NET 6 and 7 (sprint 5.6): a `ConcurrentDictionary` keeps its nodes in a `Node[]` there, and in a `VolatileNode[]` from .NET 8 on. Optional, so the format version stays 1. |
| `minRetainedBytesPerItem` | leaks, rooted semantics | Lower bound of the retained size of one `types[0]` instance: `base + payloadMultiplier * payloadBytes`. Retained size is the dominator definition: bytes that become unreachable when that instance is removed. Since sprint 2.3 HeapScope's own retained size of the first instance must equal the independent ClrMD computation and meet this bound (`RetainedSizesTests`); a leak type's retained lower bound must cover its items. |
| `presentButUnreachable` | late garbage | Types present in the dump that no retaining root reaches. |
| `heapKinds` | runtime kinds | For each listed type, the object in `field` must be in the given GC segment kind. |
| `fields` | the Inspection fixture | Field values of the fixture's one object as an inspection shows them: `path` (property names for backing fields, dots into nested structs, `[i]` for array elements and `[i,j]` for multi-dimensional ones) and either `value` (the display text) or `type` (a reference's runtime type; addresses vary). Added in 1.5; optional, so the format version stays 1. A long value may be given as `valuePrefix` plus the display `length`. |
| `findings` | inspection (Waste) | What the simple inspections must report (sprint 1.6): `inspection` (its CLI name), `key` (the row's type name, or a string's value for `duplicate-strings`, or `pinned` for `fragmentation`), `count` and `exact` (default true; false means a lower bound). The count is copies of the value (`duplicate-strings`), objects of the type (`loh`, `finalizable`), rows naming objects of the type (`large-arrays`, `sparse-arrays`, `empty-collections`, `oversized-collections`) or pinned objects (`fragmentation`). Optional, so the format version stays 1. |
| `detections` | leaks, detected, clean, wpf | What the leak detectors must report (sprint 2.6): `detector` (its CLI name), `key` (the row's first cell: a static field `Type.field`, an event `Publisher.Event`, a timer's callback target type, an async method `Namespace.Type.Method` (since 3.5), or a type) and `perItem` (default 1): the row counts at least that many per item leaked between the baseline and the current dump (growth, subscribers, timers or objects). A `clean` answer lists none. Optional, so the format version stays 1. |
| `retentionGroups` | retention patterns | Similar Retention of `types[0]` (sprint 3.2): one entry per group, `perItem` members per item, and `paths` naming the static fields its members' paths start at. Optional, so the format version stays 1. |
| `notes` | all | What the analysis must and must not conclude. |

## Path shape grammar

A path shape is an ordered list of steps matched against the actual path as an ordered subsequence (other types
may appear between steps):
- The first step is `DeclaringType.field` and names the root.
- Every other step must be contained in the type name of a path element after generic argument lists are
  removed (`System.Collections.Generic.Dictionary<System.Int32, X>+Entry[]` becomes
  `System.Collections.Generic.Dictionary+Entry[]`); compiler-generated names keep their empty `<>`
  (`<>c__DisplayClass`).
- A step ending in `?` is optional (for example a multicast invocation list that exists only with more than one
  subscriber).
- `(dependent handle)` marks an edge that exists only through a dependent handle (ConditionalWeakTable).

## Test parameters

The detector runs (sprint 2.6, `DetectorTests`) use LeakyApi with 100 items per request, a baseline dump after 10
requests and a current one after 50 more, for every leak and for the clean workload. The shared test dump uses 2,000
items per leak with a 32 byte payload and 64 event publishers (so invocation lists are multicast), 500 semantic items,
20 runtime kind items, 300 late garbage items, 200 retention pattern items, and the inspection and waste fixtures.

The WPF runs (sprint 4.12, `WpfDetectorTests`, Windows only, on each runtime since 4.13) start LeakyWpf with `--leak all --count 300 --live`, and again with
`--clean --live`, and dump each once it is ready: the live look-alikes (WPF holds them as it holds the leaks, but the app reaches them)
must not be counted. LeakyWpf builds on every system (Windows targeting); its tests skip elsewhere and say why.
