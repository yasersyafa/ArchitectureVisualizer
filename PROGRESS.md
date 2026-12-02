# Architecture Visualizer implementation progress

## Baseline and scope

- Implementation branch `hand/f4a96c9e2a5db/t3-a1`, starting at `175b8b4cfc7beb10fd84378ffd580d9b0925104a`. The starting worktree was clean.
- The worktree lacked `PRD.md` and `TDD.md`. Both were read from `/Users/janeismine/Desktop/ArchitectureVisualizer` as source input. Repository guidance came from `docs/ARCHITECTURE.md` and the embedded package README. No applicable `AGENTS.md` was found.
- The embedded UPM package `Packages/com.architecturevisualizer.core` already supplies six Editor-only assemblies, an engine-independent Core boundary, and a UI Toolkit window with a Core smoke button. Keep that package layout and the existing menu at **Tools > Architecture Visualizer > Open Window**. The specs propose an Assets layout and an Architecture Explorer menu. The existing name and layout govern this implementation.
- Core holds `NodeKind`. Its unused `UnityEngine` import conflicts with the declared no-engine boundary and warrants a compile check. The remaining Analysis, Metrics, Diagnostics, and Infrastructure folders are scaffolding. There is no semantic analyzer, graph implementation, asmref, custom compiler response file, or committed test assembly.
- The project pins Unity `6000.3.19f1`, uses URP 17.3.0 and Input System 1.19.0, and declares the Unity Test Framework 1.6.0 and Pipeline 1.0.1. `SampleScene` is the configured scene. The only installed Editor found so far is `6000.6.8f1`. Use a scratch copy for checks to avoid project upgrades or generated files in the worktree. Target-version checks remain pending if the pinned Editor is unavailable.
- Follow PRD §11 and TDD §13 in order. The current scope is Milestone 3, approved by the operator after the Milestone 2 checkpoints.

## Ordered roadmap

| Milestone | Completion criteria and concrete checks |
| --- | --- |
| **1. Foundation and compatibility** | **1a.** Inventory the existing package, compiler settings, Editor boundaries, and window. Commit this plan before editing code. Parse every package asmdef, resolve its references, and prove the Core source compiles with no Unity dependency. **1b.** Run a synthetic Roslyn fixture through public semantic APIs. Assert a field of an aliased type binds from A to the intended B despite a duplicate short name, reports the source path and one-based location, respects defines, and reports an unresolved field explicitly. Document the dependency and its integration limit. **1c.** Load the existing window and USS, invoke its Core smoke action, and prove that a UI Toolkit element can generate directed geometry using the public drawing API. Compile and run the smoke on pinned Unity 6000.3.19f1 when available. Record fallback-version evidence separately. |
| **2. Core graph** | Capture Unity compilation context with supported APIs and feed a real Assets scan into one immutable snapshot. Render Script, then Class views, with incoming and outgoing evidence and source navigation. Assert fixture A → B, deduplicated relationship and occurrence counts, partial-type target ambiguity, unresolved diagnostics, deterministic layout, and source location. In Unity, scan, pan, zoom, fit, drag, select an edge, and open its source. Covers AC-01 and AC-02 and the graph interaction part of AC-06. |
| **3. Architecture views** | Project Folder, Namespace, and Assembly from the same snapshot. Fixture checks cover segment-aware depth and drill-down, internal edges, global namespace, and assembly GUID, asmref, predefined, and declared-versus-observed references. In Unity, switch across all five views without a rescan and exercise search, filters, direction, and bounded traversal. Apply the P0 gates AC-03 through AC-06 and verify the editor/player boundary from AC-10. |
| **4. Diagnostics and Unity classifications** | Test SCCs, aggregate-only cycles, disconnected nodes, Ca/Ce and undefined instability, and opt-in directed rules. Test Unity-specific classifications against resolved API symbols. Inspect diagnostics and scope in Unity. Covers AC-07. |
| **5. Lifecycle, exports, and P1 verification** | Verify canceled and superseded scans preserve the last valid result. Test cache recovery, define/source invalidation and reverse dependents. Validate deterministic JSON, Mermaid, DOT and CSV against scoped fixtures. Measure scan and canvas responsiveness on this project. Run the Edit Mode suite, verify editor-only build isolation, and document usage and limits. Covers AC-08 through AC-11. |
| **6. Optional analyzers and UI polish** | Add pattern analyzers independently, with paired confirmed, inferred, and unresolved fixtures and event-role checks. Verify minimap, multi-selection, alternate layout, and saved positions independently on a real graph. |

