# Architecture Visualizer

Architecture Visualizer is a Unity Editor tool designed
to visualize and analyze software architecture within
Unity projects.

## Overview

The tool aims to help developers understand code
dependencies, identify architectural problems, and
maintain scalable and loosely coupled codebases.

## Planned Features

- Assembly definition dependency visualization
- Folder-based dependency visualization
- Interactive dependency graph
- Source code dependency navigation
- Circular dependency detection
- Software architecture metrics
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

Open **Tools > Architecture Visualizer > Open Window** and choose **Scan Assets**. The scan uses the current Editor compilation context and includes project-owned scripts under `Assets/`. Use the view selector to switch between **Script** and **Class** on the same scan.

- Click a node to inspect incoming and outgoing dependencies. The highlighted arrows are blue for incoming and amber for outgoing.
- Click an edge or a dependency in the inspector to see its relationship count, occurrence count, and source evidence. Click a source location to open it.
- Drag a node to move it. Drag the background or middle-drag to pan. Scroll to zoom and use **Fit** to see the full graph. The layout button changes the direction of the hierarchy.

Open scan diagnostics to see missing inputs or possible source-generator gaps when a result is partial. The Script inspector lists ambiguous target files for partial types. Use Class view to see dependencies on the type itself.

## Development Status

- Version: 0.1.0
- Status: Early Development
- Current milestone: Script and Class graph

## Author

Muhammad Yaser Syafa Al-Machdi

## License

License has not yet been determined.
