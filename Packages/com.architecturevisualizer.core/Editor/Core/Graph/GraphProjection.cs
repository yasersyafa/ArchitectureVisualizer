using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArchitectureVisualizer.Core.Models;

namespace ArchitectureVisualizer.Core.Graph
{
    public enum GraphViewKind { Script, Class }

    public sealed class GraphNode
    {
        public string Id { get; }
        public string Label { get; }
        public string Detail { get; }
        public IReadOnlyList<SourceLocation> Locations { get; }

        internal GraphNode(string id, string label, string detail, IReadOnlyList<SourceLocation> locations)
        {
            Id = id;
            Label = label;
            Detail = detail;
            Locations = locations;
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
        public IReadOnlyList<GraphEvidence> Evidence { get; }

        internal GraphEdge(string source, string target, List<GraphEvidence> evidence)
        {
            SourceId = source;
            TargetId = target;
            RelationshipCount = evidence.Select(item => item.Relationship).Distinct().Count();
            Evidence = evidence.AsReadOnly();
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

        private GraphProjection(IEnumerable<GraphNode> nodes, IEnumerable<GraphEdge> edges, List<ProjectionIssue> issues)
        {
            Nodes = Array.AsReadOnly(nodes.OrderBy(node => node.Id, StringComparer.Ordinal).ToArray());
            Edges = Array.AsReadOnly(edges.OrderBy(edge => edge.SourceId, StringComparer.Ordinal)
                .ThenBy(edge => edge.TargetId, StringComparer.Ordinal).ToArray());
            Issues = issues.AsReadOnly();
        }

        public static GraphProjection Create(AnalysisSnapshot snapshot, GraphViewKind view)
        {
            var scripts = view == GraphViewKind.Script;
            var files = snapshot.Files.ToDictionary(file => file.Path, StringComparer.Ordinal);
            var types = snapshot.Types.Where(type => !type.IsBoundary).ToDictionary(type => type.Id, StringComparer.Ordinal);
            var edges = new Dictionary<(string Source, string Target), List<GraphEvidence>>();
            var issues = new List<ProjectionIssue>();
            foreach (var relationship in snapshot.Relationships)
            {
                foreach (var occurrence in relationship.Evidence)
                {
                    var source = scripts ? occurrence.SourceFileId : relationship.SourceTypeId;
                    var evidence = new GraphEvidence(relationship, occurrence);
                    var candidates = occurrence.Targets;
                    if (!relationship.IsResolved)
                    {
                        issues.Add(new ProjectionIssue(source, ProjectionIssueKind.Unresolved, evidence, candidates));
                        continue;
                    }

                    types.TryGetValue(relationship.TargetTypeId, out var type);
                    if (candidates.Count == 0 && type != null)
                        candidates = type.Declarations;

                    string target;
                    if (scripts)
                    {
                        var targetPaths = candidates.Select(candidate => candidate.AssetPath)
                            .Distinct(StringComparer.Ordinal).ToArray();
                        if (targetPaths.Length > 1)
                        {
                            issues.Add(new ProjectionIssue(source, ProjectionIssueKind.AmbiguousTarget, evidence, candidates));
                            continue;
                        }

                        target = targetPaths.Length == 1 && files.TryGetValue(targetPaths[0], out var file) ? file.Id : null;
                    }
                    else
                    {
                        target = type?.Id;
                    }

                    if (target == null)
                    {
                        issues.Add(new ProjectionIssue(source, ProjectionIssueKind.OutsideScope, evidence, candidates));
                        continue;
                    }

                    // An intra-node reference remains available in the snapshot.
                    if (source == target)
                        continue;

                    if (!edges.TryGetValue((source, target), out var occurrences))
                    {
                        occurrences = new List<GraphEvidence>();
                        edges.Add((source, target), occurrences);
                    }

                    occurrences.Add(evidence);
                }
            }

            var nodes = scripts
                ? files.Values.Select(file => new GraphNode(file.Id, Path.GetFileName(file.Path), file.Path,
                    Array.AsReadOnly(new[] { new SourceLocation(file.Path, 1, 1, 0, 0) })))
                : types.Values.Select(type => new GraphNode(type.Id,
                    type.MetadataName.Substring(type.Namespace.Length == 0 ? 0 : type.Namespace.Length + 1),
                    $"{type.Kind} {type.MetadataName}\n{type.AssemblyId}", type.Declarations));
            return new GraphProjection(nodes,
                edges.Select(pair => new GraphEdge(pair.Key.Source, pair.Key.Target, pair.Value)), issues);
        }
    }
}
