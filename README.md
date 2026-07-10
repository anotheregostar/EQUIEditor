# EQUI Editor — Feature Overview

EQUI Editor is a desktop tool for viewing, editing, and troubleshooting EverQuest UI XML files. It combines a visual preview, XML tree, selected-element editor, reference tools, layout tools, resource/template inspection, diagnostics, and a raw XML editor.

This README gives an overview of the main windows and features. Screenshot placeholders are included where release documentation should later include images.

---

## Main Application Layout

EQUI Editor is organized into three main work areas:

1. **XML Tree / File Navigation** on the left
2. **Visual Preview** in the center
3. **Inspector Tabs** on the right

The goal is to let you select an XML element, see where it appears visually, inspect how it is connected to other pieces, and make edits without manually searching the whole XML file.

<img width="2559" height="1389" alt="image" src="https://github.com/user-attachments/assets/72bc76e0-710f-4e91-8790-d9f8d313cebb" />

---

## Opening Files

The editor works with EverQuest UI folders and EQUI XML files.

Typical files include:

- `EQUI_Inventory.xml`
- `EQUI_PlayerWindow.xml`
- `EQUI_MapViewWnd.xml`
- `EQUI_GroupWindow.xml`
- `EQUI_TargetWindow.xml`
- shared resource files such as `EQUI_Animations.xml` or custom template XML files

For the most accurate preview, the active UI folder should include the related texture files and resource XML files used by the selected window.

---

## Visual Preview

The center preview area displays the selected screen or element from the XML.

The preview supports different viewing styles:

- **Layout mode** — emphasizes element boxes, selection, and editability.
- **Preview mode** — attempts to look closer to the in-game UI.
- **Hybrid mode** — combines visual rendering with editor labels/outlines.

The preview can render many common EQ UI elements, including:

- Screens
- Pages
- TabBoxes
- Labels
- Buttons
- Gauges
- Inventory slots
- Static animations
- Layout boxes
- Window/frame backgrounds

<img width="300" height="380" alt="image" src="https://github.com/user-attachments/assets/7c0355db-dd41-4f4b-a5b3-ec1602cf33bc" /> <img width="300" height="380" alt="image" src="https://github.com/user-attachments/assets/4d732bbc-9ef5-45a0-a283-f4d809e82bc1" /> <img width="300" height="380" alt="image" src="https://github.com/user-attachments/assets/d79508c8-d38a-4e00-a348-5678180fdfdd" />




---

## XML Tree

The XML tree shows the structure of the loaded XML file. Selecting an element in the tree also selects it in the editor and preview.

The tree is useful for:

- finding specific XML elements
- selecting elements that are hard to click in the preview
- navigating nested screens, pages, and layout boxes
- understanding the structure of the file

<img width="312" height="645" alt="image" src="https://github.com/user-attachments/assets/491c245d-4d77-43e8-bff4-04bd10e8def0" />

---

## Editor Tab

The **Editor** tab is the main selected-element editing area.

It shows the currently selected element and common editable properties such as:

- item name
- ScreenID
- position
- size
- anchor offsets
- text
- font
- text color
- visibility

It also includes quick actions for:

- renaming an element and updating references
- duplicating an element with a unique name
- hiding/showing XML elements
- commenting selected XML

<img width="418" height="807" alt="image" src="https://github.com/user-attachments/assets/13468444-ab6f-43c3-bd7f-2c6684b07354" />

---

## Pieces / References Tab

The **Pieces / References** tab shows how elements are connected through `Pieces` and `Pages`.

This tab helps answer questions such as:

- What parent includes this element?
- What children does this screen or page contain?
- Is a `Pieces` reference missing?
- Is an element unused?
- Are there duplicate item names?
- What order are pieces drawn or laid out in?

Main features include:

- selected parent pieces table
- reference/diagnostic results table
- find references
- find missing pieces
- find duplicate item names
- find unused elements
- add a selected element to a parent’s `Pieces`
- move an element definition into a target parent
- move pieces up/down in order

The tables in this tab are vertically resizable.

---

## Layout Tools Tab

The **Layout Tools** tab is for editing multiple selected elements at once.

It includes tools for:

- moving selected elements by X/Y deltas
- resizing selected elements
- aligning left/right/top/bottom
- distributing horizontally or vertically
- matching width, height, or full size
- copying and pasting position/size
- scaling selected elements
- applying font or text color to multiple elements
- changing anchor offsets in bulk

This tab is most useful when working with groups of labels, buttons, slots, gauges, or stat rows.

<img width="530" height="615" alt="image" src="https://github.com/user-attachments/assets/6e2dc0db-2afc-46d6-9fa5-3a420e4ef025" />

---

## Resources / Templates Tab

The **Resources / Templates** tab shows how the selected element resolves templates, animations, and texture files.

It can show information about:

