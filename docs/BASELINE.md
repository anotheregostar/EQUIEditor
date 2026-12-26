# Verification baseline — October 24, 2026

## October 28 follow-up — live cache state and resource ownership

Nine new hidden-window cases bring the regression runner to 44 scenarios. They cover ordinary property/layout rename, live report identity, resolved pixels/negative caches and file trace, duplicate/comment/removal lookup updates, history/save/reload, ordinary cycle repair, foreign/mixed/detached targets and Pieces/comment rows, opening an owning file, and detaching the previous document observer. Fixtures and generated one-pixel PNGs stay under ignored Tests/bin; no live game files are used. The save fixture initially omitted Location/Size on a TextureInfo (classified as visual by current validation), triggering the real save confirmation. The fixture was completed, and a pre-save assertion now prevents an unintended dialog. A later undo expectation was corrected to include the intentionally missing-texture intermediate history step.

Final verification: `dotnet run --project Tests/EQUIEditor.RegressionTests.csproj --no-restore` passes **44 scenarios, zero failures**. Explicit Debug and Release builds with `--no-restore` both succeed with zero warnings/errors. The changes refresh active XML derived state, exclude its disk snapshot from resource lookups/reports and protect foreign inspection. They do not validate game rendering, complete a shared layout/validation resolver, watch external file changes, or repair Save As folder context. Visible source-navigation prompts, native keyboard input and both-theme presentation remain manual checks. Prior implementation baselines below retain their historical counts.

## October 28 follow-up — bounded reference traversal

The next improvement guards the identified recursive layout/size/hierarchy/texture paths with ReferenceTraversal. The full Windows regression command is `dotnet run --project Tests/EQUIEditor.RegressionTests.csproj --no-restore`. It now passes **35 scenarios, zero failures**, comprising the previous 18 scenarios and 17 traversal cases in child processes with 30-second timeouts. All six legacy self-tests are still invoked through the existing scenario.

New checks cover direct and indirect cycles, missing-size/tab cycles, tile/linear layout children, deep acyclic layout/size/image/file chains, explicit visit budgets and warning caps, shared definitions, a 30-layer shared graph, texture fallback/cache recovery, and actual hidden-window load/selection/Validation/notice lifecycle. Five bundled samples retain their expected counts (2, 4, 2, 3, 4 by the table below) with no traversal warnings. Cycle probes verify that XML is unchanged. The initial shared-definition fixture used Pages, which intentionally select one active page; it was corrected to use shared Screen definitions so it tests shared-reference behavior independently of page selection.

Final verification: Debug and Release builds (`dotnet build EQUILayoutStudio.csproj -c Debug --no-restore` and the corresponding Release command) both succeed with zero warnings and zero errors. The final window-cycle case additionally confirms the warning disappears after repairing XML through the real Apply handler and after loading a clean file. Documentation links and git diff whitespace checks pass.

Traversal defaults are 128 active elements and 10,000 visits per traversal, with up to 50 traversal diagnostics displayed. A cycle/limit skips the affected branch and explicitly marks incomplete inspection. Size inference caches only valid per-preview results; image results affected by a traversal cut are not published as authoritative cache entries. This is reliability protection, not validation of game layout rules. Limits can intentionally truncate unusually deep/large valid inputs. Other recursion paths and allocation hardening are not claimed fixed.

The runner tests hidden WPF handlers and notice state, not visible keyboard/dialog interaction or screenshot fidelity. No live game files, in-game comparison, commit or push is involved. The first-step baseline below remains historical evidence; current test counts supersede its initial 18-scenario count.

## October 28 implementation verification

The first improvement protects unapplied XML text. `dotnet run --project Tests/EQUIEditor.RegressionTests.csproj --no-restore` passed **18 scenarios, zero failures**, including a call to all six original self-tests. The repository runner uses hidden WPF windows and disposable copies; it verifies real Save/export output, invalid/empty input, pending/title state, selection/automatic refresh, visual mutation guards, theme buffer/FlowDocument retention, Apply failure rollback, document undo/redo/index ownership and navigation Save/Discard/Cancel decision logic. Fixtures, logs and settings stay under ignored Tests/bin.

`dotnet build EQUILayoutStudio.csproj -c Debug --no-restore` and `dotnet build EQUILayoutStudio.csproj -c Release --no-restore` pass with zero warnings/errors. The runner's initial ordinary dotnet run also restored the new project successfully. A test initially assumed programmatic TextRange replacement in a hidden window created native keyboard undo history; it did not. That assertion was removed, and the narrower FlowDocument-preservation check passes. Actual native keyboard routing/undo, file-dialog clicks, message-box interactions and visible layout remain manual checks. No new in-game or renderer-fidelity verification was performed.

The initial audit and results below are retained unchanged as historical evidence. Current code now differs from `2f2fa59`; see the Unreleased change log, current development guide and K01/K02/K14 implementation notes. Generated bin/obj are now ignored. No commit/push is implied by this local verification record.

## Scope and history

Local HEAD: `2f2fa59`, 3.0.4. Working tree initially clean; main was behind cached origin/main by one commit. Cached `d6bff90` was inspected without checkout/merge/fetch: it adds only README.md (feature overview/screenshots/limitations), absent from local HEAD. It was not copied over history. Local history has two commits; most evolution is in Change Log.md, not independently reviewable implementation commits. Historical fix claims are not current verification.

