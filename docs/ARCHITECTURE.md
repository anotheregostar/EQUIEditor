# Architecture and source guide

Reviewed October 24, 2026 against `2f2fa59`. This is the current implementation, not a proposed rewrite. See [BASELINE](BASELINE.md) for verification limits and [KNOWN_ISSUES](KNOWN_ISSUES.md) for evidence and reproduction recipes.

October 28 implementation update: `XmlEditBuffer` now tracks unapplied text, preserves the original declaration when applying a declaration-less buffer, and parses candidates without external entity resolution. Save/Save As/export apply valid pending XML and stop on parse failure; open/reload/close/backup restore use Save/Discard/Cancel. Explicit Refresh confirms discard. All snapshot-based document mutations pause during pending text; text focus keeps native editing shortcuts. Load/Apply/undo/redo clear active-page identities. The source maps below describe the original audit revision; method names are stable, line numbers have moved.

The next October 28 step adds ReferenceTraversal: path leases released on unwind distinguish cycles from shared definitions, with 128-element active-depth and 10,000-visit defaults. EqXmlInspector.GetVisualElements optionally collects traversal ValidationIssue rows, shares a per-preview size-inference context/cache, and avoids expanding already emitted definitions again. The hierarchy and texture-image/file paths share guard rules. MainWindow merges stage-specific issues into Validation, save warnings and render warnings, and displays an incomplete-inspection notice. Layout issues refresh per preview, hierarchy issues per tree rebuild, and texture issues with the resource indexes/caches.

The subsequent cache/ownership step observes the active XDocument.Changed event: its handler only marks derived state invalid, avoiding refresh during a partially completed mutation. EnsureDerivedStateCurrent rebuilds item indexes/resolved-image caches before lookup, rendering, validation and reports. MarkDirty refreshes reports and any invalid hierarchy/targets after the command finishes. Replacement detaches the previous observer. GetCurrentResourceElements combines live active nodes with external resource nodes, excluding the merged disk copy of the active context file. The enumerable report overload preserves source identities. Decoded bitmap files remain cached separately; external file watching and Save As context rebuilding are still outstanding. SaveUndoSnapshot checks selected-node and operation-target ownership before recording history; foreign inspection is read-only and OpenResourceSource_Click navigates through the ordinary unsaved-change guard.

## Stack and repository

One SDK-style C# application project, `EQUILayoutStudio.csproj`, produces a Windows GUI executable named EQUIEditor. It targets .NET 8 for Windows, enables WPF and Windows Forms, nullable checking, and disables implicit imports. `Tests/EQUIEditor.RegressionTests.csproj` is a package-free console regression runner with a ProjectReference to the app; main compilation explicitly excludes Tests C# sources. No solution, CI workflow, installer, publish profile, global SDK pin, or explicit PackageReference exists. WPF/framework assemblies supply XML, JSON, graphics, controls, and dialogs. `System.Drawing.Color` bridges RGB dialogs. The license is GPL v3 text; packaging/distribution should retain it.

`App.xaml` has no StartupUri or shared application resources. `App.OnStartup` creates folders, registers exception handlers, constructs MainWindow, and shows it. Unhandled dispatcher exceptions are reported and the application exits. Runtime storage is portable: settings, logs, backups, and exports live beside the executable, not in the user's application-data folder.

## Data flow

```mermaid
flowchart TD
  Disk[Active XML on disk] --> Inspector[EqXmlInspector.LoadDocument]
  Inspector --> Doc[Active XDocument]
  Files[Default, includes, sibling XML] --> Loader[UiProjectResourceService]
  Loader --> Resources[Merged resource copies with path metadata]
  Doc --> Tree[Tree, selection, property panels]
  Doc --> Layout[EqXmlInspector.GetVisualElements]
  Layout --> Geometry[EqVisualElement geometry]
  Resources --> Lookup[MainWindow resource indexes]
  Doc --> Lookup
  Images[Texture files] --> Decode[Texture index and bitmap decoders]
  Lookup --> Plans[MainWindow render plans]
  Decode --> Plans
  Geometry --> Plans
  Plans --> Canvas[WPF Canvas preview]
  Canvas --> Commands[Drag, resize and editor commands]
  Commands --> Doc
  Doc --> Text[RichTextBox XML text]
  Text -->|explicit Apply| Doc
  Doc -->|Save plus backup| Disk
```

