# Known issues and evidence

Audit date: October 24, 2026. Source baseline: `2f2fa59`, version 3.0.4. **Executed** means an isolated model check was run; **source-confirmed** means the code path establishes the defect but desktop reproduction was not completed; **suspected** requires further reproduction. No in-game comparison was performed. See [BASELINE](BASELINE.md) and [QA_TEST_PLAN](QA_TEST_PLAN.md).

Implementation updates below are dated separately; original descriptions/line references are retained as audit evidence. See DEVELOPMENT for the current regression command.

## K01 — Pending XML text can be lost or excluded from Save

**Addressed October 28, 2026 (automated WPF integration checks; desktop click-through remains).** XmlEditBuffer tracks pending text and unsaved title/status; Save/Save As/export apply valid text first, invalid/empty text blocks output and remains editable. Open/reload/recent/backup-open/close/backup-restore share Save/Discard/Cancel protection. Explicit Refresh confirms discard; visual mutations/document undo pause while pending text exists. Automatic refresh/selection/theme changes preserve the buffer. Parse failures keep history, and ordinary apply failures restore the previous model. Source details below describe the pre-fix implementation.

**Priority: immediate; confidence: high; source-confirmed.** MainWindow.xaml.cs:669–713, 733–877, 335–420, 1253. TextChanged updates only line numbers; `_hasUnsavedChanges` covers model mutations. Save/Save As/export serialize `_document`, not editor text. Refresh replaces the editor text. Closing/opening/reloading consult only the model dirty flag. A user can therefore see unsaved text yet receive neither the expected save nor a discard warning.

Reproduce on a copy: load a valid file, open XML Editor, change a Text value without Apply, save, reload/close. Check disk and the absence of a model dirty indicator. Also type text, leave the editor, then perform a visual edit while XML Editor remains visible; MarkDirty may refresh and replace the text. UI reproduction remains outstanding.

Correction: track pending text separately; require Apply/Discard/Cancel at every save/reload/open/close/visual-mutation boundary. Parse into a candidate before committing. Keep the buffer after parse failure and test all exits. This should be the first development task.

## K02 — Undo and ordinary property edits leave stale lookup/cache state

**Addressed for ordinary model mutations October 28.** The window observes changes to the active XDocument and lazily rebuilds item indexes, resolved-image caches and traversal diagnostics before their next use. Structural edits refresh hierarchy/targets; mutation completion refreshes resource reports using live active elements in place of the active file's disk copy. Rename/removal can no longer resurrect that old copy. Undo/redo rebind the observer and reports to the replacement document; decoded bitmap files remain cached independently. Regression coverage exercises ordinary property/layout rename, positive/negative texture caches, trace, duplicate/comment/removal, history and save/reload. This does not unify layout/validation resource resolution (K07), watch external disk edits or fix Save As folder context (K15). Original audit evidence follows.

**Priority: immediate; confidence: high; source-confirmed.** RestoreDocumentFromSnapshot (MainWindow.xaml.cs:7370) replaces `_document` without RebuildElementLookupIndexes; ApplyEditedXmlProperty (5613), ApplyLayout (6499), ordinary duplicate/create/delete paths also do not consistently invalidate indexes. Smart tools do rebuild through AfterSmartBulkXmlChange (5812).

An undo after rename can restore old XML while the lookup still returns elements from the newer document. Editing a texture reference can retain the cached image. Reproduce: change an item/template/animation via ordinary inspector, inspect trace, undo, inspect trace/image and object ownership again. Correction: one mutation/reparse transaction must rebuild versioned derived state and rebind selection. Reset or rebind `_activePageByContainer`; it is never cleared in the audit revision and can retain old documents. Risk: changing invalidation timing can expose event reentrancy, so test undo/redo and selection together.

## K03 — Anchored/layout-controlled movement and sizing do not match writeback

**Priority: immediate; confidence: high; executed model reproduction.** EqXmlInspector.GetAnchorAwareLocation/Size (766–918) prefer anchor offsets. FinishElementDrag (5410), FinishResize (5464), NudgeSelected (6688) and bulk tools write Location/Size instead. Changing Location by (5,5) on a label anchored at (30,40) left computed geometry at (30,40). Layout boxes similarly calculate their own child positions.