Reviewed app/project files, every service/model, MainWindow subsystems/workflows, XAML structure/theme/event wiring, five XML samples, assets inventory, existing docs, batch helper, GPL license and available history. This is broad source review, not proof of every branch, codec edge case or game rule. Production code was unchanged.

## Builds executed

Windows x64, SDK 9.0.305, installed .NET 8 desktop runtime.

```text
dotnet build -c Debug -p:NuGetAudit=false
Restore succeeded; build succeeded: 0 warnings, 0 errors.

dotnet publish EQUILayoutStudio.csproj -c Release --no-restore --self-contained false -o bin/Release/publish -p:NuGetAudit=false
Succeeded; EXE/DLL/runtime/dependency files and PDB generated.
```

Initial restricted build failed during SDK user-profile initialization; approved normal-access build succeeded. SDK first-use output included development-certificate installation. Restricted dotnet --info returned an access error during workload/service queries after printing SDK/runtime inventory. These were environment failures, not application compile failures. NuGetAudit was disabled for baseline commands; no dependency-security result is claimed.

A temporary harness path was unavailable across execution contexts. It was recreated in the workspace with source stored outside normal .cs globbing, then successfully run after adding its missing System.IO import. The temporary harness was removed. These harness/environment corrections did not change application code.

## Existing self-tests: 6 passed, 0 failed

QaSelfTestService.RunAll was called through a separate .NET 8 Windows console harness referencing the unchanged Debug DLL. Passed: folders writable; valid sample parses/produces geometry; broken sample triggers findings; create adds Location/Size/Pieces; duplicate leaf has unique identifiers/reference; numeric location/size setters round-trip.

These are assertion tests of models/helpers, not screenshots. No test project/CI suite exists. Save/undo/editor synchronization, real resource packages, decoders and frame geometry are not covered by those six tests.

## Bundled files checked

Each was loaded with EqXmlInspector.LoadDocument, resolved through FindDefaultPreviewRoot/GetVisualElements, and validated without changing the file.

| Fixture | Parsed | Visual rows | Errors | Warnings |
| --- | --- | ---: | ---: | ---: |
| EQUI_QA_Broken.xml | Yes | 2 | 5 | 3 |
| EQUI_QA_Valid.xml | Yes | 4 | 0 | 0 |
| EQUI_RealTexture_Test.xml | Yes | 2 | 0 | 3 |
| EQUI_SelectorWnd_Minimal.xml | Yes | 3 | 0 | 0 |
| EQUI_TextureTemplate_Test.xml | Yes | 4 | 0 | 3 |

Visual rows mean computed geometry, not painted pixels. Broken XML is deliberately semantically invalid but well-formed. TextureTemplate_Test references external art not shipped; parsing is not proof of art loading.

## Executed characterization probes

These observations expose defects; they are not a permanent passing regression suite.

| Input/action | Result |
| --- | --- |
| Page Old; Pieces and Pages both Page:Old; SetItemName New | Pieces=New; Pages=Page:Old. |
| Duplicate Screen with nested Label item=Child | Two Label definitions retain Child. |
| Label Location=(10,20), left/top offsets=(30,40), OffsetLocation(+5,+5) | Preview remains (30,40). |
| Same referenced Label with Visible=false | Still emitted. |
| Page Pieces=Missing | Zero validation Errors. |
| Declaration + external DOCTYPE + comment + single quotes; disk load/save DisableFormatting | DOCTYPE absent after load; serialized text differs; comment retained; external DTD not fetched. |
| Synthetic default/custom EQUI_btmpkd.xml defines WDT_StandardSolid; extensionless include cycle plus missing.xml | Seven files loaded once; one missing include; candidates default,custom. Include recursion terminates. |
| Active Screen references External Label in discovered EQUI_External.xml | Label exists in resource document; active preview contains only Screen; validator reports one Error. |

The WDT test is synthetic, not validation of real EverQuest definitions. Cyclic layout and texture-file trace probes were not intentionally executed: missing traversal guards were established by source inspection, and stack exhaustion could terminate a process. Include-cycle safety is a separate verified path.

## Desktop inspection

Launched Debug EQUIEditor.exe using the Windows computer-use skill. Inspected startup screenshot/accessibility: three panes, floating visual tools, file header, inspector tabs and utility drawer. Light startup was readable at observed size. An Open action was attempted; later interaction encountered minimized/changed state and detected user input. No sample GUI workflow completion is claimed, and further input was stopped. No live game files were edited/saved/deleted.

Inspection used the [computer-use skill](C:/Users/Brian/.codex/plugins/cache/openai-bundled/computer-use/26.1016.51333/skills/computer-use/SKILL.md). No other app was operated for this review.

## Unverified and remaining

- Full GUI open/edit/drag/resize/undo/Apply/save/reload, native RichTextBox shortcuts and selection synchronization.
- Dark switching, popup/context menus, headers, late tab content and inactive tree selection.
- DDS/TGA correctness across formats, double-crop behavior, DPI/fonts, reference image comparisons, native frame fidelity.
- Real WDT/default/custom package and Map Window pair; all in-game behavior and runtime INI effects.
- Published-binary GUI, self-contained build, installer/signing, clean-machine deployment.
- Remote state beyond cached refs. No fetch/merge/commit/push performed.

Generated bin/ and obj/ remain untracked, including executable-relative runtime folders from startup. Temporary harness removed. Stage documentation explicitly rather than adding generated outputs.