The diagram's text-to-document arrow runs through explicit Apply or a save operation. Typing marks a separate pending-buffer flag and the title's unsaved marker without modifying the applied model. Refresh and navigation protect that buffer. Merged resources remain disk snapshots, but lookups/reports exclude the active-file snapshot and use live active elements. Other resource files require opening their owner to edit. There is no project-wide document/session abstraction; local layout/validation still use their own resolution rules.

## State and identity

MainWindow holds `_document`, `_resourceDocument`, `_selectedElement`, `_activeScreen`, `_currentPreviewRoot`, selection/locked/hidden sets, active page state, texture folder lists, bitmap caches, indexes, and string undo/redo stacks (MainWindow.xaml.cs:30–96). Many collections use `XElement` object identity. Reparsing constructs different objects, so all dependent collections must be invalidated or rebound. Ordinary XML properties are live element mutations; derived `EqVisualElement` instances are snapshots recreated on render.

`_localItemElementIndex` wins over `_resourceItemElementIndex`. Local indexed duplicates choose the first encountered element; merged resources replace prior values. The visible tree independently chooses the last duplicate. Layout/validation build their own local item dictionaries, usually choosing the first. These differences can make two tools resolve the same name differently.

## Significant source files

| File / classes | Responsibilities and principal entry points | Dependencies, affected features, modification risks |
| --- | --- | --- |
| App.xaml / App.xaml.cs (`App`) | Startup/exit, dispatcher and domain exceptions, startup-error text | MainWindow, AppPaths, Logger. Startup failure can prevent any editor access; error-file write beside executable can itself fail. |
| MainWindow.xaml (`MainWindow`) | Three work areas, utility drawer, commands/events, styles and controls | Code-behind relies on named controls and event bindings. Hidden compatibility controls remain active state holders. Removing them can break initialization or handlers. |
| MainWindow.xaml.cs (`MainWindow`, `RelayCommand`) | All interaction orchestration plus most rendering, persistence, image decoding and theme logic | Highly coupled to WPF controls and all services/models. Changes can affect editing, selection, diagnostics, rendering, and save safety together. See subsystem map below. |
| Services/EqXmlInspector.cs (`EqXmlInspector`) | LoadDocument/CreateInfo/GetProperties; mutations; GetVisualElements; ValidateDocument; ownership; create/duplicate/reference helpers | Depends on LINQ to XML and Models. Geometry and validation are local-document-only. Rule changes affect tree/property panels, preview, QA, and serialized XML. Includes older uncalled helpers `GetRenderableElements` and `GetAbsoluteLocationRelativeToRoot`; verify call sites before removal. |
| Services/UiProjectResourceService.cs (`UiProjectResourceService`, `UiProjectResourceLoadResult`) | LoadForXmlFile; default folder discovery; recursive includes; sibling scans | Returns copied definitions in ResourceFile wrappers, loaded/missing files and search folders. Precedence/order, parsing failures and provenance affect all resources. Includes are cycle-guarded by canonical path. |
| Services/SettingsService.cs (`AppSettings`, `SettingsService`) | JSON last file, recent files, expand-tree preference, preserve-formatting flag | AppPaths/Logger. Dark mode, explicit texture folder and window layout are not persisted. Corrupt JSON falls back to defaults; save errors are logged, not shown. ExpandTreeOnLoad is not consumed by the tree-building path. |
| Services/AppPaths.cs (`AppPaths`) | Executable-relative root/settings/logs/backups/exports; EnsureFoldersExist | All persistence and startup. A read-only installation folder is incompatible with current portable storage design. |
| Services/Logger.cs (`Logger`) | Locked append to logs/editor.log, errors with exception details | All services. Failures are swallowed deliberately; no rotation or size cap. |
| Services/QaSelfTestService.cs | Six RunAll checks; report/sample generation | EqXmlInspector and AppPaths. Checks geometry, not pixels. UI runner writes/overwrites two QA samples beside executable. Report header still says v0.16. |
| EQUILayoutStudio.csproj | Framework, desktop flags, version/icon metadata | Builds entire app. Metadata/version strings also occur in XAML/code/log report text. No sample copy-to-output configuration. |
| clean_restore_build.bat | Removes bin/obj, restores, Debug build, pauses | Destructive to generated build outputs and any runtime data stored there; no stop-on-error between commands. Prefer explicit commands during development. |

## MainWindow subsystem map

Line numbers refer to the reviewed revision; method names remain the more durable guide.