Correction: identify the source of each resolved coordinate and modify the controlling anchor/layout field, or disable unsupported manipulations with an explanation. Keep direct XML editing available. Tests must cover opposing anchor directions, negative offsets, mixed parents, and selected parent/child combinations. Bulk align/distribute currently compares local coordinates across different parents and distributes origins rather than equal visible gaps.

## K04 — Rename, deletion, duplication and comments have divergent semantics

**Priority: immediate; confidence: high; partially executed.** EqXmlInspector.SetItemName (1773) updates only Pieces, drops type prefixes, and does not reject name collisions. Executed example: Pieces `Page:Old` became `New`, while Pages stayed `Page:Old`. SmartRename (5860) also updates Pages, but still lacks uniqueness validation and cannot repair other template/animation references or other files.

DuplicateElement (1635) changes only the outer item/ScreenID; executed nested Screen duplication left two `Child` definitions. SmartDuplicateUnique (5906) is separate, does not add a parent reference, and copies nested identifiers unchanged. DeleteSelected (7640) and CommentOutSelected (7871) match raw Pieces strings, missing `Label:Name` and Pages references; deleting a parent does not clean references to descendants. Smart CommentSelectedXml (6083) uses a different path and does not remove references. CommentOutSelected replaces `--` inside serialized content, so restoring cannot preserve those original values. Restoration does not reconstruct removed ownership links.

Correction: one reference-aware command service, typed edges, collision checks, subtree identifier remapping, prefix-preserving updates, reversible ownership changes, and safe comment payload handling. Do not promise “all references” while searching Pieces/Pages only. Reproduce each operation through both its ordinary and smart interface on copied XML.

## K05 — XML preservation is weaker than the setting suggests

**Priority: immediate; confidence: high; executed.** Both disk loaders use `DtdProcessing.Ignore` (EqXmlInspector:19; UiProjectResourceService:166). An executed load/save test dropped DOCTYPE, retained a comment, and changed serialized text. PreserveWhitespace plus DisableFormatting does not preserve quotes, original newlines, encoding/BOM or lexical XML exactly. In the audit revision, RefreshXmlEditor uses XDocument.ToString, which omits the declaration; applying that buffer can lose its encoding declaration too. October 28 candidate parsing and history snapshots now preserve the existing declaration when omitted; disk-loader/lexical preservation remains open.

Correction: define a preservation contract and add byte/structure fixtures for declarations, comments, entity references, namespaces, whitespace, processing instructions, ordering and unknown fields before changing serialization. Preserve DTD metadata without fetching external entities; do not solve preservation by enabling unrestricted external resolution. Whether any specific EQ file requires its DTD at runtime remains unverified.

## K06 — Backups can collide; saving is not atomic

**Priority: immediate; confidence: high; source-confirmed.** CreateBackupForFile (430) uses base filename and timestamps to the second, then overwrite:true. Two UI folders with the same XML basename, or two saves within a second, can overwrite a recovery copy. SaveCurrentFile/As use XDocument.Save directly on the target, allowing a partial/truncated target if writing fails. Export naming has a similar collision risk and skips normal save validation. October 28 adds pending-text checks to exports, but not semantic validation or atomic writes. ConfirmExternalFileChangeBeforeOverwrite (622) ignores equal/older modification times and changes within its one-second tolerance.

Correction: unique backup IDs with source-path metadata; write validated content to a temporary file in the target directory, flush, then replace atomically where supported; compare a stored content hash or equivalent robust identity before overwrite. Keep explicit recovery behavior for failed replacement. Test injected write/backup failures and cross-folder basename collisions.

## K07 — Resource discovery and layout use different worlds

**Priority: immediate; confidence: high; executed synthetic example.** LoadForXmlFile discovers included/default/sibling definitions, and MainWindow.ResolveItemElement (3796) can resolve them as resources. EqXmlInspector.GetVisualElements and ValidateDocument only consult the active document. A Screen referencing an external Label produced one visual (the Screen), one missing-reference validation error, despite the Label existing in the merged resources.

Correction: share a provenance-aware resolver across layout/tree/validation/painting, with active unsaved XML as the highest-priority overlay. Do not copy foreign controls into the active XML just to make them render. A synthetic `EQUI_btmpkd.xml` successfully supplied `WDT_StandardSolid`; real default/custom files with that name were not present in this repository. Therefore the historical WDT problem is not proven fixed or currently reproducible from shipped fixtures.

## K08 — Cycles can exhaust the stack in preview or resource tracing

