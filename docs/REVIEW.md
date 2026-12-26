# EQUI Editor onboarding and improvement review

October 24, 2026 · local source `2f2fa59` · version 3.0.4.

This report is the historical onboarding audit. October 28 implementation work has addressed its first recommended task (pending XML protection), partially fixed undo/index invalidation, added text-focus guards and a repository Windows regression runner. All 18 regression scenarios and Debug/Release builds pass; actual dialog/native-keyboard interaction remains unverified. See dated notes in KNOWN_ISSUES, DEVELOPMENT, BASELINE and ROADMAP for current behavior rather than treating the original findings below as unchanged defects.

The subsequent October 28 step protects the identified K08 recursive paths with cycle/depth/work guards, explicit partial-inspection diagnostics and shared-definition handling. The suite now has 35 passing scenarios, including 17 isolated traversal cases. This historical report's original unsafe-recursion finding is superseded for those paths; other resource/fidelity findings remain open.

## 1. Executive summary

EQUI Editor combines XML editing, a visual layout workspace, reference tools and resource diagnostics for EverQuest interfaces. It is a C# WPF Windows desktop app targeting .NET 8, with Windows Forms dialogs and no explicit external packages. The interface has already been reorganized around hierarchy, preview, inspector and utility tools.

The unchanged application builds successfully and passes its six built-in model tests. A framework-dependent Release publish also succeeds. This establishes a development baseline, not game-rendering correctness. The largest risks are losing unapplied XML text, inconsistent derived state after edits/undo, divergent reference operations, and a renderer that still uses substantial heuristics. These are reasons for focused repairs and tests, not a rewrite.

The initial working tree was clean. Local main is behind cached origin/main by a README-only commit; that documentation was inspected without altering the branch. Most historical development is recorded in Change Log.md rather than granular Git commits. Production code and game files were not changed during this review.

## 2. Architecture overview

App starts MainWindow and executable-relative storage. EqXmlInspector loads/mutates the active XDocument, validates it and computes geometry. UiProjectResourceService separately loads included/default/sibling XML as merged copies. MainWindow owns selection, caches, history, persistence, texture decoding, WPF rendering, diagnostic reports and theme repainting.

```mermaid
flowchart LR
  XML[Active XML] --> Model[XDocument]
  External[Default/custom includes] --> Resolver[Merged resources/indexes]
  Model --> Layout[Inspector layout]
  Layout --> Preview[WPF preview]
  Resolver --> Preview
  Art[Textures/decoders] --> Preview
  Preview -->|visual commands| Model
  Model --> Buffer[XML editor text]
  Buffer -->|explicit Apply| Model
  Model -->|Save and backup| XML
```

The crucial boundary is between editor text and applied XML; they are not automatically synchronized. Other separate representations include copied resource definitions and element-keyed caches. [ARCHITECTURE](ARCHITECTURE.md) provides the source-file/model inventory and all thirteen workflow traces.

## 3. Feature inventory

| Feature | Main files | Status | Limitation | Improvement |
| --- | --- | --- | --- | --- |
| XML open/property edits/save | MainWindow; EqXmlInspector | Partial | Preservation and pending-buffer issues | Session and safe persistence |
| Raw editor/navigation | MainWindow.xaml/.cs | Partial | Manual Apply; highlighting/shortcuts inconsistent | Buffer-aware command routing |
| Preview/layout/anchors | EqXmlInspector; EqVisualElement; MainWindow | Partial | Local controls only; heuristic constraints and writeback | Shared resolver and pure layout rules |
| Resource/includes/textures | UiProjectResourceService; MainWindow | Partial | Discovery works in synthetic cases; provenance/cache/format gaps | One resolution graph and isolated decoders |
| Frames/tabs/control art | RenderPlan models; MainWindow builders | Partial | Generic chrome; no true nine-part frame compositor | Verified source/destination geometry |
| Smart references/bulk tools | MainWindow; inspector setters | Partial | Duplicate mutation implementations and local scope | Typed reference-aware transactions |
| Undo/redo | MainWindow snapshots | Partial | Indexes not rebound consistently | Common replacement lifecycle |
| Dark mode | XAML; theme helpers | Partial/unverified visually | Runtime repaint plus style exceptions | Semantic resource styles and screenshots |
| Build/internal QA | csproj; QaSelfTestService | Implemented baseline | Six model tests, no test project/CI | Regression suite and release manifest |
| Resolution packages | None; bulk scale is related only | Planned | No profiles/viewport/variant pipeline | Verified layout foundations first |

