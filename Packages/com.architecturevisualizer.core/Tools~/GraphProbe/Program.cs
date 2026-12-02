using System;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;

var snapshot = ScanProtocol.Read<AnalysisSnapshot>(Console.OpenStandardInput());
var scripts = GraphProjection.Create(snapshot, GraphViewKind.Script);
var scriptEdge = scripts.Edges.Single(edge => edge.SourceId == "Assets/A.cs" && edge.TargetId == "Assets/B.cs");
Require(scriptEdge.Evidence.Any(evidence => evidence.Relationship.Kind == DependencyKind.Invocation),
    "A's invocation should point to B's actual method file.");
Require(scriptEdge.Evidence.All(evidence => evidence.Relationship.Kind != DependencyKind.FieldType) &&
        scripts.Edges.All(edge => edge.SourceId != "Assets/A.cs" || edge.TargetId != "Assets/B.Part.cs"),
    "Ambiguous references must not produce confirmed Script edges.");
var ambiguous = scripts.Issues.Where(issue => issue.SourceNodeId == "Assets/A.cs" &&
    issue.Kind == ProjectionIssueKind.AmbiguousTarget &&
    issue.Evidence.Relationship.Kind == DependencyKind.FieldType).ToArray();
Require(ambiguous.Length == 2 && ambiguous.All(issue => issue.CandidateLocations.Count == 2),
    "Both field occurrences must expose the two possible target files.");
Require(scripts.Issues.Any(issue => issue.Kind == ProjectionIssueKind.Unresolved &&
    issue.Evidence.Relationship.UnresolvedTarget == "Missing"), "Expected an unresolved reference in the graph.");
Console.WriteLine("PASS: Script projection retains concrete targets, partial ambiguity and unresolved evidence");

var classes = GraphProjection.Create(snapshot, GraphViewKind.Class);
var a = classes.Nodes.Single(node => node.Label == "A");
var b = classes.Nodes.Single(node => node.Detail.StartsWith("Class Api.B\n", StringComparison.Ordinal));
var classEdge = classes.Edges.Single(edge => edge.SourceId == a.Id && edge.TargetId == b.Id);
Require(b.Locations.Count == 2 && classEdge.Evidence.Count(item => item.Relationship.Kind == DependencyKind.FieldType) == 2,
    "The Class projection should combine both partial declarations and keep both field occurrences.");
Require(classEdge.RelationshipCount < classEdge.OccurrenceCount &&
        classEdge.RelationshipCount == classEdge.Evidence.Select(item => item.Relationship).Distinct().Count(),
    "Relationships and occurrences must have distinct, correct counts.");
Require(!classes.Edges.Any(edge => edge.SourceId == b.Id && edge.TargetId == a.Id),
    "Dependency direction was reversed.");
Console.WriteLine("PASS: Class projection preserves direction and separates relationship and occurrence counts");

var cycleA = classes.Nodes.Single(node => node.Label == "CycleA").Id;
var cycleB = classes.Nodes.Single(node => node.Label == "CycleB").Id;
var isolated = classes.Nodes.Single(node => node.Label == "Isolated").Id;
var layout = GraphLayout.Compute(classes);
var repeated = GraphLayout.Compute(classes);
Require(layout.Keys.All(id => layout[id].X == repeated[id].X && layout[id].Y == repeated[id].Y),
    "The layout must be deterministic.");
Require(layout[cycleA].X == layout[cycleB].X && layout[cycleA].Y != layout[cycleB].Y &&
        layout[a.Id].X < layout[b.Id].X && layout.ContainsKey(isolated), "Expected hierarchical SCC layout.");
Require(layout.Values.Select(value => (value.X, value.Y)).Distinct().Count() == classes.Nodes.Count,
    "The fixture has overlapping nodes.");
var vertical = GraphLayout.Compute(classes, topToBottom: true);
Require(vertical[a.Id].Y < vertical[b.Id].Y, "Expected the same hierarchy in top-to-bottom orientation.");
Console.WriteLine("PASS: deterministic, non-overlapping layout for cycles and disconnected nodes in both orientations");
ArchitectureChecks.Run();
DiagnosticsChecks.Run();
RuleChecks.Run();

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}
