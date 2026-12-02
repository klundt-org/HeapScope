# Sprint 4.13 review: WPF detectors on .NET 8 and 9, and handlers from closed views

Reviewers: solution-architect, senior-dev, gc-specialist, support-engineer (2026-12-01), on the sprint's changes against `develop`.
Phase 4 autonomy: Moderate findings take their recommended decision, marked "decided autonomously".

## High

- H1 (senior-dev) `WpfValueChangedHandlersDetector`'s class comment cited "since 4.13, review of 4.12 L29", which
  `SourceCommentTests` refuses (no sprint or review ids in src comments); the gate failed on it. Fixed: the comment says the rule,
  and the history is in ADR-020's 4.13 amendment. Status: Fixed.
- H2 (gc-specialist; senior-dev and solution-architect as Moderates) On an element the app still reaches, a subscriber kept only by
  its handler by construction counted toward a pile-up: a closure made in a loop (`<>c__DisplayClass`, one per iteration) whose
  object is live, or a delegate wrapped as a target. Ten toolbar buttons watching the main window through lambdas would be reported
  under the compiler's type. Fixed: a subscriber is judged by what it stands for (`Owner`: a closure's `<>4__this`, through the
  closures it is nested in; a delegate's target); one whose object the app reaches is live, and a closure made without an object is
  left out, never counted under the compiler's type; each is counted in the basis. The fixture's `--live` adds 12 such closures of a
  live toolbar on the shell. Tests: `On_an_element_in_use_a_subscriber_is_judged_by_its_owner_and_one_serving_another_live_element_or_watching_twice_is_not_piled`,
  `WpfDetectorTests` on each runtime. Weak handler wrappers (a subscriber holding the real one through a WeakReference) are not told
  apart yet (Backlog). Status: Fixed.