The expanded table in [FEATURES](FEATURES.md) maps every major tool to its implementation and evidence. Existing visual-control placement, current-file header and page/container targeting already fulfill much of the earlier UI design intent.

## 4. Critical problems

| Problem, source and confidence | Why it matters / root cause | Suggested correction |
| --- | --- | --- |
| K01: pending XML text, MainWindow.TextChanged/Save/dirty guards; high, source-confirmed | Save writes an older model; typing does not trigger discard protection | Track pending text and share Apply/Discard/Cancel across boundaries |
| K02/K11: RestoreDocumentFromSnapshot, property paths, report selections; high, source-confirmed | Indexes can reference old/copied documents; resource edits have no persisted owner | Central revision/invalidation and document ownership checks |
| K04: SetItemName/DuplicateElement and ordinary/smart commands; high, partially reproduced | Pages references remain old; nested IDs duplicate; deletion/comments clean different references | Typed shared mutations, collision rejection and subtree remapping |
| K05/K06: LoadDocument, CreateBackupForFile, SaveCurrentFile; high, serializer loss reproduced | DOCTYPE dropped; output not lexical-preserving; backups collide and saves can partially write | Preservation contract, unique backups, atomic writes/conflict detection |
| K03/K07: GetVisualElements and drag/resize; high, reproduced | External controls found as resources remain omitted; anchors override changed Location | Resolver shared by layout and writeback based on controlling rules |
| K08: recursive geometry/size/file trace; high source confidence, crash not executed | Seen rows do not stop recursion; cyclic input can exhaust stack | Per-path guards, budgets and explicit cycle diagnostics |
| K09/K10: frame/visibility/layer/alpha paths; high source confidence | Found template is not faithfully drawn; fixed dimensions/clip/visibility can be wrong | Native part geometry and verified visibility/paint policies |
| K13/K14: theme traversal and keyboard preview handler; mixed confidence | Lazy/popup styles escape traversal; RichTextBox may receive visual commands | Scoped styles and focus-routing regression tests |

[KNOWN_ISSUES](KNOWN_ISSUES.md) records fifteen issue groups with reproduction recipes, root causes, locations, confidence, corrections and verification limits. The historical Map Window custom/default difference was not reproduced; missing real assets/screenshots prevent assigning a single proven root cause.

## 5. Recommended architecture improvements

| Incremental boundary | Benefit | Main risk / mitigation |
| --- | --- | --- |
| Document session and mutation transactions | One owner for applied XML, pending text, dirty state, history and save decisions | Event reentrancy/selection reset; characterize transitions before moving code |
| Provenance-aware resolver/reference graph | Tree, layout, diagnostics and paint agree; supports safe cross-file work later | Precedence changes; test default/custom/unsaved overrides and ambiguity explicitly |
| Pure layout/frame geometry | Test anchor/client/part rectangles independently of WPF; enables future viewports | Accidentally canonizing heuristics; establish independent game/resource expectations |
| Image loading/codec service | Known-pixel tests, bounds validation and clearer unsupported-format errors | Alpha/cropping differences; retain golden inputs and test decoder outputs |
| Semantic theme resources | Stable menus/headers/tree/popups without broad property repaint | WPF inheritance/control templates; migrate one role at a time with visual matrix |
| Structured render/diagnostic results | Avoid repeated plan work and status-substring logic | Cached results stale after edits; tie them to session revision and measure first |

Do not migrate the entire app to a new framework or architecture in one pass. Keep the existing interface while extracting boundaries justified by defects and tests.

## 6. Prioritized development roadmap

