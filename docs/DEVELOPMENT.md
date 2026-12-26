# Development, debugging and packaging

## Prerequisites

Windows is required for desktop execution. Use a .NET SDK capable of targeting .NET 8/WPF, optionally Visual Studio with the .NET desktop workload. There is one project, no solution and no explicit third-party NuGet package dependencies. SDK framework reference packs can still require downloads. Framework-dependent deployments require the .NET 8 Windows Desktop Runtime. These are project requirements, not a statement of current vendor support lifetimes.

## Build and run

From the repository root in PowerShell:

```powershell
git status --short --branch
dotnet restore EQUILayoutStudio.csproj
dotnet build EQUILayoutStudio.csproj -c Debug --no-restore
dotnet run --project EQUILayoutStudio.csproj --no-build
```

The commands inspect changes, restore build references, compile, and launch Debug. The October 24 baseline used Windows x64 and SDK 9.0.305: Debug passed with zero warnings/errors. The audit build set `-p:NuGetAudit=false`; it was compilation verification, not a security audit. Normal commands above leave SDK audit defaults unchanged. See [BASELINE](BASELINE.md).

Open EQUILayoutStudio.csproj directly in Visual Studio. Useful breakpoints are LoadFile, ApplyXmlEditor_Click, FinishElementDrag/FinishResize, RebuildElementLookupIndexes, SaveCurrentFile, GetVisualElements and the render-plan builders. Inspect the owning XDocument of selected elements when debugging resource-report selection.

Generated bin/ and obj/ are now ignored. The main project excludes Tests/**/*.cs so the Windows regression runner and its generated sources are not compiled into the app. Preserve this isolation when adding projects; do not commit personal runtime settings/logs/backups.

`clean_restore_build.bat` removes bin/obj recursively, restores, builds Debug, then pauses. It does not stop after failed restore. Runtime data beside a bin executable can be deleted with bin, so preserve needed settings/backups/exports before using this helper. Ordinary incremental builds are preferable for routine changes.

## Runtime storage and settings

AppPaths uses AppContext.BaseDirectory for settings/, logs/, backups/ and exports/. Startup creates these folders. Settings JSON stores LastOpenedFile, RecentFiles (maximum 12), PreserveFormattingOnSave and ExpandTreeOnLoad; the last flag is not consumed by BuildTree. Last file is a startup status hint rather than automatic reopen. Theme, texture-folder override and workspace/window layout are not persisted.

Logger appends to logs/editor.log with host-local timestamps, suppressing logging failures; there is no rotation. Settings failures log and return defaults or stop saving. Startup/unhandled errors try to write EQUIEditor_startup_error.txt beside the executable and display a dialog. Global dispatcher errors terminate the application. Protected installation paths need a different writable-storage policy or explicit portable-mode requirements.

## Existing tests

As of October 28, run the repository Windows/STA integration runner:

```powershell
dotnet run --project Tests/EQUIEditor.RegressionTests.csproj
```

It calls the original six self-tests and exercises real WPF handlers in hidden windows against generated copied XML. It checks pending state, save/export output, invalid/empty input, history/index rebinding, mutation guards, theme buffer/FlowDocument preservation, failure rollback and Save/Discard/Cancel navigation decisions. Fixtures/settings/backups/exports stay under Tests/bin. It uses reflection to reach existing private handlers; method renames must update the runner. No GUI click-through, file-dialog automation or game-fidelity claim follows from these integration checks.

The runner also executes 17 traversal cases in separate processes, each with a 30-second timeout. This keeps stack crashes/hangs isolated from the parent suite. The full suite currently has 44 scenarios, including the six original self-tests through one scenario. For a focused case, run `dotnet run --project Tests/EQUIEditor.RegressionTests.csproj -- --traversal-case layout-self` (other case names are listed in TraversalRegressionCases.cs). The child cases cover layout/size/tab/container cycles, deep acyclic chains, shared definitions/graphs, work limits, image/file chains, valid fallback/cache recovery, baseline sample counts and hidden-window warning lifecycle.

