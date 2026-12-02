# Architecture Visualizer implementation progress

## Baseline and scope

- Implementation branch `hand/f4a96c9e2a5db/t3-a1`, starting at `175b8b4cfc7beb10fd84378ffd580d9b0925104a`. The starting worktree was clean.
- The worktree lacked `PRD.md` and `TDD.md`. Both were read from `/Users/janeismine/Desktop/ArchitectureVisualizer` as source input. Repository guidance came from `docs/ARCHITECTURE.md` and the embedded package README. No applicable `AGENTS.md` was found.
- The embedded UPM package `Packages/com.architecturevisualizer.core` already supplies six Editor-only assemblies, an engine-independent Core boundary, and a UI Toolkit window with a Core smoke button. Keep that package layout and the existing menu at **Tools > Architecture Visualizer > Open Window**. The specs propose an Assets layout and an Architecture Explorer menu. The existing name and layout govern this implementation.
- Core holds `NodeKind`. Its unused `UnityEngine` import conflicts with the declared no-engine boundary and warrants a compile check. The remaining Analysis, Metrics, Diagnostics, and Infrastructure folders are scaffolding. There is no semantic analyzer, graph implementation, asmref, custom compiler response file, or committed test assembly.
- The project pins Unity `6000.3.19f1`, uses URP 17.3.0 and Input System 1.19.0, and declares the Unity Test Framework 1.6.0 and Pipeline 1.0.1. `SampleScene` is the configured scene. The only installed Editor found so far is `6000.6.8f1`. Use a scratch copy for checks to avoid project upgrades or generated files in the worktree. Target-version checks remain pending if the pinned Editor is unavailable.
- Follow PRD §11 and TDD §13 in order. This attempt implements Milestone 1. The canonical snapshot, real project scanning, and graph interactions enter at the Milestone 2 gate.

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

No implementation checkpoints yet. First action after committing the plan is the baseline compile check.