## Milestone 1 execution order

1. Establish baseline compile and architecture evidence. Fix any foundation compile blocker at the owning package assembly. Verify and locally checkpoint this slice.
2. Prove a minimal semantic relationship with a repeatable C# fixture outside the Unity import pipeline. Evaluate the public Microsoft Roslyn NuGet distribution independently of Unity's bundled compiler. Keep Unity package and project configuration out of dependency experiments. Checkpoint the fixture and compatibility evidence after the checks.
3. Smoke the existing window and public UI Toolkit drawing path on an isolated project copy. Record exact commands, exit codes, and unmet target-version criteria here. Locally commit this record.

## Milestone 1 evidence

- Plan committed first in `43f74a9fbb0379342bea00b302cb2ba89f81db1d`.
- **1a passed.** The six package asmdefs are Editor-only, their GUID references resolve, the graph is acyclic, and Core, Diagnostics, and Metrics declare no engine references. A standalone compile reproduced the unused `UnityEngine` import error in Core. Removing that import in `e55c8ba07f6e1ab66c4199ec5f625301cb6f9e42` let the same source compile without Unity references.
- **1b passed for the standalone compatibility probe.** `438bebb404d6fe632780f0d8dedc0f6d42aeb2e0` adds a .NET 8 probe using Microsoft's `Microsoft.CodeAnalysis.CSharp` NuGet package at 4.3.1. The fixture uses C# 9 source, a separate referenced compilation, and a preprocessor symbol. It covers named field types and reports unresolved named types with evidence. Unity ignores `Tools~` during package import. The probe is a candidate for an out-of-process analyzer. Roslyn hosting and Unity compilation context integration are still unverified and must precede the real project scan in Milestone 2. A managed plugin or Unity package dependency requires approval before installation if that integration route is chosen. [Microsoft Roslyn package](https://www.nuget.org/packages/Microsoft.CodeAnalysis.CSharp/4.3.1)
- **1c passed on Unity 6000.6.8f1.** `c6b7796f12e02be00fefa315f25b123b77b90b2e` adds the repeatable Editor smoke probe under `Tools~/UnityProbe`. On the scratch copy, the package and probe compiled, the existing menu opened the window, the USS loaded, the smoke button reported Core success, and `Painter2D` saved an arrow as a vector image. Unity's compilation API also showed no package assemblies in the player context. The headless check compiled the canvas callback and exercised the same drawing code using a standalone painter. [Unity UI Toolkit drawing API](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/UIElements.VisualElement-generateVisualContent.html)
- **1c pending on the pinned Editor, perlu cek di Unity.** Unity CLI 1.0.0 listed `6000.6.8f1` as the only installed Editor. Launching `6000.3.19f1` returned exit 6 with `Editor 6000.3.19f1 (x86_64) is not installed`. Compile, menu, USS, Core action, and drawing verification remain open on that version. Visible docking and panel repaint are also unverified because the newer Editor ran with `-nographics`.

### Actual checks

