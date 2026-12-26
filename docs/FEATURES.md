# Feature inventory

Reviewed `2f2fa59`, October 24, 2026. Implemented means a traced implementation exists, not exhaustive desktop testing. Partial means known gaps. See [BASELINE](BASELINE.md) for executed checks and [KNOWN_ISSUES](KNOWN_ISSUES.md) for defects.

October 28 update: pending text protection is implemented with visible state, save-time Apply, guarded refresh/navigation and paused visual mutations. Invalid input preserves text/model/history/disk; Apply preserves an omitted original declaration. Undo/redo rebuild indexes, and pending-text theme changes retain the existing FlowDocument. A repository Windows/STA regression runner now exists in Tests. Other limitations in the audit table remain unless explicitly updated below.

The next October 28 update guards cycles/deep chains in layout, size inference, hierarchy and texture image/file tracing. Legitimate shared references retain existing emission behavior; shared-size inference is memoized. Caps intentionally allow partial inspection of unusually large inputs. The subsequent update invalidates derived lookup/image state on ordinary active XML changes, overlays live active definitions in resource reports, and makes foreign inspection read-only with owning-file navigation. The suite now has 44 scenarios. Rendering fidelity, reference-mutation semantics, cross-file layout/validation and Save As context limitations remain.

| Feature | Main implementation | Status | Limitations | Recommended improvement |
| --- | --- | --- | --- | --- |
| Startup/settings/logging | App; AppPaths; SettingsService; Logger | Implemented, startup inspected | Writable EXE folder; few preferences; silent log failure | Storage policy and actionable errors |
| XML open/reload | MainWindow.LoadFile; EqXmlInspector.LoadDocument | Implemented, five model fixtures checked | DTD discarded; partial state on late failure | Transactional loading/preservation |
| XML editor/highlighting/line numbers | RefreshXmlEditor; SetXmlEditorText; BuildHighlightedXmlDocument; XAML | Partial | Ordinary refresh plain Run; highlighting through theme path; regex and fixed line-height navigation | Consistent editor refresh/highlighting |
| Direct edit/Apply/synchronization | XmlEditBuffer; TryApplyPendingXmlEdits; dirty/navigation/mutation guards | Pending-text protection implemented, integration tested | Full document/session unification remains future work | Retain regression coverage and complete desktop dialog/focus checks |
| XML navigation/selection | BuildTree; SelectSingleElement; FocusXmlEditorIfOpen | Implemented path, interaction unverified | Visible hierarchy rather than all tags; regex/line fallback | Durable selection/ranges/focus |
| Save/Save As/export/compare | MainWindow persistence methods | Partial; serializer probe executed | Non-atomic, backup collisions, lexical changes; compare only first difference | Safe save and robust conflict detection |
| Undo/redo | SaveUndoSnapshot; RestoreDocumentFromSnapshot | Partial; pending-buffer/history integration tested | Unbounded strings; broader edit invalidation still separate | Snapshots now retain declaration and rebuild restored indexes |
| Validation | EqXmlInspector.ValidateDocument | Partial, six internal tests pass | Local Screen Pieces checks; no schema/general graph | Typed diagnostics/shared resolver |
| Default/custom/include discovery | UiProjectResourceService | Implemented for synthetic tested cases | Top-level EQUI*.xml; parse errors called missing | Provenance/structured errors |
| Textures/TGA/DDS | BuildTextureFileIndex; LoadTextureImage; custom decoders | Partial, source reviewed | Name/stem collisions, format limits, partial corrupt payloads | Decoder isolation and known-pixel tests |
| Templates/resource trace/XML | ResolveItemElement; BuildTemplatePartRows; trace handlers | Partial | Limited inheritance/depth; external resources remain disk snapshots; local layout/validation use separate resolvers | Shared resolver; read-only source inspection and owning-file navigation implemented |
| Screens/Pieces/nesting | GetVisualElements; BuildTree; ReferenceTraversal | Partial; bounded cycles/shared-graph/sample-count regressions pass | External controls omitted; instances deduplicated; large/deep inputs can be truncated with warnings | Instance-aware graph and remaining fidelity work |
| Pages/tabs | active-page map; CreateTabStripPreview | Partial | Synthetic colors/widths; physical/referenced paths differ; TabbedBox mismatch | Verified tab geometry/state lifecycle |
| Anchors/tile/linear layout | EqXmlInspector layout helpers | Partial, anchored move gap reproduced | Clamps/heuristics; writeback changes raw fields | Constraint provenance/edit translation |
| Window/frame chrome | NineSliceRenderPlan; CreateNineSliceFrameChrome | Partial | No nine separate parts; generic borders/stretch/flat backgrounds | Native part geometry and fixtures |
| Buttons/gauges/slots/decals | render plans and preview builders | Partial | Static state/percent, heuristics/fallbacks; possible repeated crop | Crop once, native sizes, fidelity tests |
| Text/fonts/STML | CreateTextPreview; GetPreviewFontSize | Partial | Guessed WPF sizes; STML plain text; EQType runtime absent | Verified font/control rules |
| Selection/drag/resize/snap/lock/hide | preview mouse/selection handlers | Implemented paths, interaction unverified | Anchors/mixed parents; uneven lock policy | Context-aware command semantics |
| Zoom/fit/pan/three modes | PreviewScale; fit/zoom/pan handlers | Implemented paths, interaction unverified | Preview mode is not fidelity verification | Desktop smoke coverage |
| Inspector/property editing | ApplyLayout; ApplyEditedXmlProperty | Partial | Duplicate input paths and cache invalidation | Shared validated mutations |
| Rename/references | SetItemName; SmartRename | Partial, Pages miss reproduced | Different coverage; no collisions/full template/cross-file rename | Typed reference-aware commands |
| Create/duplicate/delete/comments | inspector helpers; ordinary/smart handlers | Partial | Leaf tests pass; nested IDs/reference cleanup diverge | Unified reversible operations |
| Find usages/unused/duplicates | SmartFind*; associations; Pieces Manager | Partial | Local Pieces/Pages; duplicate false positives; unused advisory | Full typed usage graph |
| Multi-edit/alignment/distribution | Bulk* handlers | Implemented paths, unverified interactions | Raw local coordinates; origins rather than equal gaps | Parent-aware tools |
| Diagnostics/reports/layers | BuildResourceDiagnosticRows; render descriptors; GetLayerRows | Partial | Different resolvers/status strings; repeated plans | Shared structured results |
| Dark mode | ApplyUiTheme; menu/tree/grid overrides | Partial, source reviewed only | Visual-tree repaint; light exceptions; lazy/popups | Semantic resources and visual matrix |
| Build/package | csproj; batch helper | Debug and Release publish verified | No installer/CI/pin; samples not copied | Reproducible release manifest |
| Full project editing/dependency graph | Resource loader/report foundation | Planned beyond partial inspection | No multi-document sessions/transactions | Session/resolver foundations |
| Resolution profiles/variant export | Bulk scale is related existing operation | Planned | No viewport/profile/off-screen/export system | Verified layout → profiles → independent variants |

## Interface organization

The startup screen has a left searchable hierarchy, center preview, right inspector and expandable utility drawer. Inspector tabs: Editor, XML Props, Pieces Manager, Pieces / References, Layout Tools, Resources / Templates, Diagnostics, XML Editor. Resources contains Resource XML, Template Parts, All Resources, Phase 2 QA, Preview Render Report and Diagnostics. Utility tabs: Selection, Recent Files, Backups, Commented Out, Associations, Layers, Validation.

Active UI folder/XML identification is visible in the preview header; older copies remain collapsed. File/mode controls are above the canvas and selection/snap/lock controls float over its bottom. Prior intentions to move controls near the preview and clarify active files are largely implemented. Page/container focus and associated-content actions exist. Remaining workflow work is to reconcile repeated reference/diagnostic actions and clearly indicate preview-only versus working XML versus disk changes. Dark/narrow layouts and complex pages still need screenshots/testing.
