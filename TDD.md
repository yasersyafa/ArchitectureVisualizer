# Architecture Explorer — Technical Design Document

**Version:** 1.0 | **Status:** Proposed | **Companion:** PRD.md

## 1. Repository discovery and constraints

Before coding, inspect ProjectSettings/ProjectVersion.txt, Packages/manifest.json, packages-lock.json, existing asmdefs/asmrefs, editor tooling, compiler options, API compatibility and repository instructions. Check the working tree and preserve user changes. Verify Roslyn availability and graph API compatibility with a minimal compile spike. Do not assume the Unity version or that Unity's internal compiler assemblies are supported public dependencies.

Use `Assets/Tools/ArchitectureExplorer/` with an Editor-only asmdef (`includePlatforms: [Editor]`). Do not modify runtime asmdefs, gameplay scripts or project settings. Any required external dependency must be compatible, documented and approved before installation if it changes project packages or introduces a conflict.

## 2. Architecture

```mermaid
flowchart TD
    U[Unity compilation and asset metadata] --> C[Compilation context provider]
    S[C# source files] --> C
    C --> A[Semantic dependency analyzer]
    C --> P[Optional pattern analyzers]
    A --> M[Immutable analysis snapshot]
    P --> M
    M --> G[Graph projection and aggregation]
    M --> D[Diagnostics and rules]
    G --> L[Layout engine]
    L --> V[Editor graph canvas]
    D --> V
    M --> E[Export and cache]
```

One canonical snapshot feeds all views. UI, layout and diagnostics must not independently rescan source code. Keep the model independent of Unity graph APIs. Prefer simple constructor injection and a window-owned composition root; do not introduce a global service locator for the tool itself.

## 3. Proposed file structure

```text
Assets/Tools/ArchitectureExplorer/
  Editor/
    ArchitectureExplorer.Editor.asmdef
    Analysis/
      CompilationContextProvider.cs
      AnalysisCoordinator.cs
      Roslyn/
      Unity/
      Patterns/
    Models/
    Graph/
      Aggregation/
      Layout/
      Rendering/
    Diagnostics/
    Rules/
    Persistence/
    Export/
    UI/
      Windows/
      Views/
      Controls/
      Styles/
  Tests/Editor/
    ArchitectureExplorer.Editor.Tests.asmdef
    Fixtures/
  Documentation/
    IMPLEMENTATION_PLAN.md
    ARCHITECTURE.md
    PROGRESS.md
    USER_GUIDE.md
```

Keep fixture source strings or non-compiling text assets outside the normal compilation input. Test asmdef must be Editor-only and use the installed Unity Test Framework where available.

## 4. Canonical data model

| Record | Required fields |
|---|---|
| AnalysisSnapshot | schemaVersion, analyzerVersion, inputFingerprint, contextId, timestamp, types, files, assemblies, relationships, diagnostics, completeness |
| TypeRecord | stableId, assemblyId, metadataName, namespace, kind, declarationLocations |
| FileRecord | stableId, assetGuid when available, normalizedPath, assemblyId, declaredTypeIds |
| AssemblyRecord | stableId, name, asmdefPath/GUID if applicable, editor/runtime classification, declaredReferenceIds |
| DependencyRelationship | sourceTypeId, targetTypeId or external/unresolved target, kind, confidence, evidenceIds |
| DependencyEvidence | sourceFileId, sourceSymbol, targetSymbol, line, column, span, analyzerId |
| GraphNode | id, viewKind, label, memberIds, metadata |
| GraphEdge | sourceNodeId, targetNodeId, relationshipIds, evidenceIds, relationshipCount, occurrenceCount |
| Diagnostic | code, severity, message, relatedIds, evidenceIds |

Use stable type identity based on assembly identity plus fully qualified metadata name, including nesting and generic arity; use normalized asset paths/GUIDs for files. Never key by short class name. Store source locations as one-based line/column for display and navigation. Deduplicate relationships by source, target and kind; deduplicate evidence by source span and semantic relationship. Multiple dependency kinds at one span may be legitimate; document counts accordingly. Represent unresolved targets explicitly and exclude them from confirmed coupling by default.

Confidence values: ConfirmedStatic, Inferred, Unresolved. Keep declared assembly references as a distinct relation category, not as evidence of actual source usage.

## 5. Compilation and semantic analysis

Use UnityEditor.Compilation.CompilationPipeline to obtain the actual assembly graph, source paths, defines and available compiled references for the selected editor compilation context. Read asmdef/asmref metadata via supported APIs or JSON parsing; resolve GUID references through AssetDatabase. Account for predefined assemblies and platform/define constraints. Do not assume editor context represents every player build target.

Build Roslyn syntax trees with the effective language version and preprocessor symbols. Construct compilations in dependency order using appropriate metadata or compilation references; avoid duplicate assembly identities and stale output where possible. Capture compiler options relevant to symbol resolution. Include required references even if external nodes are hidden. Record context, missing references, parse errors and semantic coverage. If compilation is incomplete, return a labeled partial snapshot rather than silently fabricating relationships.