| Command | Outcome |
| --- | --- |
| `python3 "$TMPDIR/av-check-boundaries.py"` | Exit 0 on the baseline. All six asmdefs pass the boundary and reference checks. |
| `python3 "$TMPDIR/av-check-boundaries.py" --check-core-source` | Baseline exit 1 at `NodeKind.cs`. After the fix, exit 0 for the asmdefs and for Core source. |
| `dotnet build AvCoreCheck.csproj -p:NuGetAudit=false` in `$TMPDIR/av-core-check`, SDK 8.0.100, with only the package's `NodeKind.cs` linked | Baseline exit 1 on `CS0246` for `UnityEngine`. |
| `dotnet build AvCoreCheck.csproj -p:NuGetAudit=false --no-restore` in the same scratch project | Exit 0 after the import removal. 0 warnings, 0 errors. |
| `dotnet run --project RoslynProbe.csproj --configuration Release` in `$TMPDIR/av-roslyn-probe` and again in `$TMPDIR/av-roslyn-committed`, SDK 8.0.100 | Both exit 0, including the archive of checkpoint `438bebb`. A binds to `Api.B` through the alias at `Assets/A.cs:6:12`. The unresolved `Unknown` is reported at `Assets/A.cs:8:12` with `CS0246`. Disabling `FEATURE` removes the conditional edge and retains the unresolved field. |
| `unity run "$TMPDIR/av-unity-target" --editor-version 6000.3.19f1 --timeout 120 -- -nographics -logFile "$TMPDIR/av-unity-target.log"` | Exit 6. The pinned Editor is missing. |
| `unity run "$TMPDIR/av-unity" --editor-version 6000.6.8f1 --timeout 200 -- -nographics -logFile "$TMPDIR/av-unity-baseline.log"` | Exit 14. Baseline scratch import hit the 200-second timeout during script compilation. The newer Editor updated several dependencies in the scratch copy. |
| `unity run "$TMPDIR/av-unity" --editor-version 6000.6.8f1 --timeout 420 -- -nographics -executeMethod WindowProbe.Run -logFile "$TMPDIR/av-unity-window.log"` | Exit 0. The same scratch project used the fixed Core source and a copy of `Tools~/UnityProbe` in `Assets/ArchitectureVisualizerCompatibility`. All three `AV PROBE PASS` markers appeared and no C# compilation errors were reported. Unity logged empty-asmdef and headless graphics warnings. |
| `git diff --quiet 175b8b4 -- Assets ProjectSettings Packages/manifest.json Packages/packages-lock.json` | Exit 0. |

The .NET checks set `DOTNET_CLI_HOME="$TMPDIR/av-dotnet"`, `NUGET_PACKAGES="$TMPDIR/av-nuget"`, `DOTNET_NOLOGO=1`, and `DOTNET_CLI_TELEMETRY_OPTOUT=1`.

## Resume

Read this file, run `git status --short --branch` and `git log --format='%H %s'`, and compare the diff and local commits with the criteria above.

### Operator decision d1, option 2

The operator approved proceeding with Milestone 2 while **1c remains pending, perlu cek di Unity**. When `6000.3.19f1` is available, run `WindowProbe.Run` in a fresh scratch copy and verify visible docking and repaint using **Tools > Architecture Visualizer > Open Window**.

### Milestone 2 execution order

1. **2a. Compilation context and backend.** Capture the Editor compilation context on Unity's main thread. Send the project-owned sources and required compiler context to a local .NET 8 Roslyn worker. Verify fixture direction, compiler defines, source evidence, and explicit incomplete or unresolved results. Exercise the Unity capture and worker together against the scratch project's Assets.
2. **2b. Canonical snapshot and projection.** Publish an immutable snapshot and derive Script then Class graphs from it. Verify partial type declarations and target ambiguity, directed edges, distinct relationships and occurrences, and deterministic layout on disconnected and cyclic fixtures.
3. **2c. Editor vertical slice.** Wire Scan into the existing window and render the snapshot with a selectable Script and Class canvas. Verify pan, zoom, drag, fit, incoming/outgoing inspection, and source navigation. Keep pinned Editor verification pending where required.

The Milestone 2 checkpoints are recorded below.

## Milestone 2 evidence

