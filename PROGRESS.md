# Architecture Visualizer implementation progress

## Baseline and scope

- Implementation branch `hand/f4a96c9e2a5db/t3-a1`, starting at `175b8b4cfc7beb10fd84378ffd580d9b0925104a`. The starting worktree was clean.
- The worktree lacked `PRD.md` and `TDD.md`. Both were read from `/Users/janeismine/Desktop/ArchitectureVisualizer` as source input. Repository guidance came from `docs/ARCHITECTURE.md` and the embedded package README. No applicable `AGENTS.md` was found.
- The embedded UPM package `Packages/com.architecturevisualizer.core` already supplies six Editor-only assemblies, an engine-independent Core boundary, and a UI Toolkit window with a Core smoke button. Keep that package layout and the existing menu at **Tools > Architecture Visualizer > Open Window**. The specs propose an Assets layout and an Architecture Explorer menu. The existing name and layout govern this implementation.
- Core holds `NodeKind`. Its unused `UnityEngine` import conflicts with the declared no-engine boundary and warrants a compile check. The remaining Analysis, Metrics, Diagnostics, and Infrastructure folders are scaffolding. There is no semantic analyzer, graph implementation, asmref, custom compiler response file, or committed test assembly.
- The project pins Unity `6000.3.19f1`, uses URP 17.3.0 and Input System 1.19.0, and declares the Unity Test Framework 1.6.0 and Pipeline 1.0.1. `SampleScene` is the configured scene. The only installed Editor found so far is `6000.6.8f1`. Use a scratch copy for checks to avoid project upgrades or generated files in the worktree. Target-version checks remain pending if the pinned Editor is unavailable.
- Follow PRD §11 and TDD §13 in order. The current scope is Milestone 2, approved by the operator under decision `d1`, option 2.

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

Resume from the first incomplete Milestone 2 slice.
