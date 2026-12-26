# 3.0.40 - December 25, 2026

- Recover local 3.0.39 tab frame cap/rail sizing, tab/page positioning, titlebar layout, anchor/style controls and texture preview.
- Reconcile pending XML protections, bounded traversal, resource ownership and live index/cache invalidation from the independent local checkout.
- Preserve shallower/direct placement while stopping redundant same-depth and deeper expansions, with path-cycle diagnostics and work limits.
- Derive startup, loaded window, About and QA report labels from the assembly version, rather than mismatched hard-coded version strings.
- Add synthetic WPF regressions for direct placement/titlebar offsets, tab frame pixels and authored page offsets, and tri-state editing.


# Unreleased — October 28, 2026 — Live Resource State and Ownership

- Ordinary active XML changes now invalidate item lookups, resolved texture images and traversal state before their next use. Structural edits refresh hierarchy/preview targets, and resource reports refresh after mutations.
- Resource reports use live active definitions and exclude the active file's old disk copy, so renamed/removed definitions no longer reappear through that snapshot. Reports preserve source element identities and paths.
- Foreign resources and stale/detached targets are protected from visual/property mutations. The inspector labels them read-only and can open their source XML through the normal unsaved-change guard.
- Added nine hidden-window regressions for rename/layout/texture changes, negative caches, history/save/reload, duplicate/comment/removal, warning repair, source opening, foreign/stale rows and observer replacement. The full runner has 44 scenarios.
- External disk-file watching, Save As texture/resource folder context, cross-file layout/validation and in-game fidelity remain separate work. Visible dialogs and both-theme presentation still require manual verification.

# Unreleased — October 28, 2026 — Bounded Reference Traversal

- Layout expansion, inferred sizes, visible hierarchy and texture image/file chains stop cycles and excessive depth/work instead of recursing indefinitely.
- Shared definitions on separate branches are not classified as cycles; valid inferred sizes are memoized per preview and already emitted visuals are not repeatedly expanded.
- Traversal defaults allow 128 active elements and 10,000 visits. The preview header identifies incomplete inspection; Validation and render warnings include skipped reference chains. Diagnostic display is capped at 50 rows.
- Results affected by traversal cuts are not cached as authoritative inferred sizes/images, preserving valid fallback/shared-resource resolution.
- Added 17 child-process traversal regressions with 30-second timeouts. The full runner passes 35 scenarios, including the previous pending-text cases and original six self-tests. Bundled visual counts remain unchanged.
- This does not change XML files, game-specific layout rules or full rendering fidelity. Unusually deep/large valid inputs can be partially inspected with a warning.

# Unreleased — October 28, 2026 — Pending XML Protection

- XML typing now tracks unapplied changes and marks the window as unsaved.
- Save, Save As and export apply pending text before writing; malformed/empty text stays in the editor and blocks the operation.
- Open, reload, recent/backup opening, close and backup restore protect unsaved model/text through Save/Discard/Cancel.
- Refresh From Model confirms pending-text discard. Visual mutations and document undo/redo pause until text is applied or discarded; selection, automatic refresh and theme changes retain pending text.
- XML Apply parses before changing the model/history and restores the previous document on ordinary preview rebuild failure. Original declaration encoding is kept when the editor buffer omits a declaration.
- Load/Apply/history replacement clear active-page identities; undo/redo rebuild resource indexes and retain declaration metadata in snapshots.
- Text-focused keyboard handling respects RichTextBox as well as TextBox. Manual native key/dialog checks are still required.
- Added a package-free Windows/STA regression runner: `dotnet run --project Tests/EQUIEditor.RegressionTests.csproj`. All 18 scenarios pass, including the six original checks. Debug and Release builds pass with zero warnings/errors.
- Main compilation excludes test sources; generated bin/obj folders are ignored. The October 24 audit remains historical evidence, with dated implementation notes in current docs.

# EQUI Editor 3.0.4 — Resource Trace Click Precision

- Fixes Resource Trace double-click behavior so it resolves the clicked template/animation/resource reference first.
- Uses the clicked text pointer and the clicked hard-return line before falling back to any broader trace text.
- This prevents the Resource XML tab from opening the selected main element, such as `IW_Money0`, when the user actually clicked `BDT_PlatinumCoin`, `A_RecessedBox`, `A_PlatinumCoin`, etc.
- The Resource XML tab still opens automatically when a resource is resolved.


---


# EQUI Editor 3.0.3 — Gauge Background + Resource XML Navigation Fix

## Gauge backgrounds
- Fixed gauge background rendering so the unfilled portion no longer receives the gauge fill/lines tint.
- Resolved gauge background textures are now drawn as their own background texture.
- `FillTint` still applies to the filled portion only.
- Fallback gauge backgrounds no longer use `LinesFillTint` as a fill colour.

## Resource XML navigation
- Double-clicking a resource/template/animation name in the selected resource trace now uses a more forgiving resolver.
- It scans the clicked word, the surrounding trace line, and known local/resource XML keys.
- This handles trace names with prefixes, colons, and underscores more reliably.
- When a resource is resolved, the lower Resources/Templates tab now automatically switches to **Resource XML**.
- Double-clicking a Template Parts row also switches to **Resource XML** automatically.


---


# EQUI Editor 3.0.2 — Preview, XML, and Resource Inspection Fixes

## Gauge rendering
- Gauge preview now applies EQ tint colours to resolved gauge textures.
- `FillTint` / template fill tint are used for the filled gauge region.
- `LinesFillTint`, `LinesTint`, and background tint values are used for the unfilled/background region where available.
- This should make PlayerWindow gauges use the intended coloured textures instead of appearing like plain white/grey texture masks.

## XML editor line numbers
- XML line numbers now count only hard XML returns.
- XML editor content is rendered in a very wide FlowDocument column to prevent soft wrapping from creating misleading visual line-number changes.
- Horizontal scrolling remains available for long XML lines.

## Resizable table sections
- The **Pieces / References** tab now has a vertical splitter between:
  - Selected Parent Pieces / Pages
  - Reference / Diagnostic Results
- This lets you redistribute space between the two tables.