- Decision and execution order committed before implementation in `b47c3415b61a32f108e65f626ac88c8ae3990fb4`. The branch was clean at the prior progress commit `086e200f2d87aaf0ead103321544e13a10afe827`.
- **2a passed on Unity 6000.6.8f1 and standalone .NET.** `f1b3ef4663d32e27c88389cb6d52c51c8ef0bff2` captures the Unity Editor assembly graph, compiler options, source metadata, and required metadata references. It runs a public Roslyn 4.3.1 local process with an immutable response. The fallback Editor scanned the real Readme scripts alongside the scratch-only probes. It confirmed `ReadmeEditor → Readme` across the predefined Editor and runtime assemblies at `Assets/TutorialInfo/Scripts/Editor/ReadmeEditor.cs:9`. Result was partial with three `AV1002` diagnostics for potential generated-source gaps. [Unity compilation API](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Compilation.Assembly.html)
- **2b passed in the engine-independent probe.** `20999b887aefe0d3ca9653757f2eb128e71910fe` projects Script and Class graphs from the same snapshot and lays them out deterministically after condensing strongly connected components. The fixture keeps ambiguous partial-type targets in the Script inspector, uses actual member declarations for unambiguous Script edges, and verifies directed edges, counts, cycles, disconnected nodes, and both orientations.
- **2c passed on Unity 6000.6.8f1.** `602ef76b4138f388205a741c7d51ee9d7cc52640` connects the existing window's scan button to the worker, Script and Class canvas, and evidence inspector. The Edit Mode test scans the scratch project from the button, inspects the real directed Readme edge and outgoing evidence, switches views on the same snapshot, and exercises node drag, pan, zoom, and fit. A scratch-only callback verified the request to open the exact evidence asset, line, and column. The test intercepts the source open before launching an external editor. [Unity source navigation API](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/AssetDatabase.OpenAsset.html)
- **2a and 2c on the pinned Editor remain pending, perlu cek di Unity.** Unity 6000.3.19f1 was still absent. The automated fallback checks did not include visual review of the window in both themes or the external editor opening a source location. **1c remains pending, perlu cek di Unity**, under decision `d1`.

The commands below ran in this worktree unless a scratch directory is named. For commands with `$av_package`, its value is `Packages/com.architecturevisualizer.core`. The absolute worktree path is `/Users/janeismine/.secondhand/worktrees/f4a96c9e2a5db/t3-a1`. Unity runs used `UPM_CACHE_ROOT="$TMPDIR/av-m2-upm"`. The builds used the SDK home and NuGet scratch variables recorded above.

