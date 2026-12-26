# EverQuest UI concepts and fidelity boundary

This document distinguishes **observed repository behavior**, **editor approximations**, and **unknown game requirements**. It is not a complete EverQuest specification. Source references are to the October 24, 2026 audit of `2f2fa59`.

October 28 traversal update: layout/size inference, visible hierarchy and texture image/file chains now use bounded path-based guards. Cycles and depth/work limits produce explicit partial-inspection warnings; they do not modify definitions. Shared definitions on independent paths are allowed, and the existing one-emitted-visual-per-XElement policy remains. Per-preview size memoization prevents repeated shared graphs from expanding exponentially. This is reliability work; it does not improve the underlying EverQuest rendering/instance rules described below.

## Definitions and references

The shipped examples use an XML root, definitions with an `item` attribute, and optional ScreenID, EQType, Text, Location/X/Y, and Size/CX/CY. `SampleUI/EQUI_SelectorWnd_Minimal.xml` has a namespaced Schema child, not a namespace covering every visual definition. Many helpers use case-insensitive LocalName, but direct `Elements("Pieces")` and `Attribute("item")` calls are case/namespace-sensitive. Uniform namespace support is therefore not established.

Visual ownership can come from physical XML children or string references in `Pieces` and `Pages`. The inspector strips a type prefix such as `Label:Name` to resolve a reference. A shared definition is not necessarily one independent instance: the preview emits at most one visual row per XElement even if multiple owners reference it. The traversal is not a full scene-instance graph.

`Screen` identifies window/container definitions. The default preview target is the largest Screen with Pieces, with line order as a tie-breaker. Pages and TabBoxes use active-page state held by the editor, defaulting to the first referenced Page. Direct physical child Pages and referenced Pages are processed through different paths; do not assume all inactive physical children are filtered. `TabbedBox` appears in target selection but is absent from KnownVisualElements.

EQType is displayed/persisted; live game values, player state, map content and client-defined behavior are not simulated. STMLbox is painted as ordinary text rather than interpreted STML. Listbox, Slider, Editbox and Combobox receive generic preview treatment.

## External resources and precedence

`UiProjectResourceService.LoadForXmlFile` does the following:

1. Detects the current folder or a sibling folder named `default`.
2. Loads default EQUI.xml includes and top-level `EQUI*.xml` files.
3. Loads the active folder's EQUI.xml include chain and top-level `EQUI*.xml` files.
4. Attempts the active XML itself; a visited-path set prevents reloading an already encountered file.

Includes resolve relative to the declaring file, support directory→EQUI.xml and extensionless→.xml fallback, and use a visited path guard. XML scans are top-level, while texture scans recurse subfolders. Missing and unparseable XML both become “missing include” entries. Non-EQUI XML requires an include or direct opening; arbitrary folders outside this search scope are not automatically discovered.

Merged ResourceFile wrappers retain source paths, but clone definitions from disk. MainWindow indexes active definitions first for lookup, falling back to merged definitions; later merged definitions override earlier definitions. The active file's merged disk copy is excluded, and resource reports overlay live active nodes with their original identities. Active XML changes invalidate derived lookups/images. This supports normal default/custom overrides, but same-folder/include conflicts follow encounter order. Foreign inspection is read-only; Open source XML to edit navigates through the unsaved-change guard. Layout, tree and validation do not share the merged resolver (K07); Save As folder context remains K15.

`WDT_StandardSolid` and the real `EQUI_btmpkd.xml` are not shipped. A synthetic test with that filename/name confirmed default and custom definitions are discovered in that order, even when opening a window directly. This proves the discovery mechanism can find the definition; it does not prove compatibility with the real definition, its complete dependency chain, or its frame rendering.

Textures are indexed by filename and extensionless stem, allowing collisions between subdirectories and formats. The explicit/inferred texture root is moved to the end of the folder list and wins indexed collisions. Raw filename fallback scans folders in forward order. Supported extensions are DDS, TGA, PNG, BMP, JPG/JPEG and TIF/TIFF; Windows decodes standard images. Custom TGA decoding supports 24/32-bit true-color uncompressed and RLE; color maps are rejected. DDS decoding handles DXT1/3/5 and 24/32-bit uncompressed formats. Mipmaps, DX10 headers and other formats have no explicit complete support. Truncated pixel payloads may yield partial images instead of hard errors; dimension/allocation limits need hardening.

## Templates, animations and controls

DrawTemplate/Template and related field names can refer to named XML items; button/gauge templates may also be inline groups. GetResolvedTemplateChildText looks directly, then in the resolved template and one level of its children. This is limited traversal, not a general inheritance engine. Template Parts inspection expands references with cycle suppression, depth ≤4 and ≤500 rows; the paint resolver follows a different path.