## Resource XML inspection
- The Resources / Templates lower tab area now includes a **Resource XML** tab.
- Double-click a template/animation/resource name in the selected resource trace box to show that resolved XML element.
- Double-click a row in Template Parts to show its resolved XML in the Resource XML tab.
- This allows inspection of referenced templates/animations without opening a separate XML file manually.


---


# EQUI Editor 3.0.1 — Inspector Reorganization

This build reorganizes the Phase 3.1 tools into workflow-oriented tabs.

## Inspector tab layout

- **Editor**
  - Direct selected-element editing.
  - Name / identity tools.
  - Rename + References.
  - Duplicate Unique.
  - Hide / Show / Comment XML.
  - Core properties, layout, offsets, text/display settings.

- **Pieces / References**
  - Parent/child XML relationship tools.
  - Target parent actions.
  - Add Pieces Ref.
  - Move Definition.
  - Find References.
  - Find Missing Pieces.
  - Find Duplicate Items.
  - Find Unused.
  - Pieces / Pages reorder tools.

- **Layout Tools**
  - Multi-selection layout editing.
  - Move, resize, align, distribute, match size, copy/paste bounds, scale, offset deltas, and bulk style tools.

- **Resources / Templates**
  - Resource trace, texture/template reports, template parts, all resources, Phase 2 QA, preview render report, and resource diagnostics.

- **Diagnostics**
  - Quick access to XML structure checks and resource QA checks.
  - Results are shown in the Pieces / References results grid where applicable.

- **XML Editor**
  - Raw XML editing with line numbers and Apply/Refresh workflow.

## Why this changed

The previous Smart XML Tools and Bulk Edit tabs were development buckets. This build moves the tools closer to the workflow they support: selected-element editing, reference repair, layout editing, resource investigation, diagnostics, and raw XML editing.


---


# EQUI Editor 3.0.0 — Phase 3.1 Smart XML + Bulk Editing Tools

This build starts Phase 3 by adding workflow tools that go beyond manual coordinate/property editing.

## New Smart XML Tools tab

The **Smart XML Tools** tab adds:

- Rename selected element and update matching `Pieces` / `Pages` references.
- Duplicate selected element with a unique `item` name.
- Find all references to the selected element.
- Find potentially unused elements.
- Find missing `Pieces` / `Pages` references.
- Find duplicate `item` / `ScreenID` values.
- Add the selected element as a `Pieces` reference under a target parent.
- Move the selected XML definition under a target parent and add a reference.
- Reorder a selected parent’s `Pieces` / `Pages` entries using **Pieces Up** and **Pieces Down**.
- Set selected elements `Visible=false` or `Visible=true`.
- Convert selected elements into XML comments.

Double-clicking rows in the Smart XML results grid selects the related XML element.

## New Bulk Edit tab

The **Bulk Edit** tab adds multi-selection editing tools:

- Move selected elements by ΔX / ΔY.
- Resize selected elements by ΔCX / ΔCY.
- Align selected elements left, right, top, or bottom.
- Distribute selected elements horizontally or vertically.
- Match width, height, or full size to the primary selected element.
- Copy and paste position/size.
- Scale selected elements.
- Apply font to selected elements.
- Apply text color to selected elements.
- Bulk change anchor offsets.
- Bulk hide/show/comment selected XML elements.

## Notes

These tools are intended to make common EQUI refactoring safer:
renaming a referenced element, duplicating UI controls, detecting broken references, and making coordinated layout edits across many selected elements.


---


# EQUI Editor

**EQUI Editor 2.0.0 — Final Phase 2 Build**

This build completes the Phase 2 direction: making the preview substantially more EQ-aware through resource/template loading, structural TabBox/Page handling, layout-box resolution, anchor offsets, button/gauge/slot render plans, diagnostics, and a more stable XML workflow.

## Final Phase 2 highlights

### Naming
- The app is now branded as **EQUI Editor**.
- Build output assembly name is now `EQUIEditor`.
- Product metadata now uses `EQUI Editor`.

### Layout and anchor stabilization
- Editable anchor offset fields are available in the Properties panel.
- Preview placement prefers anchor offsets when they are present.
- Preview size can derive from left/right and top/bottom offsets when parent size is known.
- TileLayoutBox spacing now follows EQ-style primary/secondary direction rules.
- Layout-controlled Screen/Page pieces now expand their own Pieces.

### Texture and frame handling
- Texture and animation resolution paths are used by render plans and diagnostics.
- Frame-style source rectangles are parsed where available and cropped from the source bitmap as a best-effort preview.
- Texture/source details appear in tooltips, render reports, and resource traces.

### Window, page, and tab rendering
- TabBox and Page backgrounds use flat EQ-like surfaces instead of generated gradients.
- Tab headers are clickable in Preview mode.
- Active page content expands correctly, including nested sub-screens.
- Tab header rendering avoids seeded gradients and uses flat selected/unselected states unless a selected-state texture can be resolved.

### Button, gauge, and slot rendering
- Buttons use `ButtonRenderPlan` and state-aware lookup.
- Gauges use `GaugeRenderPlan` with clipped fill behavior.
- InvSlots use `InvSlotRenderPlan` with better empty-slot fallback rendering.
- Warnings flow into badges, tooltips, Preview Render Report, and Phase 2 QA.

### XML editor stabilization
- XML navigation no longer auto-switches tabs.
- When the XML Editor tab is already visible, selecting an element scrolls to the matching XML line.
- XML editor content is now refreshed as a single plain text run to keep raw XML offsets aligned with the editor view.
- This sacrifices some syntax-highlighting complexity in favor of reliable navigation.

### Phase 2 QA
- Added a **Phase 2 QA** tab under Resources/Templates.
- It summarizes rendered elements, structural containers, layout-controlled elements, render-plan-capable controls, resolved templates, warnings, texture cache counts, resource XML files, and missing includes.

## Known remaining limits

Phase 2 is functionally complete, but exact EQ client rendering is still best-effort. Some custom UI files may still differ from in-game rendering where EverQuest applies undocumented client behavior, special template rules, or character `.ini` overrides.

Next phase work should focus on editing intelligence: safe rename/duplicate, reference repair, bulk alignment/distribution, compare/merge against default UI, resolution profiles, and `.ini` overlay tools.


---

# EQUI Editor v1.13.8 build-fix

## Build fix