Use semantic models and IOperation where available, plus declaration/symbol analysis for signatures, inheritance, attributes and generic arguments. Normalize constructed generic symbols to their original definition for node identity while separately analyzing concrete type arguments. Resolve aliases and reduced extension methods to their declaring symbols. Map partial declarations to a single type identity and retain all declaration locations. For script projection, use evidence source file and actual target declaration/member location; if target file is ambiguous, expose candidate locations without asserting an arbitrary confirmed edge.

Supported dependency kinds: Inheritance, InterfaceImplementation, FieldType, PropertyType, ConstructorParameter, MethodParameter, ReturnType, Invocation, Instantiation, StaticAccess, GenericArgument, Attribute, Delegate, EventSubscribe, EventUnsubscribe, EventInvoke, ExtensionInvocation, Cast, TypeCheck, TypeOf, UnityComponentLookup, SerializedType, RequireComponent, UnityEventReference. Add new kinds without changing UI logic.

Fallback policy: if Roslyn cannot be safely integrated, document the compatibility blocker and evaluate a separate compatible analyzer process or compiled metadata analysis. Metadata analysis cannot recover all source-level evidence. Do not silently replace semantic analysis with Regex. Do not claim FR-02 complete until semantic coverage is verified.

## 6. Extension interfaces

Illustrative contracts; adapt syntax to the supported C# version.

```csharp
interface IDependencyAnalyzer {
    AnalysisResult Analyze(AnalysisContext context, CancellationToken token);
}
interface IGraphAggregator {
    GraphProjection Project(AnalysisSnapshot snapshot, GraphQuery query);
}
interface IGraphLayout {
    LayoutResult Compute(GraphProjection graph, LayoutOptions options, CancellationToken token);
}
interface IArchitectureRule {
    IEnumerable<Diagnostic> Evaluate(AnalysisSnapshot snapshot);
}
interface IGraphExporter {
    void Export(ExportContext context, Stream output);
}
```

Unity-specific analyzers classify semantic references by resolved API symbols, not method names alone. Optional pattern analyzers use configurable fully qualified service/event/state APIs. Service Locator: consumer → interface and registration → implementation; inferred binding separate. Event Bus: publisher → event type and subscriber → event type with explicit role metadata; no guaranteed publisher-to-subscriber call. State Pattern: concrete state/interface references and explicit transition evidence. Singleton: confirmed static access and inferred singleton role. Dynamic dispatch, reflection, serialized assignments and runtime registrations may remain unresolved.

## 7. Projection and filtering

GraphQuery contains view mode, scope roots, folder depth, expanded groups, search, kind/confidence filters, external/editor visibility, focus node, traversal direction/depth and internal-edge visibility.

Map canonical relationships to view nodes, group by ordered source/target pair, retain evidence and counts. Folder groups use normalized path segments, not string-prefix collisions. Namespace groups use dot-separated segments. Assembly projection combines observed usage with declared references using separate edge channels or a clearly labeled combined edge. Self edges from aggregation are hidden by default but retained in group details.

Maintain adjacency indexes for incoming and outgoing traversal. Use BFS with visited sets for bounded transitive exploration. Define scope boundaries explicitly: default show in-scope nodes and optionally one-hop external boundary nodes. Filtering and projection must not mutate the canonical snapshot. Report whether diagnostics apply to the complete snapshot or filtered projection.

## 8. Layout and rendering

Prefer UI Toolkit with a custom graph canvas or a compatible GraphView adapter. GraphView is experimental/version-dependent; isolate it behind the rendering layer. Select the backend after a compatibility spike. Do not rely on undocumented internal APIs.

Hierarchical layout algorithm:

1. Compute SCCs using Tarjan or Kosaraju, O(V+E).
2. Condense SCCs into a DAG and assign layers by topological order.
3. Order nodes within layers using deterministic barycenter/median sweeps and stable ID tie-breakers.
4. Place nodes using measured dimensions and spacing; arrange cyclic members locally.
5. Route directed edges with visible arrowheads; pack disconnected components.

Support left-to-right and top-to-bottom orientations. Preserve positions for unchanged node IDs when requested. Render visible nodes/edges efficiently, avoid per-repaint analysis, and use culling or level-of-detail for large graphs. Optional force-directed layout and minimap are P2.

UI: toolbar, scope/filter tree, canvas, inspector, status bar. Pan/zoom, drag, selection, fit, focus and edge selection are core. Double-click source evidence uses AssetDatabase/OpenAsset or compatible source navigation APIs. Show loading, empty, partial, stale, error and canceled states. Maintain selection by stable ID when changing projection where possible.

## 9. Diagnostics and metrics

Compute SCCs on confirmed static relationships by default; self-loop cycles only when meaningful at the selected level. Report assembly declaration cycles separately from source-level cycles. Folder aggregation may introduce apparent cycles not present among individual types; label the diagnostic level.