**Addressed for the identified paths October 28, 2026.** ReferenceTraversal now guards layout expansion (including positioned layout children), size inference, hierarchy construction, texture-file tracing and image resolution. Active-path membership detects cycles independently from emitted-element deduplication; completed shared definitions retain the renderer's existing one-visual-per-definition policy. Valid inferred sizes are memoized per preview. Bounded owner lookup/search helpers also stop deep recursion. Defaults are 128 active elements and 10,000 visits; warnings include a chain/reason and identify a partial preview/resource inspection. Fifty diagnostic rows are retained for display, avoiding warning floods.

The Windows runner now includes 17 isolated traversal cases with 30-second subprocess timeouts, plus the previous 18 scenarios: all 35 pass. Cases cover self/indirect/size/tab/tile/linear cycles, deep acyclic chains, work exhaustion, shared definitions and a 30-layer shared graph, file/image chains, fallback/cache recovery, bundled sample counts, and actual hidden-window load/Validation/notice behavior. Traversal does not rewrite XML. Size/image results affected by a traversal cut are not cached as authoritative reusable results. Other recursive algorithms, image allocation limits and actual game fidelity remain separate concerns. Original audit evidence follows.

**Priority: immediate; confidence: high for missing guards; failure not intentionally executed.** GetVisualElements.AddResolved/AddResolvedAt (329–625) use `seen.Add` to suppress emitted rows, but continue recursing through references after an element was already seen. GetPreviewSize (650) recursively infers sizes without a path guard. FindResolvedTextureFile (3892) also recursively follows references without a seen set. A Screen A→B→A Pieces chain or cyclic texture/template references can recurse indefinitely. Stack exhaustion may terminate the process rather than reach an ordinary error dialog.

Correction: use a per-traversal-path cycle guard, depth/work budgets and a diagnostic chain. Keep this distinct from a global “already drawn” set; legitimate repeated instances need separate treatment. Includes, tree traversal and TryResolveTextureImage already have guards, but those do not protect these paths. Run crash regression fixtures in a separate process with timeout.

## K09 — “Resolved template” does not establish correct frame rendering

**Priority: immediate rendering; confidence: high; source-confirmed.** MainWindow.BuildNineSliceRenderPlan/CreateNineSliceFrameChrome (1877–1954) store center/edge/title brushes and a width-derived border thickness. They do not resolve/draw nine separate corner/edge parts. TryCreateRealTextureBrush stretches a resolved bitmap across the element. Page/TabBox backgrounds are forced to flat dark colors. Template existence can yield “Resolved XML template” even when drawable parts were not assembled.

Correction: explicit part source rectangles, native corner dimensions, edge thickness, destination rectangles and stretch/tile policy, with expected-geometry fixtures. First establish the actual default/custom frame definitions and screenshot evidence. Do not assume one universal nine-slice rule for every template. No real Map Window pair or in-game images exists in the checkout; the reported custom/default discrepancy remains unverified.

## K10 — Visibility, layering, clipping and alpha are approximations

**Priority: immediate rendering; confidence: high; executed visibility check, other paths source-confirmed.** `Visible=false` did not suppress a model visual. IsHiddenContainer (1009) instead uses “hidden” in a name or zero/zero size. Opacity has a minimum of 0.1; Style_Transparent applies 0.62. The preview is a flat Canvas: clipping the parent Border does not clip separately added child Borders. GetPreviewZIndex (1754) adds type/size/depth boosts; this is not established EQ draw ordering. MakeOpaqueForContainerBackground (4467) forces alpha to 255 when average alpha is below 245.

Correction: model explicit visibility and clip regions; separate editor selection hit-testing from game paint order. Preserve original alpha unless a verified resource rule says otherwise. In-game expectations need evidence before broad behavior changes.

## K11 — Resource copies can be selected for editing without a save destination

**Addressed October 28 through read-only inspection and owning-file navigation.** Foreign/copied and detached elements cannot pass the shared snapshot/mutation guard. Selected elements and explicit operation targets (including Pieces rows, create/duplicate containers and restored comments) must belong to the active document. Foreign property/layout fields are read-only with a source notice; the inspector's Open source XML to edit button uses the existing Save/Discard/Cancel boundary before loading the owner. Reports retain original element identity/provenance and overlay live active definitions. Automated hidden-window checks verify blocked property/layout/bulk/nudge/create/delete/comment/duplicate commands leave XML, history and dirty state unchanged, mixed/foreign/detached targets are rejected, and opening a clean source enables editing. Visible dialog clicks and both-theme presentation remain manual checks. Original audit evidence follows.