- Restored hidden compatibility controls referenced by existing code-behind after the preview header cleanup: `FileTitle`, `FileSummary`, `PreviewSummary`, and `ResolveLayoutsCheckBox`.
- No functional behavior changes from v1.13.8.

# EQUI Editor v1.13.8 - Compact Header + Floating Visual Tools

## New in v1.13.8

- Removed the large preview information block above the canvas.
- Replaced it with a compact working-file section in the top bar that shows the current UI folder and XML file.
- Moved preview/layout/hybrid mode, preview target selection, focus target, zoom, and association controls into a slimmer Visual Editor header above the canvas.
- Moved movement/editing controls into a floating toolbar at the bottom of the visual editor.
- Removed Validate from the File toolbar group; validation is still available from the Tools menu and Validation utility drawer.
- Kept Preview Target selection, XML line numbers, syntax colouring, and utility drawer collapse behavior from v1.13.7.

# EQUI Editor v1.13.7 - Preview Targets + XML Line Numbers

## New in v1.13.7

- Replaced the narrow Screen selector with a broader Preview Target selector.
- Preview Target now includes Screens, Pages, TabBoxes/TabbedBoxes, TileLayoutBoxes, HorizontalLayoutBoxes, VerticalLayoutBoxes, and generic LayoutBoxes.
- Renamed Set Active to Focus Target and removed the redundant preview-header helper sentence.
- Added line numbers beside the right-side XML Editor.
- Fixed Utility Drawer collapse behavior: collapsing now shrinks the drawer to its header instead of leaving a blank expanded area, and expanding restores the previous drawer height.
- Kept the grouped toolbar, XML syntax coloring, right-side inspector, and rendering/resource/layout behavior from v1.13.6.

# EQUI Editor v1.13.6 - Toolbar + XML Syntax

## New in v1.13.6

- Reworked the top toolbar into visually grouped cards so File, Edit, Preview, View, Selection, and Preview Settings read as coordinated workspace sections instead of a flat strip.
- Upgraded the XML editor to a syntax-coloured editor using a `RichTextBox` with XML-aware colouring for tags, attributes, values, and comments.
- Kept the XML editor on the right-side Inspector tab, but improved its presentation to better match the mockup direction.
- Made the bottom Utility Drawer vertically resizable with a row splitter while keeping the expand/collapse toggle.
- Changed the overall workspace layout so the right Inspector runs the full height of the window and the Utility Drawer only spans the left + centre workspace, stopping at the right Inspector.
- Left the rendering/resource/layout engine unchanged from v1.13.5.

# EQUI Editor v1.13.5 - Compact Inspector

## New in v1.13.5

- Reworked the right-side Properties inspector into a more compact, easier-to-scan layout.
- Split Properties into concise sections: Selected, Element, Layout, and Text / Display.
- Reduced wasted vertical spacing and shortened the primary action label from `Apply Layout / Properties` to `Apply`.
- Kept all existing named controls and event handlers so property editing, nudging, colour picking, XML sync, and preview selection continue to use the existing logic.
- Rendering, texture/template loading, XML editor placement, and the bottom Utility Drawer are unchanged from v1.13.4.

# EQUI Editor v1.13.4 - XML Inspector Tab

## New in v1.13.4

- Moved the full XML Code Editor out of the left hierarchy panel and into a dedicated right-side Inspector tab.
- Removed the XML Editor placeholder from the bottom Utility Drawer.
- Left panel is now focused on hierarchy/search/navigation only.
- Right Inspector now contains Properties, XML Props, and XML Editor tabs.
- Utility Drawer is now focused on resources, validation, comments, associations, pieces, layers, recent files, and backups.
- Kept rendering, resource loading, texture/template handling, and layout resolution unchanged from v1.13.3 / v1.12.16.

- Reorganized the Properties inspector into clearer sections:
  - Selected Element
  - Layout
  - Text / Display
- Added a cleaner preview header area above the canvas with file summary, active screen selector, and screen actions.
- Expanded the bottom status bar with quick movement and preview interaction hints.
- Kept all existing control names and event handlers so existing functionality remains wired up.
- Rendering, resource loading, texture/template handling, and layout resolution are unchanged from v1.13.1 / v1.12.16.

# EQUI Editor v1.13.0

## Workspace Cleanup Pass 1

This build keeps the existing editor functions but reorganizes the interface toward the Focused Workspace / Tabbed Inspector direction.

Changes:

- Reworked the top toolbar into grouped toolbars: File, Edit, Preview, View, Selection, and Preview Settings.
- Reduced toolbar clutter by grouping related controls and adding clearer labels/hints.
- Increased the default window size and narrowed side panels slightly to give the preview more room.
- Renamed the left navigation area to Hierarchy and simplified its helper text.
- Converted the right side into a tabbed Inspector with:
  - Properties
  - XML Props
  - Resources / Tools
- Preserved existing controls, names, and event handlers so the underlying functions continue to work.
- Left the rendering/resource/layout engine unchanged from v1.12.16.

# EQUI Editor v1.12.16

## New in v1.12.16

- Fixed the visible hierarchy tree expand/collapse toggle so expanded child branches can be collapsed again.
- Clicking the expander no longer triggers element selection or custom multi-select logic.
- Clicking the row text still selects the element and syncs preview/properties/XML editor as before.

# EQUI Editor v1.12.14

## New in v1.12.14

- Normal left-click in the visual preview now selects only; it no longer starts a move operation.
- Mouse movement now requires Alt + left-drag inside the selected element/selection, or use keyboard arrows/nudge buttons.
- Resource Trace now understands multi-part ButtonDrawTemplate entries and reports each button state separately.
- Button template trace now reports whether each state resolves to XML, image data, and a texture file.
- Multi-part ButtonDrawTemplate blocks are no longer reported as one unresolved template string.

# EQUI Editor v1.12.11

## New in v1.12.11

- Fixed the XML Code Editor layout so it has a real scrollable area again.
- Selecting an element from the visible hierarchy tree should once again jump the XML editor to that element's code section.
- Gauge preview rendering now separates the unfilled background from the filled foreground.
- Gauge unfilled areas prefer the XML/template background texture where available and otherwise use a crosshatched fallback.
- Gauge filled areas prefer GaugeDrawTemplate fill textures, then XML/template gauge colours/tints, then a neutral flat fallback.
- The artificial gradient overlay is not used for gauges or other controls.

