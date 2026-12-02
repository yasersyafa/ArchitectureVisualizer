using System;
using System.Collections.Generic;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using UnityEngine.UIElements;

namespace ArchitectureVisualizer.Editor.Views
{
    internal sealed class DependencyInspector : ScrollView
    {
        private readonly Action<GraphEdge> _selectEdge;
        private readonly Action<SourceLocation> _openSource;
        private readonly Action<GraphNode, GraphViewKind> _drill;
        private readonly Action<GraphNode> _focus;

        public DependencyInspector(Action<GraphEdge> selectEdge, Action<SourceLocation> openSource,
            Action<GraphNode, GraphViewKind> drill, Action<GraphNode> focus)
        {
            name = "av-inspector";
            AddToClassList("av-inspector");
            _selectEdge = selectEdge;
            _openSource = openSource;
            _drill = drill;
            _focus = focus;
        }

        public void Show(GraphProjection graph, GraphNode node, GraphEdge edge, AnalysisSnapshot snapshot,
            GraphViewKind view, bool canDrill)
        {
            contentContainer.Clear();
            if (edge != null)
            {
                Heading($"{NodeLabel(graph, edge.SourceId)} → {NodeLabel(graph, edge.TargetId)}");
                if (edge.DeclaredReferences.Count > 0)
                {
                    var declarationState = edge.OccurrenceCount > 0 ? "Declared reference" :
                        edge.HasObservedUsage ? "Declared reference · observed usage filtered" :
                            "Declared reference · no detected usage in this scope";
                    Text(declarationState);
                    foreach (var declaration in edge.DeclaredReferences)
                        Text(declaration);
                }
                if (edge.OccurrenceCount > 0)
                    Text($"Observed · {edge.RelationshipCount} relationships · {edge.OccurrenceCount} occurrences");
                foreach (var evidence in edge.Evidence)
                {
                    Text($"{evidence.Relationship.Kind} · {evidence.Occurrence.TargetSymbol}");
                    Add(LocationButton(evidence.Occurrence.Source));
                }
                return;
            }

            if (node != null)
            {
                Heading(node.Label);
                Text(node.Detail);
                if (node.IsBoundary)
                    Text("Boundary dependency");
                foreach (var location in node.Locations)
                    Add(LocationButton(location));
                Add(new Button(() => _focus(node)) { name = "av-focus", text = "Focus neighborhood" });
                if (view == GraphViewKind.Folder || view == GraphViewKind.Namespace || view == GraphViewKind.Assembly)
                    AddMembers(node, view, canDrill);
                AddEdges("Incoming", graph, graph.Edges.Where(item => item.TargetId == node.Id && !item.IsInternal),
                    item => item.SourceId);
                AddEdges("Outgoing", graph, graph.Edges.Where(item => item.SourceId == node.Id && !item.IsInternal),
                    item => item.TargetId);
                var internalEdge = graph.InternalEdges.FirstOrDefault(item => item.SourceId == node.Id);
                if (internalEdge != null)
                    Add(new Button(() => _selectEdge(internalEdge))
                        { name = "av-inspect-internal", text = $"Internal dependencies ({internalEdge.OccurrenceCount})" });
                if (node.UnresolvedDeclarations.Count > 0)
                {
                    var unresolved = new Foldout { text = $"Unresolved declarations ({node.UnresolvedDeclarations.Count})" };
                    foreach (var declaration in node.UnresolvedDeclarations)
                        unresolved.Add(new Label(declaration));
                    Add(unresolved);
                }
                AddIssues(graph.Issues.Where(issue => issue.SourceNodeId == node.Id));
                return;
            }

            Heading("Dependencies");
            if (snapshot == null)
                return;
            if (snapshot.Diagnostics.Count > 0)
            {
                var foldout = new Foldout { text = $"Whole-scan diagnostics ({snapshot.Diagnostics.Count})", value = snapshot.IsPartial };
                foreach (var diagnostic in snapshot.Diagnostics)
                {
                    var label = new Label($"{diagnostic.Code} · {diagnostic.Assembly}\n{diagnostic.Message}");
                    label.AddToClassList("av-detail");
                    foldout.Add(label);
                    if (diagnostic.Source != null)
                        foldout.Add(LocationButton(diagnostic.Source));
                }
                Add(foldout);
            }
        }

        private void AddMembers(GraphNode node, GraphViewKind view, bool canDrill)
        {
            if (canDrill)
                Add(new Button(() => _drill(node, view)) { name = "av-drill-group", text = "Drill into group" });
            if (node.Files.Count > 0)
                Add(new Button(() => _drill(node, GraphViewKind.Script))
                    { name = "av-drill-scripts", text = $"View scripts ({node.Files.Count})" });
            if (node.Types.Any(type => !type.IsBoundary))
                Add(new Button(() => _drill(node, GraphViewKind.Class))
                    { name = "av-drill-classes", text = $"View classes ({node.Types.Count(type => !type.IsBoundary)})" });
        }

        private void AddEdges(string title, GraphProjection graph, IEnumerable<GraphEdge> edges,
            Func<GraphEdge, string> peer)
        {
            var items = edges.ToArray();
            var foldout = new Foldout { text = $"{title} ({items.Length})", value = items.Length > 0 };
            foreach (var edge in items)
            {
                foldout.Add(new Button(() => _selectEdge(edge))
                {
                    text = edge.DeclaredReferences.Count > 0
                        ? $"{NodeLabel(graph, peer(edge))} · Declared" +
                            (edge.OccurrenceCount > 0 ? $" + {edge.OccurrenceCount} observed" : string.Empty)
                        : $"{NodeLabel(graph, peer(edge))} · {edge.OccurrenceCount}"
                });
            }
            Add(foldout);
        }

        private void AddIssues(IEnumerable<ProjectionIssue> issues)
        {
            foreach (var group in issues.GroupBy(issue => issue.Kind).OrderBy(group => group.Key))
            {
                var title = group.Key switch
                {
                    ProjectionIssueKind.Unresolved => "Unresolved",
                    ProjectionIssueKind.AmbiguousTarget => "Ambiguous target file",
                    _ => "Outside current scope"
                };
                var foldout = new Foldout { text = $"{title} ({group.Count()})", value = false };
                foreach (var issue in group)
                {
                    var target = new Label(issue.Evidence.Occurrence.TargetSymbol);
                    target.AddToClassList("av-detail");
                    foldout.Add(target);
                    foldout.Add(LocationButton(issue.Evidence.Occurrence.Source));
                    foreach (var candidate in issue.CandidateLocations)
                        foldout.Add(LocationButton(candidate));
                }
                Add(foldout);
            }
        }

        private Button LocationButton(SourceLocation location)
        {
            var button = new Button(() => _openSource(location))
            {
                name = "av-source",
                text = location.ToString(),
                tooltip = location.ToString(),
                userData = location
            };
            button.AddToClassList("av-source");
            return button;
        }

        private void Heading(string text)
        {
            var label = new Label(text);
            label.AddToClassList("av-inspector-title");
            Add(label);
        }

        private void Text(string text)
        {
            var label = new Label(text);
            label.AddToClassList("av-detail");
            Add(label);
        }

        private static string NodeLabel(GraphProjection graph, string id) => graph.Nodes.First(node => node.Id == id).Label;
    }
}
