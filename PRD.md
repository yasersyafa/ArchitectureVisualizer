# Architecture Explorer — Product Requirements Document

**Version:** 1.0 | **Status:** Proposed | **Platform:** Unity Editor | **Audience:** Unity developers and coding agents

## 1. Product vision

Provide an interactive, directed map of a Unity project's C# architecture, from individual scripts to folders, namespaces and assembly definitions. Developers should be able to understand coupling, trace dependencies to source evidence, and review architectural boundaries without manually reading the entire codebase.

## 2. Goals and non-goals

- Provide one consistent dependency model across all graph views.
- Make incoming and outgoing dependencies discoverable and navigable.
- Identify cycles, coupling and configurable architectural violations.
- Be reusable across Unity projects, with no runtime build overhead.
- Support export for documentation and AI-assisted architecture reviews.

Non-goals: runtime execution tracing, automatic refactoring, automatic removal of assembly references, definitive dead-code detection, and scene/prefab serialization analysis in the initial release.

## 3. User workflows

1. Open `Tools > Architecture Explorer`, select an analysis scope, and scan.
2. Select Folder or Assembly view to understand module boundaries.
3. Select a node to inspect incoming/outgoing relationships; focus on its neighborhood and adjust traversal depth.
4. Drill into a group to inspect scripts and classes; select an edge to inspect evidence and open the source location.
5. Review cycles and architecture rule violations; export a filtered or complete snapshot.

## 4. Functional requirements

| ID | Requirement | Priority |
|---|---|---|
| FR-01 | Dockable EditorWindow; light/dark theme support; manual scan and progress | P0 |
| FR-02 | Semantic C# dependency analysis with explicit unresolved-symbol reporting | P0 |
| FR-03 | Script and Class views with directed edges and source navigation | P0 |
| FR-04 | Folder view with configurable root/depth, grouping and drill-down | P0 |
| FR-05 | Assembly view covering asmdef, asmref, predefined assemblies and declared versus observed references | P0 |
| FR-06 | Namespace view with hierarchical grouping and global namespace support | P0 |
| FR-07 | Incoming/outgoing highlighting, direct/transitive traversal, search and filtering | P0 |
| FR-08 | Node and edge inspector with source-level evidence | P0 |
| FR-09 | Pan, zoom, drag, selection, fit and hierarchical auto-layout | P0 |
| FR-10 | Cycle detection, coupling metrics and configurable architecture rules | P1 |
| FR-11 | Unity-specific dependency classifications | P1 |
| FR-12 | JSON, Mermaid, Graphviz DOT and CSV exports | P1 |
| FR-13 | Cached snapshots, cancellation and debounced incremental refresh | P1 |
| FR-14 | Optional Service Locator, Event Bus, Singleton and State Pattern analyzers | P2 |
| FR-15 | Minimap, box selection, multi-selection, alternate layouts and saved positions | P2 |

P0 is the core release; P1 is the diagnostics and usability release; P2 is advanced polish. No P2 feature should block a working P0 release.

## 5. Graph semantics

`A → B` always means A depends on B. It does not mean B executes after A.

- Script: one node per C# source file.
- Class: one node per declared type, including interfaces, structs, enums, nested and partial types; records where supported.
- Folder: aggregate source relationships by selected root and depth; hide internal edges by default but retain their evidence.
- Assembly: show declared assembly references and observed source usage separately. Label references with no detected usage, not definitively unused.
- Namespace: aggregate by namespace, including the global namespace.

Every aggregated edge must retain the underlying relationships. Display unique relationship count separately from source occurrence count. Partial types may map to multiple files; script edges must use actual source evidence and clearly identify ambiguous target declarations.

## 6. Analysis coverage

Detect inheritance, interfaces, fields, properties, constructor and method signatures, invocations, instantiation, static access, generic arguments, attributes, delegates, event subscription/unsubscription/invocation, extension methods, casts, type checks and typeof expressions. Resolve symbols semantically rather than by text matching.