# EQUI Editor v1.12.8

## New in v1.12.8

- Preview Mode now draws visible XML `<Text>` over icon-style button decals/textures.
- Small buttons that previously showed only a placeholder square should now show their XML button label when a `<Text>` value is present.
- Existing decal/texture rendering remains in place; text is layered on top only when the control actually has visible XML text.



## New in v1.12.5

- Added a TextColor preview swatch beside the Layout Editor TextColor field.
- Gauge preview fill is now restricted to Gauge elements and uses real gauge textures/XML colours/flat fallback instead of artificial gradients.
- Improved button texture/decal resolution for buttons with embedded ButtonDrawTemplate Normal/Pressed/Flyby references, including Selector window buttons.
- Added Ctrl-click multi-select in the visible element hierarchy tree; selected elements can be moved together using the visual editor, keyboard arrows, and nudge buttons.
- Spacer handling was intentionally not changed in this build.


## New in v1.12.5

- Improved `TileLayoutBox` handling for vertical-first layouts such as `IW_Stats`, `IW_Mods`, and inventory row templates.
- `HorizontalFirst=false` now fills downward first instead of spreading row-template Screens horizontally when the layout box is auto-stretched or has no explicit row count.
- `FirstPieceTemplate=true` now also benefits Screen/Page row templates by estimating their size from their child pieces when no direct `<Size>` is present.
- Tile layout children now use the resolved/anchored layout size instead of only the literal XML `<Size>`, improving AutoStretch layout boxes.

Visual editor for EverQuest `EQUI_*.xml` files.


## New in v1.12.3

This patch improves `TileLayoutBox` rendering for layouts that use `FirstPieceTemplate=true`. Later pieces that omit their own `<Size>` now inherit the first piece's tile dimensions in the preview, which fixes vertical inventory/bag slot lists such as `IW_Slots` and screen-row layouts such as `IW_Mods`.


This build reorganizes the left navigation area so it is closer to how EQ UI authors think about a window:

- Added an editable **XML Code Editor** beneath the visual element tree.
- The XML editor shows the complete current XML document.
- Property edits, visual layout edits, duplicate/create/delete/comment/restore actions, and other model changes refresh the XML editor automatically.
- Selecting an element in the visual preview or tree scrolls the XML editor to the start of that element where line information is available.
- Added **Apply XML Changes** so you can edit XML directly and push those changes back into the visual editor.
- Reworked the XML tree into a **Visible Element Hierarchy**.
- The tree now shows visible UI elements only, not low-level properties such as `Location`, `Size`, `Text`, `ScreenID`, `Pieces`, `R/G/B`, etc.
- The tree hierarchy follows the same association logic used by the Associations tab: `Screen` > `Pieces`, `TabBox` > `Pages`, `Page` > `Pieces`, nested child screens, layout boxes, and their visible children.
- Clicking a tree element selects it in the visual editor, refreshes the All XML Properties panel, and jumps to that element in the XML editor.

## New in v1.11 / v1.11.2


This build patches the v1.10 resource-loading work with the specific rendering gaps found in real custom UI files:

- Added `Decal` as a previewable visual element.
- Decal elements now resolve through the same `TextureInfo` / `Ui2DAnimation` / `StaticAnimation` / frame chain used by other graphics.
- Default UI folder discovery is stronger when opening a file inside a custom UI folder such as `uifiles/lastui`.
- The resource loader now proactively loads `EQUI*.xml` files from both the custom UI folder and the sibling `default` folder, so default `EQUI_Templates.xml` and `EQUI_Animations.xml` definitions are available even when they are not directly present in the custom UI folder.
- Preview Mode now hides coloured editor outlines by default. Selected elements still receive a white selection outline. Layout and Hybrid modes still show editor outlines.

This build expands v1.9's real texture loading so it works with real modern/custom UI folders where templates, animations, and backgrounds are not stored inside the single window XML file.

### UI project resource loading

When you open a window XML file such as `EQUI_Inventory.xml`, the editor now also looks for a sibling `EQUI.xml` in the same UI folder. It recursively loads the `<Include>` entries from that file, including relative paths such as:

```xml
<Include>../default/EQUI.xml</Include>
<Include>EQUI_btmpkd.xml</Include>
<Include>EQUI_pudUI.xml</Include>
<Include>EQUI_lastui.xml</Include>
```

This lets the editor resolve `DrawTemplate`, `TextureInfo`, `Ui2DAnimation`, and `StaticAnimation` definitions that live in shared files such as:

- `EQUI_Templates.xml`
- `EQUI_Animations.xml`
- custom UI include files
- default UI include files referenced through `../default/EQUI.xml`

Custom UI resources are preferred over default resources when names collide.

### Multi-folder texture indexing

The texture index now includes:

- the folder containing the opened XML file
- folders containing recursively loaded include XML files
- any manually selected texture folder
- default UI folders reached through relative includes

### DDS texture support

Real texture loading now supports common EQ DDS files:

- DXT1 DDS
- DXT3 DDS
- DXT5 DDS
- uncompressed 24-bit RGB DDS
- uncompressed 32-bit RGBA DDS

Existing support remains for:

- `.tga`
- `.png`
- `.bmp`
- `.jpg` / `.jpeg`
- `.tif` / `.tiff`

## How to test with a custom UI folder

1. Open a window XML file, for example `uifiles/lastui/EQUI_Inventory.xml`.
2. The editor will automatically look for `uifiles/lastui/EQUI.xml`.
3. It will recursively load includes such as `../default/EQUI.xml` and local custom include files.
4. Switch to **Preview** or **Hybrid** mode.
5. Use the **Textures / Templates** tab to confirm how many resource XML files and textures were indexed.
6. Use **Textures...** only if you want to manually override or add another texture folder.

## Build

Open `EQUI Editor.csproj` in Visual Studio 2022 with the `.NET desktop development` workload installed, then run:

```text
Build > Clean Solution
Build > Rebuild Solution
```

## Notes

This build still does not fully emulate every EQ rendering rule. It improves real-world resource lookup, but layout fidelity still depends on the layout resolver for `TabBox`, `Page`, `TileLayoutBox`, `VerticalLayoutBox`, anchors, and client-area offsets.