| Horizon | Work | Effort / impact | Dependencies / components |
| --- | --- | --- | --- |
| Immediate | Pending text protection; state invalidation; cycle guards; safe save/reference mutations | Small–Medium per focused fix / High | Session transitions; MainWindow, inspector, persistence |
| Immediate rendering | Shared lookup, anchor writeback and native frame/clip geometry | Medium–Large / High | Resolver/provenance plus real fixtures; layout/render plans |
| Short-term | Focus-safe shortcuts, texture context, better diagnostic labels, theme consistency and test/release tooling | Small–Medium / Medium–High | Ownership/rule definitions; XAML/settings/reports/build |
| Medium-term | Extract tested boundaries, parent-aware advanced edits, dependency graph/diff and cross-file transactions | Medium–Large / High | Immediate fixes/coverage; services, models, editor commands |
| Long-term | Runtime INI context, resolution viewports, off-screen detection and independently exportable UI variants | Large / High | Verified pure layout and multi-document/package infrastructure |

[ROADMAP](ROADMAP.md) gives per-task effort, impact, dependencies and affected components, including 1080p, 1440p, 4K, ultrawide, smaller screens and multibox profiles. Existing bulk scaling is not a resolution adaptation system. No profile feature was implemented.

## 7. Quick wins

1. Pending-text indicator and guarded refresh/discard.
2. Rebuild caches/indexes on undo/redo.
3. Make copied-resource inspection read-only or open its source explicitly.
4. Bound recursive geometry/resource traces.
5. Unique backup names with source-path metadata.
6. Normalize reference cleanup and reject name collisions.
7. Count duplicate elements once; label unused checks as Pieces/Pages-only.
8. Refresh inferred texture/Save As context.
9. Distinguish parse errors from missing include files.
10. Correct stale QA report version/sample packaging wording.

## 8. Testing and verification

- Debug build/restore: passed, zero warnings/errors.
- Release framework-dependent publish: passed; no installer/clean-machine check.
- Built-in assertion tests: six passed, zero failed through isolated harness.
- Five shipped XML fixtures: parsed and generated geometry; intended broken fixture reports errors.
- Synthetic checks: reproduced rename/Pages miss, nested duplicate IDs, anchored no-op movement, ignored Visible=false, missed Page validation, DOCTYPE loss and external-control layout omission. Synthetic default/custom resource/includes traversal succeeded, including extensionless include cycles and missing-file reporting.
- Desktop: Debug startup screenshot/accessibility inspected. Subsequent sample GUI workflow was interrupted by changed/minimized state and detected user input; no end-to-end editing or dark-mode claim.
- Coverage gaps: save/undo/buffer integration, reference mutation consistency, real resource packages, codecs, frame geometry/pixels, focus handling and themes. No measured coverage percentage exists.
- Game checks: all still unverified, particularly real WDT/frame semantics and default/custom Map Window behavior. Source-derived candidate causes are explicitly hypotheses.

[BASELINE](BASELINE.md) has results/counts/environment limitations; [QA_TEST_PLAN](QA_TEST_PLAN.md) defines additional fixtures, screenshots, geometry expectations and manual/game checks. Review work requiring new game evidence remains outstanding rather than being marked complete.

## 9. Documentation created or updated

- AGENTS.md: concise onboarding, commands, safety and future development standards.
- ARCHITECTURE.md: technology, every source/model role, state boundaries, subsystem map and thirteen workflow traces.
- EVERQUEST_UI.md: verified implementation versus approximations/unknown game rules.
- DEVELOPMENT.md: build/run/debug/test/publish and portable storage/package caveats.
- FEATURES.md: implementation/status/limitations/recommendations inventory.
- KNOWN_ISSUES.md: fifteen evidence-backed issue groups and reproduction/fix guidance.
- ROADMAP.md: replaces obsolete version notes with prioritized dependency-aware work.
- QA_TEST_PLAN.md: updates existing plan and adds regression/theme/game evidence matrix.
- BASELINE.md: actual commands, test counts, synthetic observations and limits.
- REVIEW.md: this report and navigation into detailed evidence.

Production sources, samples, project configuration and Git history remain unchanged. Generated bin/obj are untracked and should not be staged with documentation.

## 10. Recommended next development task

Protect unapplied XML text before all save/navigation/visual-edit boundaries (K01). It directly protects user work and is a small enough scope to review before rendering changes. First characterize Save, Save As, export, reload, open, close and visual-mutation transitions. Add separate pending-buffer state and a common Apply/Discard/Cancel decision. Parse candidate XML before committing; retain the last good model/preview and pending text on failure. Add focused integration checks of buffer, model, dirty indicator and disk output; then verify the actual Windows interactions. Broader session/refactor work should follow from this tested boundary rather than precede it.
