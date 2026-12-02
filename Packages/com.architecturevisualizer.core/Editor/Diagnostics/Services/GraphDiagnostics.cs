using System;
using System.Collections.Generic;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Metrics.Calculators;

namespace ArchitectureVisualizer.Diagnostics.Services
{
    public enum DiagnosticsScope { VisibleGraph, WholeSnapshot }
    public enum CycleLevel { SourceTypes, Projected, AggregateOnly, AssemblyDeclarations }

    public sealed class CycleFinding
    {
        public CycleLevel Level { get; }
        public GraphViewKind View { get; }
        public IReadOnlyList<GraphNode> Members { get; }
        public IReadOnlyList<SourceLocation> Locations { get; }

        internal CycleFinding(CycleLevel level, GraphViewKind view, IEnumerable<GraphNode> members,
            IEnumerable<SourceLocation> locations)
        {
            Level = level;
            View = view;
            Members = Array.AsReadOnly(members.ToArray());
            Locations = Array.AsReadOnly(locations.GroupBy(location => (location.AssetPath, location.Line, location.Column))
                .Select(group => group.First()).OrderBy(location => location.AssetPath, StringComparer.Ordinal)
                .ThenBy(location => location.Line).ThenBy(location => location.Column).ToArray());
        }
    }

    public sealed class CrossAssemblyUsage
    {
        public string Source { get; }
        public string Target { get; }
        public int Relationships { get; }
        public int Occurrences { get; }

        internal CrossAssemblyUsage(string source, string target, IReadOnlyCollection<GraphEvidence> evidence)
        {
            Source = source;
            Target = target;
            Relationships = evidence.Select(item => item.Relationship).Distinct().Count();
            Occurrences = evidence.Count;
        }
    }

    public sealed class DiagnosticsReport
    {
        public DiagnosticsScope Scope { get; }
        public GraphViewKind View { get; }
        public GraphProjection Graph { get; }
        public IReadOnlyList<CycleFinding> Cycles { get; }
        public IReadOnlyDictionary<string, Coupling> Metrics { get; }
        public IReadOnlyList<GraphNode> HighCoupling { get; }
        public IReadOnlyList<GraphNode> Isolated { get; }
        public IReadOnlyList<GraphEvidence> ObservedEvidence { get; }
        public IReadOnlyList<CrossAssemblyUsage> CrossAssembly { get; }
        public IReadOnlyList<DependencyEvidence> Unresolved { get; }

        internal DiagnosticsReport(DiagnosticsScope scope, GraphViewKind view, GraphProjection graph,
            IEnumerable<CycleFinding> cycles, IReadOnlyDictionary<string, Coupling> metrics,
            int threshold, IEnumerable<GraphEvidence> observedEvidence, IEnumerable<CrossAssemblyUsage> crossAssembly,
            IEnumerable<DependencyEvidence> unresolved)
        {
            Scope = scope;
            View = view;
            Graph = graph;
            Cycles = Array.AsReadOnly(cycles.ToArray());
            Metrics = metrics;
            HighCoupling = Array.AsReadOnly(graph.Nodes.Where(node => metrics[node.Id].ReachesThreshold(threshold)).ToArray());
            Isolated = Array.AsReadOnly(graph.Nodes.Where(node => metrics[node.Id].IsIsolated).ToArray());
            ObservedEvidence = Array.AsReadOnly(observedEvidence.ToArray());
            CrossAssembly = Array.AsReadOnly(crossAssembly.ToArray());
            Unresolved = Array.AsReadOnly(unresolved.ToArray());
        }
    }

    public static class GraphDiagnostics
    {
        public static DiagnosticsReport Analyze(AnalysisSnapshot snapshot, GraphProjection visible,
            GraphViewKind view, DiagnosticsScope scope, int threshold)
        {
            var whole = scope == DiagnosticsScope.WholeSnapshot;
            var graph = whole ? GraphProjection.Create(snapshot, GraphViewKind.Class) : visible;
            var level = whole ? GraphViewKind.Class : view;
            var edges = AllEdges(graph).Where(edge => edge.Evidence.Any(item => item.Relationship.IsConfirmed)).ToArray();
            var directed = BuildGraph(graph, edges);
            var observed = edges.SelectMany(edge => edge.Evidence).Where(item => item.Relationship.IsConfirmed)
                .GroupBy(item => item.Occurrence).Select(group => group.First()).ToArray();
            var cycles = FindCycles(graph, directed, edges, level, declarations: false).ToList();
            if (whole || view == GraphViewKind.Assembly)
            {
                var assemblyGraph = whole ? GraphProjection.Create(snapshot, GraphViewKind.Assembly) : graph;
                var declarations = AllEdges(assemblyGraph).Where(edge => edge.DeclaredReferences.Count > 0).ToArray();
                cycles.AddRange(FindCycles(assemblyGraph, BuildGraph(assemblyGraph, declarations), declarations,
                    GraphViewKind.Assembly, declarations: true));
            }

            var unresolved = whole
                ? snapshot.Relationships.Where(relationship => !relationship.IsResolved).SelectMany(relationship => relationship.Evidence)
                : graph.Issues.Where(issue => issue.Kind == ProjectionIssueKind.Unresolved).Select(issue => issue.Evidence.Occurrence);
            return new DiagnosticsReport(scope, level, graph, cycles, CouplingMetrics.Measure(directed), threshold,
                observed, FindCrossAssembly(snapshot, observed), unresolved.Distinct());
        }