## Version 1.11.2

Patch release focused on preview fidelity and build-warning cleanup.

- Filters null/blank texture search folders before indexing.
- Implements `RelayCommand.CanExecuteChanged` through WPF `CommandManager` to avoid the unused-event warning.
- Preview mode no longer applies layout-colour background washes to labels and controls.
- Preview mode uses neutral slot chrome instead of purple editor outlines for inventory slots.
- Static animations/decals hide their editor labels and colored borders in Preview mode.
- Button decal/template resolution now checks common EQ fields such as `Template`, `NormalDecal`, `PressedDecal`, `FlybyDecal`, `DisabledDecal`, `Middle`, `Left`, and `Right`.
- Coin buttons and similar decal-backed controls should now be more likely to resolve through default-folder template/animation resources.
## Version 1.12.4 Performance Cleanup

This build focuses on speed and responsiveness without changing editor behavior.

Changes:

- Removed a duplicate preview-layout pass during rendering by reusing the current render count for the preview summary.
- Added cached lookup dictionaries for XML `item` / `ScreenID` resolution so texture/template/decal lookup no longer repeatedly scans the full XML/resource trees.
- Added resolved texture cache usage for UI elements so repeated Preview/Hybrid renders reuse prior texture/decal resolution results.
- Cached texture search folder calculation instead of rebuilding it repeatedly during image lookup.
- Reduced per-frame selection highlight overhead by avoiding repeated full property inspection while updating preview borders.
- Avoided refreshing the full XML text editor on every dirty change when the XML editor is not visible.

These changes are intended to improve performance on large files such as `EQUI_Inventory.xml`, especially when real textures and merged default/custom UI resources are enabled.

## v1.12.6 notes

- Preview mode now prioritizes the XML `<Text>` value for visible text rendering instead of showing editor placeholder squares/glyphs when an element has text.
- Icon-like buttons and InvSlot-style elements with text now render that text in preview if no decal/texture image is available.
- Generic and static-animation/decal previews with text now show the text in preview mode when appropriate.
- TabBox tab headers now prefer the associated Page element's `<Text>` value, then ScreenID, then item name.


## Version 1.12.8

- Uses Hotspot data and wide-button left alignment for decal placement.
- Adds a Button state preview selector: Normal, Hover, Pressed, Disabled.
- Adds a Selected Element Resource Trace in the Textures / Templates tab.
- Resource trace shows template/decal references, XML source resolution, texture file lookup, and hotspot information.
- Keeps prior v1.12.x layout, hierarchy, XML editor, texture loading, and button text improvements.


## Version 1.12.11

Targeted tree selection patch:

- Clicking an element in the visible hierarchy tree now selects the exact clicked element instead of falling back to the owning/main screen.
- Tree selection now synchronizes with the visual preview, All XML Properties panel, and XML Code Editor.
- Tree-selected elements are highlighted blue.
- Ctrl-click multi-selection in the tree highlights every selected element in blue and keeps the primary element bold.
- Multi-selected tree elements continue to work with visual drag, keyboard nudging, and nudge buttons.


## Version 1.12.14

- Tree selection highlighting now remains blue even when the tree does not have keyboard focus.
- Texture indexing now gives the current/custom UI folder priority over default UI folders for duplicate texture filenames.
- Button resource trace now reports the actual frame texture file when the button state resolves through a Ui2DAnimation.


## Version 1.12.14

- Fixed container/page background rendering so WindowDrawTemplate/Page template `Background` textures are preferred over generic fallback gradients.
- Page backgrounds such as `wnd_bg_light_rock.tga` should now render when resolved through `WDT_Def` or other draw templates.
- Keeps v1.12.13 custom/default texture priority behavior.


## v1.12.16

- Patched nullable/unused-field build warnings from v1.12.15.
- Fixed container/page background rendering for TGA backgrounds whose alpha channel made the texture invisible in preview.
- Window/Page backgrounds now use an opaque display copy of the resolved texture only for container backgrounds; decals/icons keep their original transparency.
- Reconfirmed default/custom UI resource loading is still used for templates, animations, textures, and draw templates.


## v1.13.1 - Workspace Cleanup Phase 2

- Fixed the Layout Editor overlap where the selection count text sat on top of the X/Y/CX/CY coordinate fields.
- The coordinate row now has its own grid row and additional spacing below the selection summary.
- Inspector copy was updated to better describe the new tabbed workflow.
- The combined `Resources / Tools` tab was shortened to `Tools` so the inspector tab strip is easier to read in narrow right panels.
- Rendering/resource/layout engine behavior is unchanged from v1.13.0/v1.12.16.

## 1.14.1 Icon metadata fix

- Keeps the custom EQUI / <Editor> application icon for the built EXE.
- Removes the runtime WPF Window Icon attribute that could prevent startup on some builds.
- Updates file metadata company/author to https://github.com/anotheregostar.


## 1.14.2 Startup diagnostic build

- Removes `StartupUri` and opens `MainWindow` explicitly from `App.OnStartup`.
- Adds startup exception handling.
- If the app exits silently, it should now show a message box or write `EQUIEditor_startup_error.txt` next to the EXE.
- Keeps company/author metadata set to `https://github.com/anotheregostar`.


## 1.14.3 Utility Drawer startup fix

- Fixes startup crash caused by `UtilityDrawer_Expanded` firing during XAML load before named controls were initialized.
- Keeps startup diagnostics for future crash messages.
- Keeps custom EQUI / `<Editor>` icon.
- Keeps company/author metadata set to `https://github.com/anotheregostar`.


## 1.14.4 Preview toolbar and XML editor cleanup

- Restores XML syntax colouring by using a highlighted RichTextBox-backed XML editor.
- Syncs XML line numbers with the XML editor scroll position.
- Centers/fits the selected preview target when opening an XML file.
- Changes Fit so it fits the selected screen/element rather than the full canvas.
- Reworks the bottom preview toolbar into grouped two-line sections.
- Moves Gauge and Button preview controls to the top preview header under the Mode controls.
- Removes Zoom In/Out and Pan Left/Right/Up/Down from the View menu.
- Keeps the custom EQUI / `<Editor>` icon and https://github.com/anotheregostar metadata.


## 1.14.5 Icon, inspector tabs, and dark mode