TextureInfo maps a definition to a texture. Ui2DAnimation/StaticAnimation/Decal resolution follows Animation, Frames/Frame, texture fields and template references. Frames are cropped to the texture's bounds. The first frame is selected; Duration/Cycle do not drive playback. Asset-clamping fallbacks can hide invalid source rectangles. ResolveRenderTexturePart can crop an image again after the animation resolver already cropped it; nonzero atlas offsets need a dedicated double-crop regression before declaring that path correct.

Buttons resolve state-specific background/decal fields for Normal, Flyby/Hover, Pressed and Disabled with fallback fields. They have generic chrome/state overlays when assets cannot be resolved. Fallback warnings may under-report fallback because normal fields are already included in the state search order. Decal sizing/hotspots use heuristics; DecalSize and DecalOffset parsing expects nested Size/Location through inspector helpers and needs real-schema fixtures.

Gauges resolve separate background/fill/lines and tints, clip fill to a manually selected percentage, and draw generic borders/text/line opacity. This is a static preview, not a live game gauge. Slots similarly resolve background/frame/decal, otherwise use generic empty-slot chrome and placeholders. Fonts are mapped from numeric indices to guessed WPF font sizes; no game font registry/files or exact metrics are loaded.

## Layout rules implemented by the editor

| Area | Implemented behavior | Fidelity boundary |
| --- | --- | --- |
| Coordinates | Parent base plus child Location or preferred anchors | RelativePosition does not change the active resolver's coordinate branch. Negative anchor positions/insets are clamped. |
| Anchors | Opposing flags/offsets determine edges and sizes relative to parent; dimensions use absolute edge differences | AutoStretch is not a comprehensive constraint system. Reversed edges are silently normalized. Raw visual edits do not modify anchors. |
| Client area | Screen/Page title-bar offset, optional ClientOffset; TabBox tab-strip height | Generic defaults: title/tab 22, clamped ranges, border inset 2. Renderer and inspector use different title-height logic and inherited-style handling. |
| Tile layout | Cell dimensions, first-piece size fallback, direction, spacing/secondary spacing, wrapping, first-piece location | Inheritance covers geometry fallback, not a full style/property template. Fallback cells often 24×24. |
| Linear layout | Places referenced/direct children along one axis with spacing | Uses raw child sizes or 24×24; not a complete EQ constraint solver. Generic LayoutBox has no equivalent specialized flow algorithm. |
| Pages | First/explicit active referenced Page; clickable synthetic tabs | Tab widths 58–140, strip colors and title dimensions are editor choices. |
| Visibility | Hidden-name/zero-size heuristic, opacity approximations and editor-only hidden set | Visible=false is not honored by geometry; runtime visibility behavior is unknown. |
| Layering/clipping | Flat Canvas, type/depth/size z-order, each control clips its own content | Parent clip regions are not propagated to independently painted children. Paint order also serves editor hit-testing. |

## Composite frames and Map Window

The current NineSliceRenderPlan does **not** model nine separately resolved parts. It holds brushes and a guessed border thickness. CreateNineSliceFrameChrome paints WPF Borders, and a resolved texture may be stretched across an entire region. Page/TabBox backgrounds are explicitly flat dark surfaces. Thus “XML template resolved” and “game frame faithfully rendered” are distinct outcomes.

Before fixing historical stretched corners, edge alignment or tab overhang, capture the actual template's corner/edge/center definitions, source rectangles, native dimensions, target bounds, and game screenshots at several window sizes. Preserve fixed native pieces where the specific resource demonstrates that intent; determine stretching/tiling and small-window overlap policy from evidence. Test expected rectangles independently from WPF painting.

The repository has no default/custom Map Window pair, associated production art/template package, or reference game screenshots. There is no map-specific renderer in the inspected type dispatch. Candidate causes of custom/default discrepancies include anchor/client-area assumptions, external control omissions, nested layout expansion, generic frames, duplicate precedence and runtime state. These are hypotheses, not a proven root cause. Map drawing itself may involve client code, but the exact boundary cannot be established from this repository.

## Unknowns to resolve with evidence

- Exact client frame/tile/stretch rules and title/client metrics for each template family.
- Anchor precedence, negative offsets, omitted defaults, RelativePosition and AutoStretch semantics in target client versions.
- Per-character UI INI positions/sizes, UI scale, DPI, font metrics, runtime visibility, EQType-driven state and map surfaces.
- Whether repeated references instantiate copies and how shared definitions inherit defaults in each supported control.
- Matching screenshots at known game/client/UI versions and window sizes. Existing preview output must not become the only rendering oracle.

Resolution adaptation should consume a verified logical layout model plus explicit viewport/profile policy. Do not scale textures, text, anchors and window positions with one universal multiplier; preserve source packages and export separate variants after preview-only planning and off-screen validation. This remains future work.