- H3 (support-engineer) The groups under the per-element threshold were summed into one number, so a missed pile-up ("9 closed view
  models watch my main window") could not be traced from the log. Fixed: the basis lists the groups under the threshold, largest
  first, each as "{type} x{subscribers} ({handlers} handlers) on {element type} 0x{address}", capped at 50. Test: the pile-up test's
  basis. Status: Fixed.
- H4 (support-engineer) The log did not tie a reported type to the element it piled up on. Fixed: the basis lists each pile the
  same way, with the element's address. Status: Fixed.

## Moderate

- M1 (solution-architect) Above the threshold, the rule could not tell a leaked pile from wanted fan-out (a helper per column
  watching the grid), against ADR-020's precision over recall. Fixed (decided autonomously): a subscriber holding another WPF element
  the app still reaches (from PresentationFramework or PresentationCore) serves it and is live; with H2's owner rule, ADR-020's 4.13
  amendment says what is narrowed and what remains (fan-out of helpers that hold no live element is still a lead to check). The
  fixture's `--live` adds a grid with 12 column helpers. Status: Fixed.
- M2 (solution-architect) A pile-up row's Elements detail counted handlers ("on App.Shell, still in use (300)" for one shell).
  Fixed (decided autonomously): the detail is counted once per pile, so n is elements; the info-text draft says so. Status: Fixed.
- M3 (senior-dev, solution-architect) The pile-up test covered distinct subscribers in one tracker only. Fixed (decided
  autonomously): a second test covers a subscriber watching twice (6 subscribers, 12 handlers: under the threshold), one type on
  both sides (20 open and 11 closed view models on one shell: 11 counted), closures with live, closed and no owners, and column
  helpers; the first asserts the rule's version and parameters. A pile cut at `MaxHandlers` stays untested (Backlog). Status: Fixed.
- M4 (support-engineer; solution-architect and senior-dev as Lows) The basis mixed units: "piled up on {piles} elements" counted
  (element, type) groups, and the counts were handlers. Fixed (decided autonomously): subscribers and handlers, groups and elements
  are counted apart. Status: Fixed.
- M5 (support-engineer) logging.md did not say what the version 2 basis holds. Fixed: its "Applies" bullet adds the 4.13 counts and
  lists. Status: Fixed.
- M6 (gc-specialist) Every WPF holder hangs off a static, so a heap dump of .NET 8 taken on Windows (no statics) made every holder
  unreachable and answered "0 found" with only the generic statics note. Fixed (decided autonomously): the WPF detectors require
  `SnapshotFacts.StaticsChecked`, so such a dump gets the existing refusal with what to capture. Test:
  `The_wpf_detectors_need_the_statics_since_every_holder_hangs_off_one`; an integration run on a .NET 8 heap dump of LeakyWpf is
  Backlog. Status: Fixed.

## Low (listed, not fixed)

- L1 (support-engineer) The guide's wording gave no next step for a group under 10, and "still in use" means reachable from a root.
  (The guide now says the log lists those groups, with H3.)
- L2 (support-engineer) `DetectorGraph.Top` ends with "and N more types" where the keys are element details.
- L3 (senior-dev) `onLive` makes a list per live element with a WPF-only helper and a distinct count per group, and the loops over
  handlers do not check the token (gc-specialist: about 100 bytes per handler, not in `WorkingBytes`).
- L4 (senior-dev) The runtime check is on the leaky dump only and proves the CLR, not WindowsDesktop's WPF.
- L5 (senior-dev) `Version` sat between the constants (moved with H1's change).
- L6 (senior-dev) `TestPaths.LeakyWpfExe` says "built on every system", though the integration project builds it on Windows only;
  the LeakyWpf csproj comment cites a review id.
- L7 (solution-architect) The 4.13 decisions sat inside the 4.12 amendment (their own bullet since H2's change); the ADR index line
  in docs/adr/README.md still ends at 4.12.
- L8 (solution-architect) The sprint did not record why .NET 8 needed no change (the ADR amendment now does).
- L9 (solution-architect) `Version => 2` had no comment on what changed (it has one since H1's change).
- L10 (solution-architect) `ShellBehaviors = 5` is duplicated in the test and the fixture and must stay under the threshold.
- L11 (gc-specialist) No test shows the graph reaches the holders through the "(thread static)" roots on .NET 8 rather than another
  path (the root names could be asserted as `LoaderKnownAnswerTests` does).
- L12 (gc-specialist) A list cut at `MaxHandlers` is said in the note but not in `Unread`; long-lived elements are where it happens.
- L13 (gc-specialist) Grouping by exact type misses a pile of several view model types (six types, five each) and splits generics.
- L14 (gc-specialist) Only trackers and their tables are avoided: a subscriber or element a binding or view record also keeps looks
  reached by the app.

## Confirmations

Round 1 (each fix back to its reviewer): H1 Confirmed (senior-dev); H2 Confirmed (gc-specialist, senior-dev); H3 and H4 Confirmed
(support-engineer); M1, M2 and M3 Confirmed (solution-architect; senior-dev: M3 in part, the two cases left are L15); M4 and M5
Confirmed (support-engineer); M6 Confirmed (gc-specialist). The re-checks found:

- H5 (support-engineer; solution-architect as Moderate, gc-specialist and senior-dev as Low) A closure or delegate whose
  `<>4__this` or target could not be read, or led out of the snapshot, was counted as "made without an object" (live): a damaged
  read made a pile disappear into a clean answer. Fixed: `Owner` answers an owner, none (no such field, a null one, a static
  method's delegate) or unread; the unread are counted in the basis and said in the note. It follows any `CS$<>8__locals*` field.
  Test: the owner test's unreadable `<>4__this` case. Status: Fixed.
- H6 (support-engineer) The three reasons a subscriber on an element in use is left out as live were totals only. Fixed: each is
  listed by owner or subscriber type and element (with the element held, for one serving another), largest first, capped at 50.
  Test: the owner test's basis. Status: Fixed.
- M7 (solution-architect, senior-dev, gc-specialist, support-engineer) "Holds another WPF element" was any reachable object of
  PresentationFramework or PresentationCore: a closed view model holding a shared brush, image, style or routed command was taken
  as serving and the pile missed, an app's own control was not an element, and without module names the check never matched.
  Fixed (decided autonomously): an element is an input element by its interfaces (`System.Windows.IInputElement`: UIElement,
  ContentElement, UIElement3D) or a column of a grid or list view by name, cached per type; no module is read. Tests: the owner
  test's brush case (still piles up, holding the watched shell too) and app control case (serving). Status: Fixed.
- M8 (support-engineer; senior-dev as Low) The guide and the class comment said a lambda counts as its object everywhere; only on
  an element in use. Fixed: both say so. Status: Fixed.
- M9 (gc-specialist) A WPF detector on a dump without statics got the refusal written for growing static collections ("finds
  collections by the static fields that hold them"). Fixed (decided autonomously): `IInspection.ReadsThroughStatics` says what each
  reads; the WPF detectors' is "finds what WPF keeps through its static fields" (a draft). Test: the statics test. Status: Fixed.
- Lows from round 1's re-checks, listed: L15 (senior-dev) a pile spread over two trackers of one element and a subscriber both piled
  and on a gone element are untested; L16 (support-engineer, senior-dev, solution-architect) in one row's Elements cell a pile's
  detail counts elements and a gone element's counts handlers; L17 (support-engineer) the piles were listed in dictionary order
  (now largest first, with H6's listing); L18 (gc-specialist) the acceptance does not check which basis count the live closures land
  in (the fixture's pile-up now subscribes half through closures made in the view model, so a broken trace halves its count);
  L19 (gc-specialist) the element check per reference (cached per type since M7).

Round 2: H6 and M8 Confirmed (support-engineer); M7 Confirmed for the code (all four; senior-dev: its brush and watched-shell cases
passed whatever the rule did, since their interfaces were not registered: now they are); M9 Confirmed (gc-specialist,
solution-architect); the fixture's closures Confirmed as the real-dump proof of the owner trace (gc-specialist, solution-architect).
H5 was Confirmed by gc-specialist but not in full by support-engineer and solution-architect:

- H5, its rest (support-engineer; solution-architect as Moderate, gc-specialist as Low) A closure whose fields could not be read at
  all (ClrMD answers an empty list for a type it cannot resolve) was still "made without an object". Fixed: a closure always has
  fields (one capturing nothing is the cached lambda, left out before), so none read is unread; the test's closure made in a static
  method now holds a captured local, and a closure with no readable field is unread. Status: Fixed.
- M10 (senior-dev, gc-specialist; solution-architect and support-engineer as Lows) The element check's `ReadInterfaces` was not
  guarded (it can throw on odd metadata, 4.12 M13), and "could not tell" was cached as "not an element", so a helper of a live
  element could be counted as a pile, unsaid. Fixed (decided autonomously): the read is guarded as the collection detector's is; a
  type is an element, not one, or unknown (asked again of its next object); an owner holding no element and at least one type whose
  interfaces could not be read is unread, counted in the basis and the note, never piled. Tests: helpers holding a type whose interfaces are not known and one whose read throws.
  Status: Fixed.
- Lows, listed: L20 (support-engineer) "x{n}" counts handlers in the reason groups and subscribers in the piles; L21
  (support-engineer) the unread are a total, not grouped; logging.md's third reason did not say "or delegates to a static method"
  (aligned with M10's doc change); L22 (gc-specialist) a multicast or wrapper delegate as the subscriber answers "a static method";
  L23 (senior-dev, gc-specialist, solution-architect) a column is known by its own name only (an app's or a third party's column
  subclass is not), and a helper holding its element through a list, an array or a nested closure is not seen; L24 (senior-dev) a
  closed view model holding the main window while watching a child of it is taken as serving; L25 (senior-dev) on real dumps only
  the column path of the element check is exercised, not `IInputElement`; L26 (gc-specialist, solution-architect)
  `IInspection.ReadsThroughStatics`'s default is growing static collections' sentence.

Round 3: H5's rest Confirmed (solution-architect); M10 Confirmed (gc-specialist, solution-architect). Lows, listed: L27
(gc-specialist, solution-architect) a type whose interfaces read keeps failing is read again for each of its objects (an exception
each; `TypeInterfaces` caps its tries per type); the review's wording of M10 was corrected to the code's (any unknown type and no
element is unread). H5's rest and M10 also Confirmed by support-engineer, with L28: the handlers whose held type could not be
read are a total, not grouped by owner, element and the type (as the collection detector names its unread types).
M10 was not confirmed in full by senior-dev:

- M10, its rest (senior-dev) Where PresentationCore's metadata is missing (a heap dump of a WPF app opened on another machine, or on
  Linux), ClrMD answers a list without WPF's interfaces, not null: every element looked like none, and helpers per element piled up,
  unsaid (the collection detector knows the same, "an answer without IEnumerable is no answer"). Fixed: once per run, watched
  elements the app still reaches are asked (at most 256) whether they are input elements; when none says so, WPF's interfaces are
  taken as not readable, every element answer but a column's name is unknown, and those helpers are unread; the basis says which
  and how many elements were asked. Test: `Where_wpf_interfaces_cannot_be_read_helpers_holding_live_objects_are_unread_not_piled`.
  Status: Fixed. L29 (senior-dev): an unknown type is asked again per object (with L27).

Round 4: M10's rest Confirmed (senior-dev), which found:

- M11 (senior-dev) Where WPF's interfaces cannot be read, the user saw only the generic "not checked" note, with no cause and no
  next step. Fixed: a note of its own says WPF's type information could not be read in this dump and what to do (open it with
  HeapScope on Windows with the app's .NET desktop runtime installed, or capture a full dump), a draft. Test: the missing-metadata
  test asserts it. Status: Fixed.
- Lows, listed: L30 the probe takes a dump whose watched elements are all non-input DependencyObjects (columns, Freezables) for one
  without WPF's interfaces; L31 with WPF's interfaces unreadable, even BCL types (strings, arrays) held count as unknown; L32 the
  cache clearing after a failed probe has nothing to clear, and the probe goes on past its cap instead of stopping; L33 the
  missing-metadata test has no pile that must still be found.

Round 5: M11 Confirmed (senior-dev). Lows, listed: L34 the note's next step does not say the same version of the desktop runtime
(proposed to the owner with the draft); L35 no test asserts the note is absent when WPF's interfaces are readable.

All High and Moderate findings are Fixed and Confirmed.

## Markdown sweep

Every tracked Markdown file was checked against the code as it stands after the fixes. Changed: docs/adr/ADR-020 (its own 4.13
bullet), docs/adr/README.md (the index line), docs/ARCHITECTURE.md (LeakyWpf's runtimes), docs/architecture/code-map.md (the
value-changed detector, the fixture), docs/architecture/logging.md (the version 2 basis), docs/DEVELOPER.md (LeakyWpf's leaks,
look-alikes and runtimes), docs/USER-GUIDE.md ("WPF leaks"), docs/design/info-text.md (Sprint 4.13 additions, drafts),
docs/BACKLOG.md (built in 4.13, and what its review leaves), docs/SPRINTS.md, fixtures/KnownAnswers/README.md and Wpf.json. No em or
en dashes in the changed files. LICENSE, ADDITIONAL-TERMS.md and COMMERCIAL.md were not touched.
