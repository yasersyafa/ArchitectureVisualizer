# Architecture Visualizer

Architecture Visualizer is a Unity Editor tool designed
to visualize and analyze software architecture within
Unity projects.

## Overview

The tool aims to help developers understand code
dependencies, identify architectural problems, and
maintain scalable and loosely coupled codebases.

## Planned Features

- Interactive dependency graph
- Source code dependency navigation
- Stable Dependencies Principle analysis
- Dependency Injection analysis
- Event Driven Architecture analysis
- Architecture snapshot and comparison
- Architecture report export

## Requirements

- Unity 6000.3 or later. The project pins Unity 6000.6.8f1.
- .NET SDK 8 or later, the .NET 8 runtime, and NuGet access for the first restore

## Installation

In Unity Package Manager, choose **+ > Install package from git URL**, then enter:

```text
https://github.com/yasersyafa/ArchitectureVisualizer.git?path=/Packages/com.architecturevisualizer.core
```

Add `#<tag-or-commit>` after the package path to pin a revision. For an embedded install, place the package in `Packages/com.architecturevisualizer.core`.

After package import and script compilation, the Editor prepares the analyzer in the background. **Scan Assets** becomes available when setup succeeds. Setup reuses a matching publish in `Library/ArchitectureVisualizer/Analyzer` and rebuilds it when the package version or analyzer inputs change, or when Unity recreates `Library`.

If setup fails, check the Unity Console. Install the SDK and runtime or correct NuGet access, then use **Tools > Architecture Visualizer > Retry Analyzer Setup**. If the SDK is in a custom location, launch Unity with `DOTNET_ROOT` set to the directory containing `dotnet`. A failed replacement preserves the previous analyzer files and any graph already shown in the window.

### Manual fallback

From the Unity project's root, publish from the installed package directory. Use `Packages/com.architecturevisualizer.core` for an embedded install, or the corresponding package directory under `Library/PackageCache` for a Git install.

```sh
dotnet publish "<installed-package-directory>/Tools~/Analyzer/ArchitectureVisualizer.Analyzer.csproj" \
  -c Release --artifacts-path Library/ArchitectureVisualizer/ManualBuild \
  -o Library/ArchitectureVisualizer/ManualAnalyzer
```

Choose **Tools > Architecture Visualizer > Use Manually Published Analyzer**. Unity checks the worker using the scan protocol and moves the validated output into place. Run the command again from the currently installed package when replacing a manual build.

## Usage

Open **Tools > Architecture Visualizer > Open Window** and choose **Scan Assets**. The scan uses the current Editor compilation context and includes project-owned scripts under `Assets/`. Switch among **Script**, **Class**, **Folder**, **Namespace**, and **Assembly** on the same scan.

- Click a node to inspect incoming and outgoing dependencies. The highlighted arrows are blue for incoming and amber for outgoing.
- Click an edge or a dependency in the inspector to see its relationship count, occurrence count, and source evidence. Click a source location to open it.
- Drag a node to move it. Drag the background or middle-drag to pan. Scroll to zoom and use **Fit** to see the full graph. Cycle the layout button for left-to-right, top-to-bottom, and an alphabetical grid.
- Shift-drag to select nodes in a box. Control-click or Command-click to add or remove a node. Hold the same modifier while box selecting to add to the current selection. Drag a selected node to move the selection together.
- Turn on **Remember positions** to keep nodes you move by view and layout. **Reset positions** clears the saved positions for the current view and layout.
- The minimap shows the full graph and the current viewport. Click it to recenter the canvas.
- In **Folder**, enter a folder root and group depth. In **Namespace**, set a namespace root or select the global namespace from the hierarchy. Select a group to drill into it or view its scripts and classes. **Back** restores the previous drill-down scope.
- Select **Internal dependencies** on a group to inspect the evidence within it. **Show internal arrows** draws that relationship on the canvas.
- In **Assembly**, solid arrows show observed use and dashed arrows show declared references with no visible use. Select an edge to see each channel. Select an assembly to inspect its asmdef and any asmref assets that contribute scripts.
- Search by name or path. Use the filters for Editor/runtime assemblies, confidence, dependency kind, and path exclusions. Press Enter to apply a typed value. Path exclusions accept semicolon-separated project paths.
- Select a node and choose **Focus neighborhood**. Choose **Incoming**, **Outgoing**, or **Both** and set depth to one for direct dependencies or higher for transitive traversal.

**Show boundary dependencies** adds one hop from the current scope, including referenced package and compiled assembly metadata where available. Script and Folder views need a known source location to place a target. The Script inspector lists ambiguous target files for partial types. Class view can group those references by the type itself.

Open whole-scan diagnostics to see missing inputs or possible source-generator gaps when a result is partial.

### Optional pattern analysis

Pattern analysis starts disabled. To enable Service Locator analysis, create `ProjectSettings/ArchitectureVisualizerPatterns.json` with the exact Roslyn documentation IDs for your API methods, then choose **Scan Assets** again.

```json
{
  "ServiceLookups": ["M:MyGame.Services.Get``1"],
  "ServiceRegistrations": ["M:MyGame.Services.Register``2"]
}
```

The lookup type argument identifies the service contract. Registration uses the contract and implementation type arguments in that order. A resolved registration can imply a binding from the contract to the implementation. It does not establish which implementation a runtime lookup receives. **Confidence** filters confirmed, inferred and unresolved evidence. Inferred-only arrows are dashed, and inferred evidence is excluded from confirmed coupling, cycles and rule violations.