| Check | Outcome |
| --- | --- |
| `dotnet publish "$av_package/Tools~/Analyzer/ArchitectureVisualizer.Analyzer.csproj" -c Release --artifacts-path "$TMPDIR/av-m2-dotnet" -o "$TMPDIR/av-m2-worker"` | SDK 10.0.203, exit 0. Published a .NET 8 application to scratch. |
| `dotnet publish "$av_worktree/$av_package/Tools~/Analyzer/ArchitectureVisualizer.Analyzer.csproj" -c Release --artifacts-path "$TMPDIR/av-m2-sdk8-dotnet" -o "$TMPDIR/av-m2-worker-sdk8"` from `$TMPDIR/av-core-check`, with `$av_worktree` set to the absolute worktree path | SDK 8.0.100, exit 0. `verify.py` also exited 0 with the SDK 8 worker and the same framework metadata argument. |
| `python3 "$av_package/Tools~/AnalyzerTests/verify.py" "$TMPDIR/av-m2-worker/ArchitectureVisualizer.Analyzer" /usr/local/share/dotnet/shared/Microsoft.NETCore.App/8.0.18/System.Private.CoreLib.dll "$TMPDIR/av-m2-fixture.json"` | Exit 0. Alias binding, cross-assembly source references, deduplicated evidence, concrete and ambiguous targets, representative language constructs, unresolved metadata, defines and fingerprint checks passed. The initial run without the output argument also passed. |
| `unity run "$TMPDIR/av-unity" --editor-version 6000.6.8f1 --timeout 250 -- -nographics -executeMethod ScanProbe.Run -logFile "$TMPDIR/av-m2-scan.log"` | Initial CLI exit 6. The probe surfaced compiler errors `CS0104` for ambiguous `PackageInfo` and `CS0246` for unavailable `AssemblyDefinitionAsset`. Capture was corrected to qualify the Package Manager API and read asmdef JSON by path. |
| Same `ScanProbe.Run` command with log `$TMPDIR/av-m2-scan-retry.log` | Exit 0. Two pass markers. Four files including two scratch probe scripts, five types, 104 relationships, and three `AV1002` diagnostics. |
| `dotnet build "$av_package/Tools~/GraphProbe/GraphProbe.csproj" -c Release --artifacts-path "$TMPDIR/av-m2-graph-dotnet"` | Exit 0, zero warnings and errors. |
| `dotnet "$TMPDIR/av-m2-graph-dotnet/bin/GraphProbe/release/GraphProbe.dll" < "$TMPDIR/av-m2-fixture.json"` | Exit 0. Script, Class, and deterministic layout assertions all passed. |
| `unity test "$TMPDIR/av-unity" --editor-version 6000.6.8f1 --mode EditMode --filter GraphWorkflowTests --timeout 250 --output "$TMPDIR/av-m2-workflow-final.xml" -- -logFile "$TMPDIR/av-m2-workflow-final.log"` | Exit 0, 1 passed, 0 failed. Initial runs with suffixes `workflow` and `workflow-retry` exited 6 and 8. Both failures were in the scratch test's source navigation callback. The callback now uses the Editor version's expected signature. [Unity 6000.6 asset-open callback](https://docs.unity3d.com/6000.6/Documentation/ScriptReference/Callbacks.OnOpenAssetAttribute.html) |
| `unity run "$TMPDIR/av-unity" --editor-version 6000.6.8f1 --timeout 250 -- -nographics -executeMethod WindowProbe.Run -logFile "$TMPDIR/av-m2-window-regression.log"` | Exit 0 after the window changes. The Editor/player boundary, menu/USS/Core action, and Painter2D geometry markers all passed. |
| `python3 "$TMPDIR/av-check-boundaries.py" --check-core-source` | Exit 0. Six Editor-only asmdefs resolve without cycles. Engine boundaries and Unity-free Core source passed. |
| `unity editors --format json` | Installed locations still list only `6000.6.8f1`. |
| `git diff --check 086e200` and `git diff --quiet 086e200 -- Assets ProjectSettings Packages/manifest.json Packages/packages-lock.json` | Both exit 0. |

For the fallback workflow check, the published worker was placed in the scratch project's `Library/ArchitectureVisualizer/Analyzer`, and `Tools~/UnityWorkflowProbe` was copied into `Assets/ArchitectureVisualizerWorkflowTests` in that scratch project. See the package README for the publish command from the Unity project root.

### Next unfinished criterion

Verify **2a and 2c on 6000.3.19f1, perlu cek di Unity**. Run `ScanProbe.Run` and the Edit Mode `GraphWorkflowTests` with the pinned Editor, then open the product window to confirm the actual panel rendering, dock and source editor launch. Also close the deferred **1c** gate with `WindowProbe.Run` on that version. The next implementation milestone is 3.

## Milestone 3 execution order

**1c, 2a, and 2c target Editor checks carry forward as perlu cek di Unity.** Unity `6000.3.19f1` remains unavailable. The operator approved proceeding with Milestone 3. The worktree was clean at `33e667bcb9b904076aaecc7566c05c449b1478a8` before this plan.

1. **3a. Assembly capture.** Preserve actual assembly membership, asmdef GUIDs and declarations, asmref ownership, predefined assemblies, and relevant metadata-only boundary assemblies in the shared snapshot. Verify Unity capture with disposable fixtures and inspect published worker output.
2. **3b. Projection and queries.** Add segment-aware Folder and Namespace grouping, Assembly declared and observed channels, drill-down membership, internal evidence, search, filters and bounded directional traversal. Exercise all five views, aggregation, ambiguous targets, evidence counts and boundary cases using the same snapshot in standalone fixtures.
3. **3c. Editor workflow and P0 checks.** Expose the hierarchy, grouping, search, filters, group drill-down and neighborhood controls in the window. Verify AC-03 through AC-06 on the fallback Editor, including navigation to evidence. Verify Editor/player assembly and build isolation for AC-10. Record target-version and manual checks separately.