- Uses the larger EQUI-only icon with the outside border/background removed for better small-size readability.
- Moves Pieces Manager from the bottom Utility Drawer to the right Inspector tabs.
- Moves Textures / Templates from the bottom Utility Drawer to the right Inspector tabs.
- Moves Mode/Fit/Zoom controls above Gauge/Button preview controls in the preview header.
- Adds a View > Dark Mode toggle.
- Keeps company/author metadata set to `https://github.com/anotheregostar`.


## 1.14.6 Build fix

- Fixes CS8120 in `MainWindow.xaml.cs` by moving the `ToggleButton` switch case before the `Button` switch case in dark mode theming.


## 1.14.7 Build fix

- Fixes CS8120 by ordering derived control cases before base control cases in the dark mode theming switch: `CheckBox`, then `ToggleButton`, then `Button`.


## 1.14.8 Dark mode readability and header alignment

- Aligns the Mode/Fit/Zoom and Gauge/Button controls to the top of the preview header box.
- Keeps File/Edit/View menu text readable in dark mode by using a light menu surface.
- Keeps the XML hierarchy tree on a lighter background in dark mode for readability.


## 1.14.9 Header alignment and dark menu text

- Forces the preview header control grid to align to the top so Mode/Fit/Zoom and Gauge/Button stay at the top of their box.
- Changes dark mode menus to use a dark surface with light text.


## 1.15.0 Preview header alignment

- Moves the Mode/Fit/Zoom and Gauge/Button controls out of the second preview-target row and into the top-right of the preview header, spanning both header rows.


## 1.15.1 Dark mode menu and associations table readability

- Keeps open File/Edit/View/etc. menus on a light surface with black text so the drop-down text is readable.
- Keeps the Associations table on a light surface in dark mode.
- Adds a light DataGrid column-header style for the Associations table.
- Widens Associations columns so header text is not clipped/missing letters.


## 1.15.2 Dark mode menu and hierarchy readability fix

- Keeps top-level File/Edit/View/Tools/Help menu text light in dark mode.
- Keeps open menu/drop-down surfaces light with black text for readability.
- Reapplies a light hierarchy-tree background and dark tree text after the tree is rebuilt.
- Fixes tree selection refresh from reverting unselected tree items to unreadable system colours.


## 1.15.3 Dark mode readability fix

- Forces readable dark text for light popup/drop-down menus, including disabled menu items.
- Keeps top-level menu bar text light in dark mode.
- Reinforces the hierarchy tree as a light-background/dark-text area in dark mode.
- Prevents generic dark-mode recursion from repainting the hierarchy tree items dark again.


## 1.15.4 Menu text-only dark mode fix

- Only changes the text colour resource used by opened menu/drop-down items so File/Edit/View/Tools/Help menu contents remain readable in dark mode.
- No hierarchy tree, header, layout, table, toolbar, or background styling changes were made.


## 1.15.6 Menu rollback

- Rolls back the v1.15.5 dark menu background experiment.
- Restores the previous v1.15.4 menu styling baseline.
- No hierarchy tree, header, table, toolbar, preview, rendering, or layout behavior changes were made.


## 1.15.7 Isolated menu styling patch

- Adds a named `MainMenu` with menu-specific XAML resources/styles.
- Top-level File/Edit/View/Tools/Help menu headers are styled white on dark.
- Opened drop-down menu items are styled black/dark gray on light.
- Removes Menu/MenuItem/ContextMenu repainting from the recursive dark-mode code.
- Does not change hierarchy tree, tables, header layout, toolbar layout, preview, XML editor, or rendering behavior.


## 1.15.8 Menu light-mode toggle and texture trace splitter

- Main menu styling now updates when toggling between light and dark mode.
- In light mode the menu bar returns to a light background with black text.
- In dark mode the top menu bar is dark with light text, while opened dropdowns remain light with dark/gray text.
- The Textures / Templates resource trace box is now vertically resizable with a splitter above the report grid.


## 1.15.9 Opened menu text fix

- Applies the existing menu item style through `MainMenu.Resources` as well as `ItemContainerStyle`.
- This makes opened File/Edit/View/Tools/Help drop-down items use black/dark-gray text on the light popup background instead of inheriting white text.
- No tree, table, toolbar, preview, texture splitter, or layout behavior was changed.


## 1.16.0 Phase 2 Resource Resolver Diagnostics

- Adds a new right-side **Resource Diagnostics** tab.
- Shows active XML, loaded resource XML files, missing includes, texture folders, texture index status, duplicate item/ScreenID keys, and unresolved template/texture references.
- Adds a Tools menu command: **Refresh Resource Diagnostics**.
- Adds XML source information to the selected element resource trace in **Textures / Templates**.
- Distinguishes active XML, current UI folder, default UI, and external/resource-folder sources.
- Double-click resource diagnostic rows with an XML source to select the related element.
- This is the first Phase 2 build and focuses on making resource/template problems visible before deeper rendering work.


## 1.17.0 Phase 2 Template Parts Inspector

- Adds a new right-side **Template Parts** tab.
- Expands selected element template references such as `DrawTemplate`, `WindowDrawTemplate`, `ButtonDrawTemplate`, `GaugeDrawTemplate`, `FrameTemplate`, `TabBorderTemplate`, and `PageBorderTemplate`.
- Shows whether each template part resolves to an XML item, a direct texture file, an inline literal value, or an unresolved reference.
- Shows XML source and texture file source for each part where available.
- Adds **Tools → Refresh Template Parts**.
- Adds template-parts row count to the Textures/Templates selected-element trace.
- Double-click rows with XML sources to jump/select the related XML item.
- This does not redesign the UI; it improves Phase 2 rendering/debugging groundwork by making DrawTemplate and multi-part template resolution visible.


## 1.17.1 Resources / Templates tab consolidation

- Merges the previous **Textures / Templates**, **Template Parts**, and **Resource Diagnostics** right-side tabs into one **Resources / Templates** tab.
- Keeps the selected-element resource trace at the top of the tab.
- Keeps the vertical splitter so the trace area can be resized.
- Adds inner sub-tabs: **Template Parts**, **All Resources**, and **Diagnostics**.
- Keeps all existing refresh buttons, grids, and double-click navigation behavior.
- This reduces right-side tab clutter and groups Phase 2 resource/template debugging tools into one workflow area.


