# EQUI Layout Studio v0.16 QA / Release Candidate Test Plan

v0.16 is a Phase 1 stabilization build. It adds an internal QA self-test runner and sample QA XML files so the core XML logic can be checked repeatedly.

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

The build includes these sample files:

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