Add `EventPublishers` and `EventSubscribers` arrays to opt in to Event Bus roles. Example method IDs are `M:MyGame.Bus.Publish``1(``0)` and `M:MyGame.Bus.Subscribe``1(System.Action{``0})`. A role uses the resolved generic event argument or a `typeof(Event)` passed as the first parameter. The publisher and subscriber each point to the event type. Delivery and dispatch order remain runtime behavior.

Set `SingletonAnalysis` to `true` to classify static access to self-typed members on classes with private constructors. Visible factories that return a fresh object are excluded. The separate inferred Singleton role describes the shape of the API. Instance lifetime and uniqueness depend on runtime behavior.

Add `StateTransitions` with exact method IDs such as `M:MyGame.Machine.Set(MyGame.IState)`. The analyzer records a state interface or abstract base as a contract. Explicit concrete generic types, object creation, and statically sealed values identify transition targets. Dynamically chosen, interface-valued, or generic-unbound targets remain unresolved.

### Diagnostics

Choose **Diagnostics** in the toolbar. **Visible graph** uses current scope and filters, including retained internal evidence. **Whole snapshot** measures project-owned types and also reports assembly declaration cycles in their own channel. Choose a cycle or rule finding to open its evidence.

- **Ca** counts distinct other nodes depending on the node. **Ce** counts distinct other nodes it depends on. Instability is **Ce / (Ca + Ce)**, with **N/A** for a zero denominator.
- Set **High coupling** to flag nodes whose Ca or Ce reaches that threshold. Zero disables the flags.
- **Potentially isolated** indicates zero confirmed neighbors in the selected scope. **Aggregate-only cycle** indicates a cycle among grouped nodes without an underlying type cycle crossing those nodes.
- Unity kinds in the dependency filter cover resolved component and object lookups, serialized fields, required components, MonoBehaviour and ScriptableObject relationships, and UnityEvent calls and method-group listeners. Runtime-only targets and serialized scene or prefab bindings are outside this static coverage.

Project rules are opt-in. Add `ProjectSettings/ArchitectureVisualizerRules.json` and choose **Reload rules** to evaluate existing scan evidence.

```json
{
  "rules": [
    {
      "id": "core-to-gameplay",
      "enabled": true,
      "effect": "deny",
      "source": { "path": "Assets/Core" },
      "target": { "namespacePrefix": "Game.Gameplay" }
    },
    {
      "id": "core-approved-bridge",
      "enabled": true,
      "effect": "allow",
      "source": { "path": "Assets/Core" },
      "target": { "namespacePrefix": "Game.Gameplay.Bridge" }
    }
  ]
}
```

Each selector can combine `path`, `namespacePrefix`, `assembly`, and `platform` (`editor` or `runtime`). Explicit allow exceptions take precedence. Where a target can belong to multiple source files, a violation must apply to every candidate. **Whole snapshot** rules evaluate confirmed captured evidence, including resolved metadata targets.

### Refresh and cache

Use **Cancel** during a scan or a queued refresh. The last published graph stays visible with a stale status. After the first scan, project and compilation changes queue a single refresh after a short delay. An open window that has scanned resumes after a script reload.

The worker caches versioned assembly evidence under `Library/ArchitectureVisualizer/Cache`. Changes to source, defines, metadata or compiler options invalidate affected assemblies and their dependents. A changed compilation context rebuilds the evidence. The worker checks each stored record and rebuilds damaged entries.

The status bar reports reused assemblies, elapsed scan time, and graph preparation time. Scan time includes Editor context capture and the worker round trip. Graph preparation covers projection, layout and node construction. Layout orientation and group depth are stored per project in `UserSettings/ArchitectureVisualizerWindow.asset`.

### Export

Choose **Export**, choose **Visible graph** or **Whole snapshot**, and select JSON, Mermaid, DOT or CSV. The file picker saves to a local destination.

- **Visible graph** follows the displayed view, filters, and scope. **Whole snapshot** uses the Class graph and includes the captured types, files, assemblies and relationship evidence.
- JSON carries graph counts, declarations, evidence IDs, and applicable scan diagnostics. Mermaid and DOT describe the directed graph with stable IDs and edge counts. CSV has a summary row followed by rows for evidence, declarations and applicable scope issues.
- Source paths use project-relative form where available. Absolute paths are redacted. CSV formula-like cells are escaped for spreadsheet import.

### Validation

Publish the worker in a scratch copy of the project. Copy the contents of `Tools~/AssemblyFixtures` into `Assets/ArchitectureMilestoneFixture`, `Tools~/DiagnosticsFixtures` into `Assets/ArchitectureDiagnosticsFixture`, and `Tools~/UnityWorkflowProbe` into `Assets/ArchitectureVisualizerWorkflowTests`. Copy `.cs` files from `Tools~/PatternFixtures` into `Assets/ArchitecturePatternFixture` and its `Patterns.json` into `ProjectSettings/ArchitectureVisualizerPatterns.json`. Run `GraphWorkflowTests` in Edit Mode. `Tools~/AnalyzerTests` and `Tools~/GraphProbe` cover worker behavior, graph queries, and export serialization outside the Editor.

## Development Status

- Version: 0.1.0
- Status: Early Development
- Current milestone: Optional pattern analysis and graph interactions

## Author

Muhammad Yaser Syafa Al-Machdi

## License

License has not yet been determined.