## 1.18.0 Phase 2 template-aware preview foundation

- Adds `ElementRenderDescriptor` and `RenderWarning` models as the first preview-rendering foundation layer.
- Preview tooltips now include a Phase 2 render descriptor: effective template, resolution status, source, texture file, and warnings.
- Adds optional render warning badges in Layout/Hybrid mode with a new **Warnings** checkbox beside the preview zoom controls.
- Adds warnings for unresolved template references and fallback rendering cases for buttons, gauges, and inventory slots.
- Improves button-state preview chrome so Hover, Pressed, and Disabled states visibly affect button appearance even when exact EQ textures are not available.
- This build does not redesign the UI. It adds the renderer-facing diagnostic layer needed for deeper DrawTemplate, ButtonDrawTemplate, GaugeDrawTemplate, and frame rendering work.


## 1.19.0 Phase 2 Preview Render Report

- Adds a **Preview Render Report** sub-tab inside **Resources / Templates**.
- Lists every currently rendered preview element using the Phase 2 `ElementRenderDescriptor` data.
- Shows element name, type, bounds, effective template, resolution status, warning count, warning details, and source.
- Adds a **Warnings only** filter so unresolved/fallback render cases are easy to find.
- Double-clicking a row selects the corresponding XML element in the preview/tree.
- Adds **Tools → Refresh Preview Render Report**.
- This improves the Phase 2 workflow by turning the new v1.18 tooltip/warning data into a full-screen report for testing and troubleshooting.


## 1.20.0 Button/Gauge Render Plans

- Adds `RenderTexturePart`, `ButtonRenderPlan`, and `GaugeRenderPlan` models.
- Buttons now build a state-aware render plan before drawing.
- Button state preview now tries to resolve state-specific parts such as Normal, Flyby/Hover, Pressed, and Disabled before falling back to Normal/fallback chrome.
- Icon buttons share the same button render plan and use the same state/decal resolution path.
- Gauges now build a render plan with Background, Fill, and Lines parts.
- Gauge fill is clipped inside a fixed-width fill surface so texture fills are revealed by percentage instead of simply replacing the whole bar.
- Button and gauge plan warnings are folded into the Phase 2 preview warning badges and Preview Render Report.
- The selected-element trace now summarizes button/gauge render-plan status.
- This improves rendering accuracy groundwork without changing the right-side tab layout, dark mode, hierarchy tree, or menu styling.


## 1.21.0 Structural Preview Rendering

- Adds `NineSliceRenderPlan`, `InvSlotRenderPlan`, and `TabPageRenderState` models.
- Adds a nine-slice-style frame/window chrome path for Screens, Pages, TabBoxes, and layout containers.
- The nine-slice path currently uses resolved/fallback brushes and edge/title chrome as a foundation for later exact texture-piece slicing.
- Adds template-aware InvSlot render plans with background/frame/decal resolution before fallback empty-slot chrome.
- Improves empty slot rendering while preserving Layout/Hybrid selection and warning overlays.
- Makes preview tab strips clickable so clicking a tab changes the active page and refreshes the preview.
- Adds tab/page render warnings for missing or inconsistent page state.
- Folds frame, slot, and tab/page warnings into preview badges, tooltips, and the Preview Render Report.
- Does not change dark mode, menu styling, XML editor behavior, or the right-side Resources/Templates layout.


## 1.21.1 Tooltip/resource trace formatting and diagnostics cleanup

- Preview tooltips now use formatted rich text: labels before `:` or `=` are bold.
- Preview tooltips include texture reference/file information where available.
- Resource trace display now uses rich text: labels are bold, resolved `yes` values are bold green, and `no` / `not found` / unresolved values are bold red.
- RGB-style values are collapsed onto one line instead of being split across three lines.
- Button/template trace file lookup now follows resolved XML animation/texture chains, reducing false `file: not found` results when an image is actually visible in preview.
- Tab headers are centered horizontally when their combined width is narrower than the TabBox.
- The All Resources sub-tab now has an **Only loaded this session** filter.
- Diagnostics hides default-folder duplicate item rows when the current UI folder/active XML provides the overriding definition.


## 1.21.2 Loaded-session filter crash fix

- Fixes a crash when clicking **Only loaded this session** in the All Resources tab.
- Replaces the previous recursive per-row texture resolution with a safe prebuilt lookup from the texture bitmap cache.
- Adds startup/rebuild guards so the checkbox does not refresh the report while controls or XML are not ready.
- Keeps the same filter purpose: show resources that correspond to texture/image data loaded during the current preview session.


## 1.21.3 Loaded-count wording and tooltip highlighting fix

- Clarifies that the All Resources loaded-session count is based on bitmap/image references decoded into the preview texture cache, not every XML resource definition loaded from disk.
- The summary now reports both loaded bitmap references and unique texture files.
- Renames the filter label to **Only bitmap refs loaded this session** and adds a tooltip explaining the behavior.
- Fixes formatted tooltips/resource traces so the word `no` is not automatically colored red when it appears in longer messages.
- Red highlighting is now reserved for concrete problem terms such as `not found`, `unresolved`, `missing`, `unresolved template`, or `missing element`.


## 1.21.4 Preview-mode TabBox clicking and flat tab headers

- In Preview mode, clicking a TabBox header now activates that page and refreshes the preview.
- Centered tab headers are accounted for when calculating which tab was clicked.
- The same activation logic is used whether the click is handled by the tab header itself or the outer TabBox preview element.
- Removed gradient backgrounds from TabBox headers; selected and unselected tabs now use flat solid colours.
- This targets tab/page preview behavior only and does not change dark mode, menus, XML editor behavior, or resource diagnostics.


## 1.21.5 Tab header background and layout-container preview fix

- Removes the remaining gradient-style fallback brushes from tab/header background chrome.
- Adds a flat solid tab header background behind TabBox headers.
- Keeps tab headers centered and clickable in Preview mode.
- Treats `TileLayoutBox`, `LayoutBox`, `VerticalLayoutBox`, and `HorizontalLayoutBox` as invisible positioning containers in Preview mode.
- Prevents layout containers from drawing fallback frames or `layout` badges over their child Screens in Preview mode.
- Prevents those layout containers from stealing clicks from child Screens/controls in Preview mode.


