# Architecture Visualizer — Technical Architecture

## Architecture Style

Modular Layered Architecture with Dependency Inversion.

## Assembly Boundaries

| Assembly | Direct Dependencies |
|---|---|
| Core | None |
| Analysis | Core |
| Metrics | Core |
| Diagnostics | Core, Metrics |
| Infrastructure | Core |
| Editor | Core, Analysis, Metrics, Diagnostics, Infrastructure |

## Architecture Rules

- All production assemblies are Editor-only.
- Core must not depend on Unity APIs.
- Metrics and Diagnostics must remain engine-independent.
- Analysis must not depend on Presentation.
- Circular assembly references are prohibited.
- Package code must not reference game-specific assemblies.
- Cross-subsystem dependencies must be explicit.

## Dependency Injection

Manual constructor injection and a composition root
located in the Editor assembly.

No mandatory third-party dependency injection framework.

## Analysis Engine

Roslyn semantic analysis combined with Unity
CompilationPipeline APIs.

The standalone foundation probe under `Tools~/RoslynProbe` in the package
uses public Microsoft.CodeAnalysis.CSharp 4.3.1 APIs. The fixture exercises
named field types, cross-assembly aliases, conditional defines, unresolved
types, and source locations.

The Editor captures the current build target's Editor compilation context on
the main thread. A local .NET 8 worker under `Tools~/Analyzer` receives that
context over stdin and returns an immutable snapshot over stdout. The worker
compiles the selected assemblies in dependency order. It uses compiled
metadata to bind references outside the selected source assemblies. The
default graph scope is `Assets/`. The worker analyzes source using the
captured defines and compiler options and flags missing inputs and possible
source-generator output as partial coverage.

Assembly records preserve asmdef paths, GUIDs and literal declarations.
File records preserve Unity's actual assembly membership and the asmref
that contributed the file when present. The worker adds referenced
metadata-only targets as boundary records.

Unity ignores `Tools~` during package import. After import or script reload,
the Editor resolves the package's physical location through UPM and publishes
the analyzer asynchronously. The package version, platform, and build inputs
identify a reusable worker. Build intermediates and staged output live in
`Library/ArchitectureVisualizer/`. The publisher checks the staged worker
through the existing scan protocol before installing it and can recover the
previous output if replacement is interrupted. Scan Assets waits for a ready
worker while the window retains any existing snapshot.

## Presentation

Unity UI Toolkit with a custom graph canvas.

All five views project the current immutable snapshot. Folder and Namespace
groups use path segments and namespace segments respectively. Assembly
edges carry separate declared and observed evidence. Search, filters and
bounded directional traversal operate on the projection. Internal edges
remain inspectable even when hidden on the canvas.

## Diagnostics

Layout and Diagnostics share the Core strongly connected component traversal.
The Metrics assembly counts distinct incoming and outgoing neighbors. Diagnostics
compares grouped cycles with their underlying type edges and evaluates
assembly declarations independently. Findings use the current graph or
whole-snapshot scope and keep their source locations.

Infrastructure reads optional directed rules from ProjectSettings.
Diagnostic scope and coupling threshold are window preferences. The worker
adds Unity-specific relationship kinds after comparing resolved symbols with
the referenced Unity Engine types.

## Scan lifecycle and export

The Editor window owns scan generations. The worker can return evidence
only to the active generation. Project and compilation changes coalesce
before context capture. A used window queues refresh after script reload.

The worker keys immutable assembly evidence by captured context, content,
compiler options and upstream fingerprints. It replaces checksummed files
atomically in Library. Project-scoped layout preferences live in UserSettings.

Export builds a portable representation of the snapshot or displayed
projection, with stable IDs linking relationships and evidence.

## Optional patterns and graph interaction

Pattern configuration is read by the worker and contributes to the assembly
cache key. Exact Roslyn method IDs bind configured service, event and state
APIs. Singleton classification is a separate opt-in. Pattern kinds identify
roles, while confidence determines graph filtering and confirmed diagnostics.
Event roles point to the event type. Inferred bindings and Singleton roles
remain separate from confirmed evidence.

The canvas owns transient selection, pointer gestures and viewport state.
The minimap derives its view from the same node bounds and pan/zoom transform.
Moved positions are stored by view, layout and stable node ID in the project
UserSettings asset when the user enables retention.

## Coding Conventions

- PascalCase for types, methods, and properties.
- camelCase for parameters and local variables.
- _camelCase for private fields.
- I prefix for interfaces.
- Async suffix for asynchronous methods.
- Prefer internal visibility when possible.
- Prefer constructor injection.
- Avoid unnecessary global mutable state.

## Namespace Convention

ArchitectureVisualizer.Assembly.Subfolder

The Presentation folder uses ArchitectureVisualizer.Editor
as its root namespace.

## Development Environment

- Unity: 6000.3.19f1
- IDE: Visual Studio
- Package: com.architecturevisualizer.core
- Distribution: Embedded UPM Package
- Version: 0.1.0

## Status

Initial architecture baseline.
Subject to refinement during implementation.