Ca = number of distinct other nodes depending on the node; Ce = number of distinct other nodes it depends on. Instability = Ce/(Ca+Ce); display N/A when denominator is zero. Specify graph scope and level in reports. Coupling thresholds are configurable, not universal quality judgments.

Rules use explicit path/namespace/assembly selectors and allowed/forbidden directed relationships. Default custom rule set is empty. Store project rules separately from user UI preferences. Potentially isolated types and references with no observed usage are advisory only.

## 10. Scan lifecycle, threading and persistence

States: Idle → CapturingContext → Analyzing → Projecting → Ready; cancellation/error can occur before publication. Capture Unity API data on the main thread. Run pure Roslyn analysis, indexing and layout on workers where supported; marshal UI updates to the main thread. Never call Unity APIs from worker threads unless documented thread-safe. Use cancellation tokens and generation IDs so stale jobs cannot overwrite newer results. Dispose jobs and unregister callbacks on window close/domain reload.

Publish a complete immutable snapshot atomically; retain previous valid data on failure or cancellation. Partial results may be published only with explicit coverage diagnostics. Manual refresh always available. Debounce asset changes and compilation events; coalesce duplicate triggers.

Cache location: `Library/ArchitectureExplorer/`. Fingerprint source content, compilation context, assembly references, defines, analyzer/schema versions and relevant settings. Invalidate changed assemblies and reverse dependents conservatively; fall back to full analysis when context changes or dependency impact is uncertain. Use versioned serialization and atomic temp-file replacement. Recover from corrupt caches by rebuilding. Persist user layout/preferences in a project-scoped user settings store; version-controlled architecture rules only when explicitly configured.

## 11. Export contracts

JSON: schema version, context, completeness, graph nodes/edges, relationship/evidence records and diagnostics. Mermaid: stable sanitized IDs, escaped labels and directed edges. DOT: quoted IDs and escaped attributes. CSV: one row per relationship/evidence as documented, proper quoting, safe spreadsheet handling of formula-like cells. Offer complete snapshot or current filtered projection; include scope and counts. Never export absolute local paths by default. Exports are local files selected by the user.

## 12. Testing strategy

| Test group | Required cases |
|---|---|
| Semantic analysis | A→B, inheritance, interfaces, method calls, generics, aliases, nested and partial types, duplicate short names, extension methods, events, conditional defines, unresolved symbols |
| Assembly mapping | GUID references, asmref, predefined assembly, editor/runtime separation, declared versus observed |
| Projection | Folder depth, namespace hierarchy, partial type evidence, aggregation deduplication, internal edges, boundary filtering |
| Diagnostics | SCCs, disconnected graph, self-loop, aggregate-only cycle, Ca/Ce, zero denominator, rule direction |
| Layout | Determinism, disconnected components, cyclic graph, no node overlap for fixtures |
| Lifecycle | Cancellation, stale generation, corrupt cache, changed defines, dependency invalidation |
| Export | Valid escaping, deterministic ordering, filtered scope, evidence preservation |
| Editor integration | Menu, scan, view switching, source navigation, reload recovery, runtime build exclusion |

Use synthetic fixtures with explicit expected edges and evidence. Run Edit Mode tests via Unity Test Runner or batchmode when available; do not launch competing Unity instances against the same project. Record actual commands, exit codes and test results. If Unity is unavailable, run only supported pure-code checks and mark editor verification pending.

## 13. Implementation sequence and gates

1. Inspect repository; create implementation plan, architecture notes and progress log. Prove analyzer and UI backend compatibility.
2. Build vertical slice: scan a real project scope, render Script graph, inspect an edge and open source. Verify direction with fixtures.
3. Add Class, Folder, Namespace and Assembly projections; drill-down, filtering and navigation. Verify P0 acceptance criteria.
4. Add diagnostics, rules and Unity classifications. Verify SCCs and coupling tests.
5. Add caching, robust cancellation, exports, performance instrumentation and documentation. Verify P1 acceptance criteria.
6. Add optional pattern analyzers and advanced UI features independently. Verify inferred relationships are clearly labeled.

After each phase, compile/test where possible, fix failures, update PROGRESS.md and record blockers. Do not implement all functionality in a monolithic script. Do not claim a phase complete if its acceptance criteria are unverified.

## 14. Codex execution instructions

Treat PRD.md as product scope and TDD.md as proposed technical contracts. Inspect actual repository first; adapt implementation details only when compatibility requires it and document deviations. Begin implementation immediately after the plan and compatibility spike; do not stop at planning. Preserve unrelated changes and avoid destructive commands. Ask for approval before incompatible dependency installation or changes outside tool scope. Prioritize a working P0 vertical slice over P2 features.

Final handoff must list files changed, features completed, actual compilation/test results, known limitations, pending verification, remaining work and instructions for opening `Tools > Architecture Explorer`.