## 1.21.6b XML focus when XML Editor tab is open

- Reverts the layout back to the v1.21.5 structure, including the separate **XML Editor** tab.
- Selecting an element no longer switches tabs automatically.
- If the XML Editor tab is already open/visible, selecting an element scrolls and highlights that element's XML.
- XML navigation now prefers exact `item="..."` and `<ScreenID>...</ScreenID>` matches before falling back to XML line info.
- The selected XML line is highlighted for visibility.


## 1.21.6.3 build metadata fix

- Keeps the v1.21.5 layout and the XML-focus-only-when-open behavior from 1.21.6b.
- Changes the project `<Version>` from `1.21.6b` to numeric `1.21.6.3` for safer MSBuild/NuGet restore behavior.
- If Visual Studio still reports that `obj/project.assets.json` does not have a target for `net8.0-windows`, delete the `bin` and `obj` folders or run `dotnet clean` followed by `dotnet restore` before rebuilding.


## 1.21.6.4 XML editor line-scroll focus fix

- Keeps the v1.21.5 layout and separate **XML Editor** tab.
- Does not auto-switch tabs when selecting elements.
- When the XML Editor tab is already open, selecting an element calculates the target XML line and scrolls the RichTextBox internal ScrollViewer by vertical line offset.
- This avoids relying only on `TextPointer.Paragraph.BringIntoView()`, which was landing at the top with syntax-highlighted FlowDocument content.
- Exact `item="..."` matching is tried first, then `<ScreenID>...</ScreenID>`, then line-info fallback.
- The matching XML line is selected/highlighted and the status bar reports the approximate focused line.


## 1.21.6.5 XML editor scroll snap-back fix

- Keeps the v1.21.5 layout and separate **XML Editor** tab.
- Does not auto-switch tabs when selecting elements.
- Removes the `BringIntoView()` call from XML focusing because it could briefly scroll correctly and then snap the RichTextBox back to the top.
- Forces the RichTextBox internal `ScrollViewer` to the target line immediately, then again after WPF layout/caret updates at Loaded, ContextIdle, and ApplicationIdle priorities.
- Keeps exact `item="..."`, `<ScreenID>...</ScreenID>`, and line-info fallback matching.


## 1.21.7 TabBox/Page content rendering fix

- Fixes active TabBox pages that showed positioned Screen/Page boxes but did not render the content inside those Screens.
- `TileLayoutBox`, `VerticalLayoutBox`, and `HorizontalLayoutBox` can now position a Screen/Page and still expand that Screen/Page's own `Pieces`.
- This specifically addresses tabbed pages such as Inventory stats/mods pages where the page's layout boxes were visible but their sub-screens/labels were missing or empty.
- Keeps the v1.21.5-style layout and XML Editor tab behavior from the previous 1.21.6.x builds.


## 1.21.8 Flat TabBox/Page background fix

- Removes remaining template-aware/seeded gradient fills from `TabBox` and `Page` preview surfaces.
- `TabBox` and active `Page` backgrounds now use a flat dark brush instead of the grey gradient band visible behind tabbed content.
- The tab strip background and client-area background now use the same flat tab/page background brush.
- Keeps the v1.21.7 fix that expands active TabBox page content and sub-screen `Pieces`.


## 1.21.9 Properties offset fields

- Adds read-only offset fields to the **Properties** tab Layout section:
  - `LeftOffset`
  - `TopOffset`
  - `RightOffset`
  - `BottomOffset`
- These display `LeftAnchorOffset`, `TopAnchorOffset`, `RightAnchorOffset`, and `BottomAnchorOffset` when present on the selected element.
- Tooltips explain whether the selected element has explicit anchor offsets or is currently using Location/Size values.
- The existing editable `X`, `Y`, `CX`, and `CY` fields remain unchanged.


## 1.21.10 Editable offsets and anchor-aware rendering

- Fixes the Layout group overlap after adding offset fields by adding more vertical spacing around the Apply/Nudge row.
- Makes `LeftOffset`, `TopOffset`, `RightOffset`, and `BottomOffset` editable in the Properties tab.
- The Apply button now writes those values to `LeftAnchorOffset`, `TopAnchorOffset`, `RightAnchorOffset`, and `BottomAnchorOffset`.
- The preview resolver now prefers anchor offsets for placement when they are present.
- When both left/right or top/bottom offsets are available and the parent size is known, preview size is calculated from the anchored edges instead of relying only on `Size`.
- Existing `X`, `Y`, `CX`, and `CY` editing remains available.


## 1.21.11 TileLayoutBox spacing and layout editor overlap fix

- Fixes the **Properties → Layout** overlap where the lock text could cover the Apply/Nudge buttons.
- Gives the Apply/Nudge row and lock-state row explicit heights and separates them vertically.
- Corrects `TileLayoutBox` spacing interpretation:
  - `Spacing` is now used along the primary fill direction.
  - `SecondarySpacing` is now used only when the TileLayoutBox wraps into the secondary direction.
  - For `HorizontalFirst=false`, vertical stacking now uses `Spacing`, so `IW_Stats` with `Spacing=0` no longer inserts a gap between every vertical piece.
- TileLayoutBox preview notes now include `Spacing`, `SecondarySpacing`, and `HorizontalFirst` values for troubleshooting.


## 1.21.12 Lock status row fix

- Fixes the **Properties → Layout** overlap where `Lock: selected element(s) unlocked` could still overlap the Apply/Nudge controls.
- Adds an explicit fourth grid row for the lock status text.
- Keeps Apply/Nudge controls in their own fixed-height row.
- Sets the lock status text to not intercept mouse clicks.


## 2.0.1 Build fix

- Fixes build error `CS0111: Type 'MainWindow' already defines a member called 'TryParseIntLocal'`.
- Removes the duplicate helper method introduced during the final Phase 2 texture/frame resolver cleanup.
- No functional behavior changes from 2.0.0.


## 2.0.2 Build fix

- Fixes build error `CS0103: The name 'RefreshXmlLineNumbers' does not exist in the current context`.
- Updates the call to use the existing `UpdateXmlLineNumbers(...)` method.
- No functional behavior changes from 2.0.1.