| Region / methods | Interaction and change hazards |
| --- | --- |
| 98–714: constructor, OpenXml, LoadFile, LoadUiProjectResources, SaveCurrentFile/As, backup/export/compare/dirty guards | Document transaction boundary is spread across methods. Failed late load can leave partially updated state; Save As changes path without reloading resource context. Backups are filename plus second-resolution time. |
| 726–1210: ApplyXmlEditor, RefreshXmlEditor, highlighting, line navigation | Separate RichTextBox document; Apply reparses everything. Refresh uses a plain Run, while theme changes call the highlighter. Parse success followed by UI failure is not rolled back. Regex-based selected-element lookup is best effort. |
| 1261–1654: BuildTree, CreateVisibleHierarchyTreeItem, SelectSingleElement, ShowElementDetails | Tree represents visible/reference hierarchy rather than every XML tag. Path guard protects tree cycles. Selection triggers resource traces and preview work. Multiple references to one element share one map entry. |
| 1655–2398: RenderPreview, CreatePreviewBox, window/layout/tab rendering | Flattens geometry to sibling Canvas children. Per-control clipping is not parent clipping. Artificial z-order favors depth, small controls, and types. Generic frame geometry is duplicated with inspector offsets. |
| 2490–3605: button/gauge/slot/static-animation rendering, plans, decals, warnings | Resolves art then constructs WPF visuals; many fallback dimensions, tints, icons and generic appearances. Warning/report generation can rebuild plans repeatedly. |
| 3620–4414: TryResolveTextureImage, item indexes, bitmap lookup, TGA/DDS decoders | Texture recursion has a seen set; FindResolvedTextureFile does not. Caches include failures. Index is keyed by filename/stem, loses relative-path distinctions. Rebuilding selection/model without clearing caches can resolve stale elements/images. |
| 4431–5011: backgrounds, template/color/font helpers, grid | Forces some container alpha opaque; seeded fallback colors; numeric Font maps to guessed WPF sizes. Avoid mistaking appearance approximations for game rules. |
| 5012–5594: hit testing, active tabs, drag/resize, rectangle selection, pan | Drag visually moves boxes before committing Location deltas. Resize writes Size. Neither commits anchor changes or parent-layout rules. Parent and child selection can compound edits. |
| 5596–6659: property editing, smart rename/reference/duplicate/comment tools, bulk operations, ApplyLayout | Multiple implementations with different cleanup/invalidation/locking rules. Bulk align/distribute operate on raw local coordinates, so mixed parents are unsafe to assume comparable. |
| 6660–6964: keyboard, zoom, fit | Preview key handler protects TextBox but not RichTextBox; global shortcuts may compete with text editing. Zoom/fit use padded Canvas coordinates. |
| 6966–7297: ApplyUiTheme and helpers | Recursive visual-tree repaint plus local/menu overrides; lazy content and popup trees require independent styles. Theme switch replaces XML editor FlowDocument. |
| 7336–8188: snapshots, duplicate/create/delete, locking/hiding, comments/restoration, layers | Undo reparses but omits rebuilding resource indexes. Delete/comment cleanup does not normalize prefixed Pieces or clean Pages. Restoring comments does not restore removed ownership links. |
| 8189–9399: trace formatting, reports, template-part expansion, diagnostics, QA, validation | Merged resource copies and active document produce different perspectives. Template inspection limits depth to 4 and rows to 500; this is not general inheritance resolution. Some duplicate counts count one element twice via item/ScreenID. |
| 9400–10131: associations, Pieces Manager, preview targets, containers, file utilities | Separate ownership and lookup implementations. Target list admits TabbedBox, but visual-type list does not. Resource diagnostics can select copied resource elements without a matching persistence route. |
| 10133 onward: RelayCommand | Minimal ICommand adapter used for keyboard bindings; test focus-sensitive command routing when changing bindings. |

## Model files

All model files were inspected. They are mostly mutable table-row carriers or immutable/init-only render snapshots, not business services or a binding-based view-model layer.