**Priority: immediate integrity; confidence: high; source-confirmed.** All Resources/Resource Diagnostics double-click handlers (8644, 9304) route their XElement to SelectSingleElement, while rows may come from `_resourceDocument`. The ordinary inspector can mutate that copied element and MarkDirty; Save still writes only `_document`. Undo also snapshots only `_document`.

Correction: make resource-copy inspection read-only or explicitly open the owning file through the document session. Guard mutation commands by document ownership. Reproduce by selecting a resource from another XML in All Resources, editing a property, saving and reloading its owning source. Do not infer success from the dirty indicator.

## K12 — Validation and diagnostics miss errors and generate misleading findings

**Priority: short-term; confidence: high; partially executed.** ValidateDocument (1381) checks direct Pieces only on Screen; an executed Page with a missing Pieces target produced zero Errors. No schema/client validation, general cycle check, or complete reference-type coverage exists. DrawTemplate “not found in this XML” messages ignore merged resources. GetTextureTemplateRows uses a different lookup from preview. SmartFindUnused counts only Pieces/Pages. SmartFindDuplicateItems (6027) and resource diagnostics can count matching item and ScreenID on the same element twice.

Correction: structured diagnostic codes and typed reference graph with provenance, expected override handling and unique element counts. Distinguish missing file, unreadable file, malformed XML, ambiguous definition, unresolved chain, unsupported renderer and absent resource. LoadRecursive currently reports parse errors as missing includes and loses the exception reason.

## K13 — Theme regressions have an architectural cause

**Priority: short-term; confidence: high for implementation; visual combinations unverified.** Window-level system brushes and implicit styles coexist with runtime recursive property assignment (MainWindow.xaml.cs:7041–7295), menu-role styles and deliberate light tree/Associations table exceptions. Popup menus are outside the ordinary visual tree; inactive tab content and generated DataGrid headers may appear after traversal. Runtime local values override style setters. Recoloring every Border/TextBlock ignores its semantic role. A theme toggle rebuilds the XML FlowDocument only when no text is pending after the October 28 fix.

Correction: semantic color resources, scoped role-specific styles and DynamicResource references. Retain separate top menu/popup policies if desired, but encode them in one place. Test generated headers, selected/inactive tree rows, disabled/hover states, late-created rows, context menus and repeated light/dark toggles. Do not claim current dropdown/table regressions were reproduced in this audit.

## K14 — Text editor keyboard routing can invoke visual commands

**Mitigated October 28; manual command-routing verification still required.** The preview-key handler now respects TextBoxBase (including RichTextBox); visual keyboard bindings decline text focus. Pending-buffer theme changes retain the existing FlowDocument in integration checks; native keyboard undo remains a manual check. Actual keyboard input routing across every WPF surface has not been manually inspected.

**Priority: immediate verification; confidence: medium; suspected interaction defect in audit revision.** MainWindow_KeyDown (6709) protects TextBox focus, not RichTextBox; window preview handling receives handled events and handles arrows/Delete against selected XML. Global Undo/Redo/SelectAll/Delete bindings coexist with native RichTextBox commands. Reproduce on a disposable file: select a preview element, focus XML Editor, use arrows/Delete/Ctrl+Z/Ctrl+A, and check both buffer and XML model. Correction: define focus scopes and route native text editing independently; verify actual WPF command precedence before changing shortcuts.

## K15 — File/folder context and installation lifecycle are fragile

**Priority: short-term; confidence: high; source-confirmed.** `_textureRootFolder` is initialized only when blank during load, so a prior file's inferred folder can persist and win texture precedence in another UI. Save As changes the current path without rebuilding resource folders/source context. AppPaths requires writable executable location; clean_restore_build deletes bin/obj, potentially including runtime backups/settings/exports. LoadFile commits state before all UI/resource work succeeds. Logging failures are silent; logs and history are unbounded.

Correction: distinguish an explicit art-folder override from inferred per-document context; reload resolution after Save As; transactional loads; portable-mode or per-user storage policy; backup retention/log rotation and bounded undo. Measure synchronous folder scans and per-element repeated plan/report work before prioritizing performance fixes.