Unity-specific classifications include GetComponent variants, FindObject variants, SerializeField, RequireComponent, ScriptableObject, MonoBehaviour and statically resolvable UnityEvent references. Serialized scene/prefab assignments are outside initial scope.

Pattern analyzers should distinguish confirmed static references from inferred relationships. Event publishers and subscribers connect through event types; do not claim direct calls or guaranteed delivery. State transitions and service implementation bindings may be dynamic or unresolved.

## 7. UX specification

- Toolbar: view selector, scope, search, refresh/cancel, layout and export.
- Left panel: folder/assembly/namespace hierarchy and filters.
- Center: graph canvas, directional arrows, group colors and legend.
- Right panel: selected node or edge, metadata, dependencies, diagnostics and clickable evidence.
- Status bar: scan state, progress, duration, visible/total counts and warnings.

Default scope: project-owned scripts under Assets. Packages and external assemblies are opt-in for display, but required metadata must remain available for correct semantic resolution. Allow exclusions, dependency-kind filters, editor/runtime filters and confidence filters. Search must support names and paths. Empty, canceled, stale and partial results must have explicit states.

## 8. Diagnostics

Show strongly connected components, high incoming/outgoing coupling, cross-module dependencies, unresolved symbols and potentially isolated types. Provide Ca, Ce and instability metrics with documented definitions. Configurable rules may prohibit Core → Gameplay, Domain → Presentation, Runtime → Editor, or unapproved feature-to-feature references. Custom rules are disabled until configured. Diagnostics never mutate source code.

## 9. Non-functional requirements

- Editor-only isolation; no runtime dependency or gameplay modifications.
- No full scan on repaint; preserve responsiveness and support cancellation.
- Deterministic graph identities and reproducible exports for identical inputs.
- Preserve the last valid snapshot during failed or canceled scans and mark it stale.
- Local analysis by default; no network transmission of project code.
- Support the repository's actual Unity version; verify compatibility before selecting dependencies.
- Measure scan time and graph responsiveness on the actual project; no unverified performance guarantees.

## 10. Acceptance criteria

| ID | Verification |
|---|---|
| AC-01 | Menu opens a dockable window; scan produces a real graph from project scripts. |
| AC-02 | Fixture A referencing B produces A → B, with correct incoming/outgoing counts and clickable evidence. |
| AC-03 | All five views derive from the same snapshot; switching views does not require a full rescan. |
| AC-04 | Folder depth changes and drill-down preserve underlying evidence; internal edges can be inspected. |
| AC-05 | Assembly view distinguishes declared references from observed usage and resolves GUID references. |
| AC-06 | Search, filters, focus, traversal depth, pan, zoom and layout operate on real graph data. |
| AC-07 | Cycles and rule violations match known test fixtures; isolated types are not labeled dead code. |
| AC-08 | Exports are valid, deterministic and respect selected scope. |
| AC-09 | Canceling a scan leaves the previous valid snapshot intact; no GUI repaint triggers analysis. |
| AC-10 | Editor-only assembly and build boundaries are verified; gameplay code remains unchanged. |
| AC-11 | Edit Mode tests and usage documentation are delivered; actual test outcomes and limitations are recorded. |

## 11. Delivery milestones

1. Foundation: repository inspection, compatibility spike, semantic analyzer and window shell.
2. Core graph: Script/Class views, layout, evidence and navigation.
3. Architecture views: Folder/Assembly/Namespace aggregation and drill-down (P0 complete).
4. Diagnostics and Unity classifications.
5. Cache, cancellation improvements, export and tests (P1 complete).
6. Optional pattern analyzers and UI polish (P2).

## 12. Open decisions

Unity version, Roslyn distribution, graph API, cache format implementation and performance budgets must be validated against the target repository. The proposed name, folder structure, feature priorities and default scope are design defaults, not existing project facts. See TDD.md for implementation contracts.
