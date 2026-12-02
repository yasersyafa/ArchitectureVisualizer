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
types, and source locations. Unity ignores the probe directory during import.
This establishes a candidate for an out-of-process analyzer. Unity-hosted
Roslyn and the project scan integration still require validation. The package
does not reference or load the compiler DLLs shipped inside the Editor.

## Presentation

Unity UI Toolkit with a custom graph canvas.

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