| Files | Purpose / consumers / risk |
| --- | --- |
| EqXmlNodeInfo.cs, EqVisualElement.cs | XML identity/tree labels and resolved geometry; inspector, tree, preview. Required element identities must belong to the intended document. |
| ElementRenderDescriptor.cs, RenderWarning.cs, RenderTexturePart.cs | Bounds/provenance/warnings and resolved bitmap parts; tooltips, render reports and render plans. Include WPF types, so not framework-neutral. |
| NineSliceRenderPlan.cs, ButtonRenderPlan.cs, GaugeRenderPlan.cs, InvSlotRenderPlan.cs, TabPageRenderState.cs | Renderer inputs and warnings. NineSliceRenderPlan has brushes/border thickness, no nine independent part rectangles. Changing shapes requires updating builders, renderers and report logic together. |
| PropertyRow.cs, SelectionRow.cs, PiecesReference.cs, AssociationRow.cs | Property editing, selection, membership and owner tables. XElement references can become detached after parse/undo. PropertyRow lacks change notification; grid commits are handled explicitly. |
| TextureTemplateRow.cs, TemplatePartRow.cs, ResourceDiagnosticRow.cs, PreviewRenderReportRow.cs, Phase2QaSummaryRow.cs | Resource/report table snapshots. Status strings are interpreted by substring checks; changing wording can change filters/counts. |
| SmartToolResultRow.cs, CommentedElementRow.cs, LayerRow.cs | Navigation results, restorable comment handles, layer geometry. A row may refer to copied resources or old document objects. |
| RecentFileRow.cs, BackupFileRow.cs | File-list display and absolute targets; persistence commands depend on FullPath, not displayed name. |

## Workflows traced

| Workflow | Actual code path / data movement | Important failure boundary |
| --- | --- | --- |
| Launch/settings | App.OnStartup → EnsureFoldersExist → MainWindow ctor → SettingsService.Load | Folder creation can fail before UI. LastOpenedFile is a status hint, not automatic reopen. |
| Choose custom UI folder | Open XML establishes sibling/default search context; OpenTextureFolder selects an additional art folder | No full project-open workflow. Choosing Textures does not load XML definitions from an unrelated selected folder. |
| Load XML | OpenXml/RefreshCurrentFile → LoadFile → EqXmlInspector.LoadDocument | Disk reader ignores DTD. Later UI failure does not restore old state as a transaction. |
| Discover resources | LoadUiProjectResources → LoadForXmlFile → defaults, recursive includes, EQUI*.xml scans | Defaults then custom; same canonical file visited once. Parse failures share the missing-include channel. |
| Build tree | BuildTree → local lookup → visible roots/associated children | Separate from raw XML structure; last-duplicate policy differs from layout. |
| Select element/page | tree/box/report double-click → SelectSingleElement → details, active-page sync, RenderPreview | Some report rows point into resource copies; owner/selection identity is not centralized. |
| Preview | GetVisualElements → flattened geometry → CreatePreviewBox → type-specific plans → Canvas | Local layout graph cannot expand cross-file control references. Renderer may resolve art that layout cannot resolve as controls. |
| Move/resize | mouse move changes Border geometry → FinishElementDrag/FinishResize → snapshot → inspector mutation → render/dirty | Writes raw Location/Size even for anchored/layout-driven elements. |
| Inspector edit | ApplyLayout or ApplyEditedXmlProperty → inspector setters → panels/render | Ordinary edit paths omit index/cache rebuild; smart tools use AfterSmartBulkXmlChange and do rebuild. |
| Direct XML edit | RichTextBox text → explicit ApplyXmlEditor → XDocument.Parse → new model/tree/render | Typing only updates line numbers; saving before Apply loses intent. Reparse creates new identities. |
| Validation | RefreshValidationPanel / save guard → ValidateDocument | Local checks, not schema/client validation; Screen-only Pieces existence checks. Save can proceed after warning confirmation. |
| Save/reload | backup → XDocument.Save → dirty false; reload → LoadFile | Non-atomic save, no raw-text integration, timestamp-only external-change guard. Export bypasses normal save validation. |
| Build/package | SDK restore/build; optional publish; batch clean helper | No installer/release automation or sample-copy rules; runtime folders reside inside deployment/build output. |

## Incremental architectural direction

Start with a document session that owns applied XML, pending text, revision, history, current path, and save decisions. Then route mutations through one transaction/refresh boundary. Introduce a provenance-aware resource resolver and reference graph consumed by tree, diagnostics and rendering. Extract pure layout/frame geometry calculations before moving WPF painting or image decoders. Migrate theme colors to semantic DynamicResource dictionaries per control role. Preserve current UI while each boundary is extracted and characterized by tests.

The largest risks in extraction are hidden event ordering, object-identity collections, and rendering changes caused by altered lookup precedence. Move one subsystem at a time with explicit before/after fixtures. Performance work should measure folder scanning, repeated render-plan building, grid creation and whole-document snapshots before adding complexity. No async cancellation, bounded history, file watching, or cache revision scheme currently exists.