- `DrawTemplate`
- `WindowDrawTemplate`
- `ButtonDrawTemplate`
- `GaugeDrawTemplate`
- `Ui2DAnimation`
- `TextureInfo`
- template parts
- texture files
- render plans
- fallback rendering warnings

This tab also includes a **Resource XML** view. Double-clicking a template, animation, or template part can show the XML definition for that resource.

<img width="521" height="1051" alt="image" src="https://github.com/user-attachments/assets/12cba61f-261a-403d-b9bd-52c583fc7b35" />

---

## Diagnostics Tab

The **Diagnostics** tab provides quick access to checks that help find problems in the current XML file.

Common checks include:

- missing `Pieces` or `Pages` references
- duplicate item names
- duplicate ScreenIDs
- unused elements
- unresolved templates
- missing texture references
- render warnings

Some diagnostic results are shown in the Pieces / References results table, where rows can be double-clicked to select the related element.

> **Screenshot placeholder:** Diagnostics tab showing structure checks and warning summaries.

---

## XML Editor Tab

The **XML Editor** tab provides raw XML editing inside the program.

Features include:

- line numbers
- horizontal scrolling for long lines
- jump-to-selected XML behavior
- apply XML changes
- refresh XML from the current model

Line numbers are intended to follow hard XML line breaks, not soft-wrapped display lines.

<img width="794" height="634" alt="image" src="https://github.com/user-attachments/assets/591fe335-ee3d-492a-94ee-c587d5fe6461" />

---

## Preview Rendering Features

EQUI Editor includes several EQ-aware preview features:

### Window and Frame Rendering

The editor attempts to render window backgrounds, frames, borders, title areas, and client regions based on available draw templates.

### Button Rendering

Buttons can use normal, pressed, flyby, disabled, and decal template parts where those resources are available.

### Gauge Rendering

Gauges support background/fill rendering and tint handling where the XML provides usable gauge templates.

### Inventory Slot Rendering

Inventory slots can show a closer approximation of EQ item slot backgrounds and frames when templates are resolved.

### TabBox and Page Rendering

Tabbed windows can show active pages, tab headers, and page content. Clicking tab headers in preview mode can switch the active page.

### Layout Box Rendering

The editor supports common layout containers such as:

- `TileLayoutBox`
- `VerticalLayoutBox`
- `HorizontalLayoutBox`

Spacing, secondary spacing, pieces order, and nested pieces are considered where possible.

### Anchor and AutoStretch Handling

The preview attempts to interpret:

- `AutoStretch`
- `RelativePosition`
- `LeftAnchorOffset`
- `TopAnchorOffset`
- `RightAnchorOffset`
- `BottomAnchorOffset`
- anchor direction flags

This helps with resizable windows and controls that are positioned relative to their parent.

---

## Smart XML Features

EQUI Editor includes helper tools to make XML editing safer.

Main smart XML features include:

- rename an element and update references
- duplicate an element with a unique name
- find all references to an element
- find missing references
- find duplicate item names
- find unused elements
- add an element to a parent’s `Pieces`
- reorder `Pieces` or `Pages`
- hide/show/comment selected elements

These tools are intended to reduce common mistakes such as renaming a screen but forgetting to update its parent `Pieces` reference.

---

## Bulk Editing Features

Bulk editing tools operate on multiple selected elements.

Main bulk tools include:

- move
- resize
- align
- distribute
- match size
- copy/paste position and size
- scale
- change font
- change text color
- change anchor offsets
- hide/show/comment selected elements

These tools are useful for layout cleanup and repetitive UI adjustments.

---

## Working With Resource Files

Many EQ UI elements reference resources defined outside the current XML file.

Examples include:

- button templates
- window draw templates
- gauge templates
- texture definitions
- animation frame definitions

EQUI Editor attempts to resolve these from the current UI folder and available resource files.

If a template is found but has no direct texture file, it may be shown as an XML template/container rather than a missing file.

<img width="800" height="778" alt="image" src="https://github.com/user-attachments/assets/c463b93c-c5e6-49c0-bc96-c285cd45f709" />

---

## Known Limitations

EQUI Editor is an approximation of the EverQuest UI client. Some behavior is still best-effort.

Known limitations include:

- not all client-rendered controls can be simulated
- some resource/template behavior may differ from the game client
- some runtime window positions come from character `.ini` files rather than XML
- exact texture tiling/stretching may differ from in-game rendering
- map canvas rendering is not fully reproducible from XML alone
- project-wide cross-file editing is still limited

---

## Summary

EQUI Editor is intended to make EverQuest UI XML editing easier by combining visual preview, XML editing, resource tracing, reference repair, and bulk layout tools in one place.

It is most useful for:

- understanding complex UI XML files
- adjusting layout and positioning
- fixing broken references
- investigating templates and textures
- editing groups of controls
- preparing custom UI files for in-game testing
