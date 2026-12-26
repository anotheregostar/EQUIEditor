# EQUI Editor 3.0.40 baseline reconciliation

Date: December 25, 2026 (Pacific local date). The original working folders were left unchanged.

## Source provenance

- Prior GitHub main: `d6bff90b44ba2a97bd9d0eb6cdf5301cb2ecf1c3` (3.0.4).
- Recovered 3.0.39 source checkpoint: `6f18329467157b5700d972501a31d2c5e96a4899`. All 48 source/asset/sample/document files present in the unversioned newer project were copied and SHA-256 verified; retained the pre-existing repository license and changelog. No binary build outputs, settings or game files were included.
- Separate local safety and regression checkpoint: `1dd8a56d3a723f286b80dbb9631383da6265e19c`. Seven modified and fifteen new files, including the XML edit buffer, bounded reference traversal, resource ownership/cache protections and 44 regression scenarios. Both checkpoint branches were independently pushed and verified.
- Merged in an isolated worktree, retaining 3.0.39 tab/frame, titlebar, anchor/style and texture-preview behavior. Resolved four overlapping source hunks: retain root titlebar geometry and pass traversal diagnostics; combine path cycle/budget guards with shallower/direct placement (skip already emitted equal-depth/deeper repeated instances, so shared-definition graphs remain bounded). Both parents remain recoverable.

## Verification performed

- .NET SDK 9.0.305 on Windows; targets net8.0-windows.
- Final Debug and Release builds succeeded; no warnings/errors reported.
- Framework-dependent Release publish succeeded; actual published executable file version 3.0.40.0, WPF main window displayed EQUI Editor 3.0.40 - No file, graceful exit succeeded, no startup-error report.
- Console STA regression suite: **49 passed, zero failed**. Includes six legacy self-tests within one scenario, pending/invalid XML save and export, history, undo/redo, resource identity and ownership, cache invalidation and actual texture pixels, subprocess-isolated cycle/depth/budget cases and bundled geometry.
- Five added regression scenarios cover version labels; explicit shallower/direct placement and single root titlebar offset; synthetic tab chrome source crops (4-pixel fixed rails, 12/14-pixel top caps and 74-pixel stretch region at a 100-pixel width, selected bottom open); no duplicate Y=22 TabBox page offset; tri-state anchor/style edits, pending text protection, save/reload, undo/redo.
- Original recovered source and old changed files were hash-verified unchanged after the work.

Reproduce:

```powershell
dotnet build EQUILayoutStudio.csproj -c Debug
dotnet run --project Tests/EQUIEditor.RegressionTests.csproj -c Release --no-launch-profile
dotnet publish EQUILayoutStudio.csproj -c Release --self-contained false -o bin/Release/publish
```

## Scope and remaining manual verification

This is a source and Windows baseline, not a guarantee of in-game fidelity. Tests cover synthetic and bundled fixtures using hidden WPF windows and actual handlers, not a live game UI. Full manual keyboard/drag/resize/dialog tests, both-theme visual inspection, copied real UI folders with complete assets, and in-game fidelity remain open. Earlier QA/architecture/known-issues documents retain their historical observations; consult this record for the current baseline. Keep the preview and safe editing regressions as gates for the next optional workspace UI redesign.
