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

- Unity 6000.3 or later (provisional)
- .NET 8 SDK and runtime for the local analyzer

## Installation

Currently available as an embedded Unity package.

Place the package in `Packages/com.architecturevisualizer.core`. From the Unity project root, publish the analyzer for your operating system.

```sh
dotnet publish Packages/com.architecturevisualizer.core/Tools~/Analyzer/ArchitectureVisualizer.Analyzer.csproj \
  -c Release --artifacts-path Library/ArchitectureVisualizer/Build \
  -o Library/ArchitectureVisualizer/Analyzer
```

Repeat this step after updating the analyzer or recreating `Library/`. Package restore runs during publishing. Scanning runs locally.

## Usage

Open **Tools > Architecture Visualizer > Open Window** and choose **Scan Assets**. The scan uses the current Editor compilation context and includes project-owned scripts under `Assets/`. Switch among **Script**, **Class**, **Folder**, **Namespace**, and **Assembly** on the same scan.

- Click a node to inspect incoming and outgoing dependencies. The highlighted arrows are blue for incoming and amber for outgoing.
- Click an edge or a dependency in the inspector to see its relationship count, occurrence count, and source evidence. Click a source location to open it.
- Drag a node to move it. Drag the background or middle-drag to pan. Scroll to zoom and use **Fit** to see the full graph. The layout button changes the direction of the hierarchy.
- In **Folder**, enter a folder root and group depth. In **Namespace**, set a namespace root or select the global namespace from the hierarchy. Select a group to drill into it or view its scripts and classes. **Back** restores the previous drill-down scope.
- Select **Internal dependencies** on a group to inspect the evidence within it. **Show internal arrows** draws that relationship on the canvas.
- In **Assembly**, solid arrows show observed use and dashed arrows show declared references with no visible use. Select an edge to see each channel. Select an assembly to inspect its asmdef and any asmref assets that contribute scripts.
- Search by name or path. Use the filters for Editor/runtime assemblies, confidence, dependency kind, and path exclusions. Press Enter to apply a typed value. Path exclusions accept semicolon-separated project paths.
- Select a node and choose **Focus neighborhood**. Choose **Incoming**, **Outgoing**, or **Both** and set depth to one for direct dependencies or higher for transitive traversal.

**Show boundary dependencies** adds one hop from the current scope, including referenced package and compiled assembly metadata where available. Script and Folder views need a known source location to place a target. The Script inspector lists ambiguous target files for partial types. Class view can group those references by the type itself.

Open whole-scan diagnostics to see missing inputs or possible source-generator gaps when a result is partial.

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

## Development Status

- Version: 0.1.0
- Status: Early Development
- Current milestone: Diagnostics and Unity classifications

## Author

Muhammad Yaser Syafa Al-Machdi

## License

License has not yet been determined.
