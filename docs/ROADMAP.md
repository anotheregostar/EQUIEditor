# Prioritized roadmap

Based on the October 24, 2026 review of 3.0.4 (`2f2fa59`). These are recommendations, not implemented features. Small means localized work; Medium spans several paths; Large requires subsystem work/iterations. See [KNOWN_ISSUES](KNOWN_ISSUES.md) and [QA_TEST_PLAN](QA_TEST_PLAN.md).

October 28 progress: Immediate 1 has been implemented with automated Windows integration coverage: valid text applies during saves, navigation uses Save/Discard/Cancel, visual mutations pause until text is resolved, and invalid XML remains recoverable. Undo/redo invalidation and text-focus protection were improved as part of that boundary. Actual dialog/keyboard click-through remains open.

Further October 28 progress: Immediate 3 is implemented for layout/size/hierarchy/texture traversal, with bounded diagnostics, shared-definition handling and 17 isolated traversal cases. Immediate 2 now observes ordinary active XML changes, refreshes derived lookup/image state and reports with a live active overlay, blocks foreign mutation targets, and offers owning-file navigation. Nine cache/ownership cases bring the suite to 44 scenarios. This is an incremental boundary, not a full shared resource/session resolver; K07/K15 and visible dialog/theme checks remain.

The prior roadmap described v1.11.2. Default/include discovery and DDS support already exist; tab/frame fidelity, runtime INI context and full project mode remain incomplete.

| Horizon | Task | Effort | Impact | Dependencies | Affected components |
| --- | --- | --- | --- | --- | --- |
| Immediate 1 | Pending XML tracking and Apply/Discard/Cancel guards (K01) | Medium | High | Buffer transition characterization | XML editor, dirty state, all persistence/navigation/mutation boundaries |
| Immediate 2 | Common document replacement/invalidation and resource ownership guard (K02/K11) | Medium | High | Session revision/ownership policy | Undo, selection, indexes, caches, reports |
| Immediate 3 | Cycle-safe bounded layout/size/resource tracing (K08) | Small–Medium | High | Isolated crash fixtures, path versus instance identity | Inspector traversal and FindResolvedTextureFile |
| Immediate 4 | XML preservation contract, unique backups, atomic save/conflict checks (K05/K06) | Medium | High | Save boundary and round-trip/failure fixtures | Loaders, save service, backup metadata |
| Immediate 5 | Unify reference mutations, reject collisions/remap nested duplicates (K04) | Medium | High | Local typed graph and transactions | Inspector setters, smart tools, Pieces Manager, history |
| Immediate 6 | Correct or clearly disable unsupported anchor/layout edit writeback (K03) | Medium | High | Geometry provenance/rectangle tests | Layout, drag/resize/nudge/bulk commands |
| Immediate 7 | One effective resolver for layout/tree/diagnostics; distinguish missing and unsupported (K07/K12/K15) | Medium–Large | High | Provenance/precedence fixtures, active XML overlay | Resource service, inspector, indexes/reports |
| Immediate 8 | Real default/custom Map/frame fixtures; native parts and exact destination geometry (K09/K10) | Large | High | Verified assets/screenshots, resolver, pure geometry tests | NineSliceRenderPlan, tab/container rendering, clipping/alpha |
| Short-term | Focus-safe text/canvas keyboard commands (K14) | Small–Medium | High | Desktop command-routing tests | RichTextBox, bindings, canvas |
| Short-term | Reset inferred texture folder; refresh Save As context; expose include parse reasons | Small–Medium | High | Explicit/inferred folder policy | File/resource loading |
| Short-term | Distinct-element duplicate counts and precise advisory labels | Small | Medium | Reference/key semantics | SmartFind*, diagnostics/associations |
| Short-term | Semantic theme resources and visual regression matrix | Medium | Medium–High | Palette/role definitions | XAML, menus/popups/tree/tables |
| Short-term | Consolidate repeated actions, explain preview/XML/disk effects, persist useful preferences | Medium | Medium | Ownership fixes and workflow review | Inspector/drawer/settings |
| Short-term | Reproducible test entry point/CI and release manifest | Medium | High | Isolated test-source inclusion | Project/build/QA tooling, samples/docs/license packaging |
| Medium-term | Incrementally extract session/commands, resolver/graph, pure geometry, codecs and WPF paint | Large, incremental | High | Immediate fixes and characterization tests | MainWindow/services/models |
| Medium-term | Parent-aware alignment/equal-gap tools, rich validated property edits | Medium–Large | High | Layout writeback and transactions | Editor/bulk commands |
| Medium-term | Fonts/control states/STML and animations where verified | Large | Medium–High | Game evidence, decoder/render tests | Text/control/animation rendering |
| Medium-term | Dependency graph, structural diff and safe cross-file edit/rename | Large | High | Project document sessions and provenance | Reference tools, resolver, persistence |
| Medium-term | Measure/reduce synchronous scans and repeated plans; bounded history/log/cache policy | Medium | Medium | Timing/allocation measurements | Resources, reports, undo, Logger |
| Long-term | Read-only INI/runtime context and viewport profiles | Medium–Large | High | Verified client layout rules | Layout context/import/preview |
| Long-term | 1080p/1440p/4K/ultrawide/small-screen/Steam Deck/multibox previews | Large | High | Verified pure layout/profile policy | Profile model, off-screen diagnostics, preview |
| Long-term | Independent resolution-optimized package variants | Large | High | Profiles, non-destructive transforms, multi-file transactions | Export/package pipeline and variant validation |

## Quick wins

1. Visible pending-text indicator and guarded refresh/discard.
2. Rebuild indexes/caches consistently after undo/redo.
3. Guard editing copied resources; navigate to owning XML.
4. Add path guards to recursive layout/size/file traces.
5. Unique backup names with source-path metadata.
6. Normalize Pieces/Pages cleanup and reject duplicate rename targets.
7. Count distinct elements and label Pieces/Pages-only unused analysis accurately.
8. Reset inferred texture context on document switch/Save As.
9. Separate malformed XML diagnostics from missing includes.
10. Update stale self-test report version and sample packaging instructions.

## First focused development task

K01, ordinary-edit K02, K11 and the identified K08 traversal paths have initial protection. Next improve persistence safety (K06): collision-resistant backups with source metadata, validated temporary writes and atomic replacement, and reliable external-change detection. Use failure-injection/cross-folder fixtures to prove existing files and recovery copies survive errors. Establish the XML preservation contract alongside this work (K05). Complete outstanding manual dialog/focus/theme checks; resolution adaptation remains future work.