        private static IEnumerable<GraphEdge> AllEdges(GraphProjection graph) =>
            graph.Edges.Where(edge => !edge.IsInternal).Concat(graph.InternalEdges);

        private static DirectedGraph BuildGraph(GraphProjection graph, IEnumerable<GraphEdge> edges) =>
            new DirectedGraph(graph.Nodes.Select(node => node.Id), edges.Select(edge => (edge.SourceId, edge.TargetId)));

        private static IEnumerable<CycleFinding> FindCycles(GraphProjection graph, DirectedGraph directed,
            IReadOnlyList<GraphEdge> edges, GraphViewKind view, bool declarations)
        {
            var nodes = graph.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
            var edgesBySource = edges.ToLookup(edge => edge.SourceId, StringComparer.Ordinal);
            foreach (var component in directed.StronglyConnectedComponents())
            {
                var set = component.ToHashSet(StringComparer.Ordinal);
                var links = component.SelectMany(id => edgesBySource[id]).Where(edge => set.Contains(edge.TargetId)).ToArray();
                if (component.Count == 1 && !links.Any(edge => IsMeaningfulSelfLoop(edge, view, declarations)))
                    continue;

                var members = component.Select(id => nodes[id]).ToArray();
                if (declarations)
                {
                    yield return new CycleFinding(CycleLevel.AssemblyDeclarations, view, members,
                        members.SelectMany(node => node.Locations)
                            .Where(location => location.AssetPath.EndsWith(".asmdef", StringComparison.Ordinal)));
                    continue;
                }

                var level = view == GraphViewKind.Class ? CycleLevel.SourceTypes :
                    HasUnderlyingCycleAcrossGroups(links) ? CycleLevel.Projected : CycleLevel.AggregateOnly;
                var evidenceLinks = component.Count == 1
                    ? links.SelectMany(edge => edge.Evidence).Where(item => IsExplicitSelfKind(item.Relationship.Kind))
                    : links.SelectMany(edge => edge.Evidence);
                yield return new CycleFinding(level, view, members, evidenceLinks.Select(item => item.Occurrence.Source));
            }
        }

        private static bool HasUnderlyingCycleAcrossGroups(IEnumerable<GraphEdge> edges)
        {
            var sites = edges.SelectMany(edge => edge.Evidence.Select(item => (edge.IsInternal, item.Relationship)))
                .Where(site => site.Relationship.IsConfirmed).ToArray();
            var links = sites.Select(site => (Source: site.Relationship.SourceTypeId, Target: site.Relationship.TargetTypeId));
            var types = links.SelectMany(link => new[] { link.Source, link.Target });
            var graph = new DirectedGraph(types, links);
            var membership = new Dictionary<string, int>(StringComparer.Ordinal);
            var components = graph.StronglyConnectedComponents();
            for (var index = 0; index < components.Count; index++)
                foreach (var type in components[index])
                    membership.Add(type, index);
            return sites.Any(site => !site.IsInternal && site.Relationship.SourceTypeId != site.Relationship.TargetTypeId &&
                membership[site.Relationship.SourceTypeId] == membership[site.Relationship.TargetTypeId]);
        }

        private static bool IsMeaningfulSelfLoop(GraphEdge edge, GraphViewKind view, bool declarations) =>
            edge.IsInternal && (declarations || (view == GraphViewKind.Class &&
                edge.Evidence.Any(item => IsExplicitSelfKind(item.Relationship.Kind))));

        private static bool IsExplicitSelfKind(DependencyKind kind) =>
            kind == DependencyKind.FieldType || kind == DependencyKind.PropertyType ||
            kind == DependencyKind.Inheritance || kind == DependencyKind.InterfaceImplementation;

        private static IEnumerable<CrossAssemblyUsage> FindCrossAssembly(AnalysisSnapshot snapshot,
            IEnumerable<GraphEvidence> evidence)
        {
            var types = snapshot.Types.ToDictionary(type => type.Id, StringComparer.Ordinal);
            var names = snapshot.Assemblies.ToDictionary(assembly => assembly.Id, assembly => assembly.Name, StringComparer.Ordinal);
            var groups = evidence.Where(item => types.ContainsKey(item.Relationship.SourceTypeId) &&
                    types.ContainsKey(item.Relationship.TargetTypeId))
                .GroupBy(item => (Source: types[item.Relationship.SourceTypeId].AssemblyId,
                    Target: types[item.Relationship.TargetTypeId].AssemblyId))
                .Where(group => group.Key.Source != group.Key.Target)
                .OrderBy(group => group.Key.Source, StringComparer.Ordinal).ThenBy(group => group.Key.Target, StringComparer.Ordinal);
            return groups.Select(group => new CrossAssemblyUsage(Name(group.Key.Source), Name(group.Key.Target), group.ToArray()));

            string Name(string id) => names.TryGetValue(id, out var name) ? name : id;
        }
    }
}
