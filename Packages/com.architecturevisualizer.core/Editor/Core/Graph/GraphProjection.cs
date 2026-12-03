using System;
using System.Collections.Generic;
using System.Linq;
using ArchitectureVisualizer.Core.Models;

namespace ArchitectureVisualizer.Core.Graph
{
    public sealed class GraphNode
    {
        public string Id { get; }
        public string Label { get; }
        public string Detail { get; }
        public IReadOnlyList<SourceLocation> Locations { get; }
        public string GroupPath { get; }
        public bool IsBoundary { get; }
        public IReadOnlyList<FileRecord> Files { get; }
        public IReadOnlyList<TypeRecord> Types { get; }
        public IReadOnlyList<string> UnresolvedDeclarations { get; }

        internal GraphNode(string id, string label, string detail, IEnumerable<SourceLocation> locations,
            string groupPath, bool isBoundary, IEnumerable<FileRecord> files, IEnumerable<TypeRecord> types,
            IEnumerable<string> unresolvedDeclarations)
        {
            Id = id;
            Label = label;
            Detail = detail;
            GroupPath = groupPath;
            IsBoundary = isBoundary;
            Locations = Array.AsReadOnly(locations.ToArray());
            Files = Array.AsReadOnly(files.OrderBy(file => file.Path, StringComparer.Ordinal).ToArray());
            Types = Array.AsReadOnly(types.OrderBy(type => type.Id, StringComparer.Ordinal).ToArray());
            UnresolvedDeclarations = Array.AsReadOnly(unresolvedDeclarations.OrderBy(value => value, StringComparer.Ordinal).ToArray());
        }
    }

    public sealed class GraphEvidence
    {
        public DependencyRelationship Relationship { get; }
        public DependencyEvidence Occurrence { get; }

        internal GraphEvidence(DependencyRelationship relationship, DependencyEvidence occurrence)
        {
            Relationship = relationship;
            Occurrence = occurrence;
        }
    }

    public sealed class GraphEdge
    {
        public string SourceId { get; }
        public string TargetId { get; }
        public int RelationshipCount { get; }
        public int OccurrenceCount => Evidence.Count;
        public int InferredOccurrenceCount { get; }
        public IReadOnlyList<GraphEvidence> Evidence { get; }
        public IReadOnlyList<string> DeclaredReferences { get; }
        public bool HasObservedUsage { get; }
        public bool IsInternal => SourceId == TargetId;

        internal GraphEdge(string source, string target, List<GraphEvidence> evidence, IEnumerable<string> declarations,
            bool hasObservedUsage)
        {
            SourceId = source;
            TargetId = target;
            RelationshipCount = evidence.Select(item => item.Relationship).Distinct().Count();
            InferredOccurrenceCount = evidence.Count(item => item.Relationship.IsInferred);
            Evidence = evidence.AsReadOnly();
            DeclaredReferences = Array.AsReadOnly(declarations.OrderBy(value => value, StringComparer.Ordinal).ToArray());
            HasObservedUsage = hasObservedUsage;
        }
    }

    public enum ProjectionIssueKind { Unresolved, AmbiguousTarget, OutsideScope }

    public sealed class ProjectionIssue
    {
        public string SourceNodeId { get; }
        public ProjectionIssueKind Kind { get; }
        public GraphEvidence Evidence { get; }
        public IReadOnlyList<SourceLocation> CandidateLocations { get; }

        internal ProjectionIssue(string source, ProjectionIssueKind kind, GraphEvidence evidence,
            IReadOnlyList<SourceLocation> candidates)
        {
            SourceNodeId = source;
            Kind = kind;
            Evidence = evidence;
            CandidateLocations = candidates;
        }
    }

    public sealed class GraphProjection
    {
        public IReadOnlyList<GraphNode> Nodes { get; }
        public IReadOnlyList<GraphEdge> Edges { get; }
        public IReadOnlyList<ProjectionIssue> Issues { get; }
        public IReadOnlyList<GraphEdge> InternalEdges { get; }
        public int TotalNodeCount { get; }
        public int TotalEdgeCount { get; }

        internal GraphProjection(IEnumerable<GraphNode> nodes, IEnumerable<GraphEdge> edges,
            IEnumerable<GraphEdge> internalEdges, IEnumerable<ProjectionIssue> issues, int totalNodes, int totalEdges)
        {
            Nodes = Array.AsReadOnly(nodes.OrderBy(node => node.Id, StringComparer.Ordinal).ToArray());
            Edges = Array.AsReadOnly(edges.OrderBy(edge => edge.SourceId, StringComparer.Ordinal)
                .ThenBy(edge => edge.TargetId, StringComparer.Ordinal).ToArray());
            InternalEdges = Array.AsReadOnly(internalEdges.OrderBy(edge => edge.SourceId, StringComparer.Ordinal).ToArray());
            Issues = Array.AsReadOnly(issues.ToArray());
            TotalNodeCount = totalNodes;
            TotalEdgeCount = totalEdges;
        }

        public static GraphProjection Create(AnalysisSnapshot snapshot, GraphViewKind view) =>
            Create(snapshot, new GraphQuery { View = view });

        public static GraphProjection Create(AnalysisSnapshot snapshot, GraphQuery query) =>
            new GraphProjector(snapshot, query).Project();
    }
}