ResourceEditingRegressionCases adds nine hidden-window cases for ordinary property/layout rename, live resource report identities, positive/negative texture pixels and traces, history/save/reload, duplicate/comment/removal lookup invalidation, reference-cycle repair, blocked foreign/mixed/detached selections and Pieces/comment rows, owning-file opening and observer detachment. Foreign resources are read-only in the inspector; use Open source XML to edit. That navigation retains the normal Save/Discard/Cancel protection. Visible dialog clicks, keyboard shortcuts and both-theme layout still require manual checks.

An incomplete-inspection notice means a cyclic or over-budget branch was skipped. Inspect Validation for ReferenceCycle, ReferenceDepthLimit or ReferenceWorkLimit and the reference chain. Current defaults are 128 active elements, 10,000 visits per traversal and at most 50 displayed traversal rows. Very large/deep valid files may therefore be partially inspected; the XML is not rewritten. Layout and inferred-size traversals have separate budgets, and size caches are scoped to one preview. Ordinary active XML edits invalidate resolved images and texture traversal issues before their next use. Raw decoded bitmap files remain cached until the texture context is rebuilt; this is not external disk-file watching.

There is no Microsoft.NET.Test.Sdk dependency; the regression project is a console runner, so use dotnet run rather than dotnet test. Tools > Run QA Self-Test still writes two sample files beside the executable, runs its original six checks, and writes logs/qa_self_test_TIMESTAMP.txt. The report header now derives its version from the application assembly. “Parses and previews” constructs geometry, not pixels.

For isolated execution, create a temporary console project outside the source tree, target net8.0-windows, enable UseWPF, and Reference the built EQUIEditor.dll. A minimal program is:

```csharp
using System;
using EQUILayoutStudio.Services;
var run = QaSelfTestService.RunAll();
foreach (var result in run.Results)
    Console.WriteLine($"{result.Name}: {result.Passed} {result.Details}");
Console.WriteLine(run.Summary);
return run.AllPassed ? 0 : 1;
```

This does not invoke WriteSampleFiles; folder tests write under the harness executable's directory. The October 24 audit used this approach plus synthetic probes, then removed its temporary harness. The October 28 repository runner supersedes that temporary harness for ongoing editing regressions. See [QA_TEST_PLAN](QA_TEST_PLAN.md).

## Copied game files and debugging fidelity

Use a copied UI folder. Open XML establishes include/default discovery. Textures chooses an image folder; it does not load every XML definition from an unrelated folder. Keep default/custom sibling relationships when testing precedence. XML Editor now shows pending text and the title's unsaved marker. Apply updates preview/model; Save/Save As/export also apply valid text first. Invalid text is retained with an error and no file write. Visual mutations pause until Apply or confirmed Refresh discard. Open/reload/close/backup restore offer Save/Discard/Cancel. Review saved diffs and reload copies before in-game use; lexical preservation and non-atomic saves remain separate issues.

For rendering reports record app commit, client/UI version, XML/includes/art, active target/page, preview mode, bounds, DPI/UI scale, runtime INI context and in-game screenshot. Distinguish missing resources from unsupported rendering of resources already found. A production Map Window/default/custom fixture set is absent.

## Publish

```powershell
dotnet publish EQUILayoutStudio.csproj -c Release --no-restore --self-contained false -o bin/Release/publish
```

This builds optimized binaries and assembles a framework-dependent deployment folder. The audit ran it successfully with NuGetAudit=false. Output includes EXE, DLL, dependency/runtime JSON and PDB. No installer, signing, archive, clean-machine deployment or published-binary GUI test was performed. Self-contained win-x64 packaging is a future option, not verified here.

The project embeds the PNG app icon and uses the ICO as executable icon. It does not declare SampleUI/docs/LICENSE for output/publish copying. Copy desired samples, documentation and GPL license explicitly when preparing a distribution; preserve the sample PNG subfolder. Confirm destination runtime and writable storage before releasing.

## Change standards

Understand callers/ownership before editing. Preserve user work, existing conventions and unknown XML. Prefer incremental fixes with regression fixtures and a working baseline. Centralize shared rules for resolution, geometry, writeback and themes. Verify rendering against game evidence, not only current preview output. Update docs for substantive changes and distinguish compilation/model/UI/in-game verification in reports.
