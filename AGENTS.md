# EQUI Editor agent guide

EQUI Editor visually inspects and edits EverQuest UI XML. Current source version is 3.0.40; assembly/root namespace remain `EQUIEditor` / `EQUILayoutStudio`. It is C# with WPF on `net8.0-windows`, with Windows Forms dialogs and no explicit third-party package references.

## Start here

- Inspect `git status` and relevant source before editing. Never overwrite user work or reset branches without authorization.
- Read [architecture](docs/ARCHITECTURE.md), [development](docs/DEVELOPMENT.md), [EverQuest rules and limitations](docs/EVERQUEST_UI.md), and [known issues](docs/KNOWN_ISSUES.md).
- The [review](docs/REVIEW.md), [features](docs/FEATURES.md), [baseline](docs/BASELINE.md), [QA plan](docs/QA_TEST_PLAN.md), and [roadmap](docs/ROADMAP.md) record the October 24, 2026 audit. Findings describe local commit `2f2fa59`, not necessarily later revisions.

## Essential architecture

- `App.xaml.cs`: startup, paths, exception reporting, main window.
- `MainWindow.xaml` / `.cs`: interface and most application logic, including persistence, commands, rendering, resource indexes, texture decoding, and theme switching.
- `Services/EqXmlInspector.cs`: XML properties/mutations, local reference lookup, layout interpretation, validation.
- `Services/XmlEditBuffer.cs`: pending text tracking and safe candidate parsing. Save applies valid text; visual mutations pause until text is applied/discarded. Never bypass this boundary.
- `Services/ReferenceTraversal.cs`: path-based cycle checks and depth/visit budgets for layout, size inference, hierarchy and texture tracing. Repeated references on separate paths are not cycles. Retain warning propagation and subprocess tests when changing recursion.
- `Services/UiProjectResourceService.cs`: included/default/sibling XML discovery, merged resource copies with source paths.
- `Services/SettingsService.cs`, `AppPaths.cs`, `Logger.cs`, `QaSelfTestService.cs`: configuration, portable folders, logging, six self-tests.
- `Models/`: element identities, geometry, render plans, diagnostic/table rows. `SampleUI/`: five XML examples and one PNG. `Assets/`: app icons.

The active `XDocument`, raw XML editor text, merged resource copies, and cached indexes are separate representations. **Do not assume they synchronize automatically.** See known issues before touching any edit path. Resource copies are not independently persisted. The preview is an approximation, not an authoritative EverQuest renderer.

Active XDocument changes invalidate derived lookups/images through the window's observer; refresh only after complete mutations. Resource reports overlay live active nodes and exclude its disk snapshot. Keep foreign inspection read-only: snapshot-based commands check selection and explicit target ownership. Pass non-selection mutation targets (Pieces/comment rows and destination containers) to `SaveUndoSnapshot`; open an owning XML through the unsaved-change guard before editing it. Preserve observer rebinding on document replacement.

## Build and verification

From the repository root in PowerShell:

```powershell
dotnet restore EQUILayoutStudio.csproj
dotnet build EQUILayoutStudio.csproj -c Debug --no-restore
dotnet run --project EQUILayoutStudio.csproj --no-build
```

Use Windows and a .NET SDK capable of targeting .NET 8/WPF. Baseline SDK was 9.0.305. Run `dotnet run --project Tests/EQUIEditor.RegressionTests.csproj` for the package-free Windows/STA regression runner (including the original six self-tests). Tests use copied fixtures and hidden WPF windows. This is a console runner, not a `dotnet test` project. Main project excludes Tests C# sources; generated bin/obj are ignored. See DEVELOPMENT and QA_TEST_PLAN for remaining manual/game checks.

Traversal crash regressions run in child processes with 30-second timeouts. Default guards allow 128 active elements and 10,000 visits per traversal; warnings identify skipped branches in Validation and the preview header. These bounds can intentionally produce partial inspection of unusually large/deep valid input. They do not establish game rendering fidelity.

## Change standards

- Trace callers and ownership first; favor focused changes, not a rewrite.
- Follow existing file-scoped namespaces, nullable annotations, explicit imports, and model conventions. Keep shared rules in services rather than adding more window-specific copies.
- Preserve unknown XML, comments, definition order, namespaces, declaration/encoding, whitespace, and references. Existing Preserve Formatting is not a byte-preservation guarantee. Never normalize or rewrite unrelated definitions as a side effect.
- Test rename, delete, duplicate, undo/redo, editor Apply, save/reload, and affected resource/layout paths on copied fixtures. Add practical regression coverage for fixes; verify visual fidelity against game evidence, not only current preview output.
- Treat `Pieces`/`Pages` ownership separately from physical XML nesting; anchors can override Location/Size. Default/custom precedence and resource provenance matter.
- Keep editor theme resources distinct from game preview appearance. Exercise menus, tree selections, tables, context menus, and lazy tabs in both themes.
- Update documentation when architecture or behavior changes. State what remains unverified.

## Approval explanations

Do not request unnecessary approvals. When approval is required, explain in plain English what action is proposed, why it supports the request, affected files/apps/services, what will change, risks, and the alternative if declined. Keep this approximately 3–6 concise sentences; explain technical commands too. Never relax security restrictions to avoid approval.
