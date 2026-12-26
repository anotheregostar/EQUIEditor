# EQUI Editor QA and regression plan

December 25, 2026: the integrated 3.0.40 baseline passed 49/49 scenarios, including five additional rendering/version/layout-control cases. See [reconciliation record](RECONCILIATION-2026-12-25.md) for exact scope. Historic test counts below describe earlier checkpoints.

Updated October 24, 2026 for reviewed 3.0.4 source at `2f2fa59`. The original v0.16 self-tests remain. [BASELINE.md](BASELINE.md) records six passing self-tests, five sample geometry checks, defect probes, Debug build, Release publish and startup-only desktop inspection. The full matrix below has not been executed.

October 28: `dotnet run --project Tests/EQUIEditor.RegressionTests.csproj` runs the repository package-free Windows/STA regression scenarios, including the six legacy checks. It tests actual private WPF handlers in hidden windows on disposable fixture files. Pending buffers, save/export, invalid input/history, mutation blocking, theme buffer/FlowDocument preservation, rollback and navigation choice logic are covered. Manual dialog/keyboard/drag interaction and in-game checks below remain required.

The suite now has 44 scenarios: the initial 18, 17 subprocess-isolated traversal cases with 30-second timeouts, and nine cache/ownership cases. Traversal checks distinguish cycle/depth/work reasons, retain valid siblings, handle shared paths/graphs and deep chains, recover texture fallbacks, preserve bundled visual counts, and check hidden-window warnings. Cache/ownership checks exercise ordinary property/layout rename, texture pixel and negative-cache changes, trace, duplicate/comment/removal, undo/redo, save/reload, live report identities, cycle repair, blocked foreign/mixed/detached targets and stale Pieces/comment rows, owner-file navigation and observer detachment. Native visible keyboard/dialog interactions, create/delete confirmations, both-theme presentation and in-game comparisons remain unverified.

## Automated self-test

In the app, run:

```text
Tools > Run QA Self-Test
```

The self-test writes a timestamped report to:

```text
logs/qa_self_test_YYYYMMDD_HHMMSS.txt
```

It currently checks:

- local settings/logs/backups/exports folders can be created and written to
- valid sample XML parses and can produce previewable visual elements
- broken sample XML triggers expected validation findings
- element creation adds `Location`, `Size`, and a matching `Pieces` entry
- duplicate element creates unique `item` names and a matching `Pieces` entry
- location/size setters round-trip expected numeric values

## QA sample files

The repository includes these samples; the project does not automatically copy them to build/publish output:

```text
SampleUI/EQUI_QA_Valid.xml
SampleUI/EQUI_QA_Broken.xml
```

You can also write them from the app:

```text
Tools > Write QA Sample Files
```

## Manual tests still required

The automated tests do not replace WPF interaction testing. Please test these locally in Visual Studio:

1. Build and run in Debug.
2. Open `SampleUI/EQUI_QA_Valid.xml`.
3. Confirm the main screen appears automatically.
4. Select, drag, resize, nudge, duplicate, comment, restore, delete, undo, and redo elements.
5. Run validation against `SampleUI/EQUI_QA_Broken.xml`.
6. Confirm mouse-wheel zoom centers on the mouse position.
7. Confirm right-click panning works and does not interfere with the context menu.
8. Confirm Screen and Page elements do not block child element selection.
9. Save a copy, reload it, and confirm the XML remains valid.
10. Test at least one real EQ UI file in a copied UI folder before editing anything used by the game.

## Real-file smoke test list

Recommended files:

```text
EQUI_PetInfoWindow.xml
EQUI_SelectorWnd.xml
EQUI_MapViewWnd.xml
EQUI_PlayerWindow.xml
EQUI_TargetWindow.xml
EQUI_ActionsWindow.xml
EQUI_Inventory.xml
```

## Required regression fixtures

Use the existing console regression project for package-free tests, or add a proper test adapter before treating dotnet test as coverage. Keep fixtures disposable and independent of personal game files. Characterize defects, then assert corrected behavior with each fix.

| Area | Inputs and acceptance checks |
| --- | --- |
| Pending buffer | Text-only edits → Save/Save As/export/reload/open/close/visual mutation; explicit Apply/Discard/Cancel; parse failure retains buffer and last good model/disk. |
| Undo/model identity | Rename/template change/delete → undo/redo; lookups/selection belong to current document; stale images invalidated. |
| Preservation | Unchanged/single-property saves: declaration, encoding/BOM, DOCTYPE metadata without fetching external entities, comments, CDATA, entities, namespaces, newlines, indentation, ordering, unknown fields. Compare bytes where promised. |
| Reference mutations | Prefixed/plain Pieces/Pages, template/animation edges, collision rejection, nested duplicate identifiers, descendant delete cleanup, reversible comment/restore. Exercise ordinary and smart entry points. |
| Resolution | Default/custom precedence, active unsaved overlay, EQUI_btmpkd/WDT synthetic fixture, extensionless/cyclic includes, missing versus malformed XML, duplicate types/keys, external visual controls, relative texture paths and stem collisions. |
| Cycle safety | A→A, A→B→A, deep valid chains and repeated instances in layout/size/template/file tracing. Risky cases run in a subprocess with timeout and expect bounded diagnostics. |
| Layout/writeback | RelativePosition, omitted Size/Location, negative offsets, every anchor direction, opposing anchors, inherited styles, mixed-parent and parent/child selection, tile wrapping/spacing, FirstPieceTemplate, direct/referenced Pages. Assert before/after rectangles. |
| Frames | Source/destination rectangles, fixed corners and edge thickness, stretch/tile policies, small bounds, tab/title/client boundaries, no second crop of already-cropped frames. |
| Decoders | Known-pixel TGA/RLE/origins and DDS DXT1 transparency/DXT3/DXT5/uncompressed masks; truncated data, excessive dimensions and unsupported headers. |
| Visibility/painting | Visible=false, Alpha=0, transparency, inherited clips, overlaps; paint order independent from editor hit-test convenience. |
| Persistence | Same-second/cross-folder backup collisions, equal/backdated external timestamps, write/backup failure, safe atomic replacement and recovery. |
| Resource ownership | Copied resource selection cannot silently edit foreign XML without persistence; opening owner uses ordinary unsaved-change guards. |

## Desktop matrix

Use Windows/copied fixtures. Cover all three modes, 100%/fit/zoom/pan, single/multi-selection, empty/large documents and focus in TextBox/RichTextBox/DataGrid/canvas. Arrows/Delete/Ctrl+A/Ctrl+Z/Ctrl+Y must affect the intended surface. Ordinary and smart actions need separate tests until unified.

For themes: light→dark→light, every tab opened after switching, newly created table rows, expanded/selected/inactive tree rows, main/dropdown/context/submenus, disabled/hover/header states, scrollbars, RGB swatches and preview colors. Use stable window-size/DPI screenshots and expected semantic colors; currently realized controls alone are insufficient.

## Game/reference evidence

Maintain a redistributable fixture set subject to asset permissions. Add a real default/custom Map Window pair with complete includes/templates/art. Record game client/UI version, window bounds, DPI/UI scale, active page/state and runtime INI context. Compare independently verified geometry first, screenshots second with explicit font/DPI tolerances. The existing preview must not be its own only correctness oracle. Verify saved files in EverQuest before declaring game fidelity; the onboarding audit did not do this.
