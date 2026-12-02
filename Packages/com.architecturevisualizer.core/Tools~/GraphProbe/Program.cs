using System;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;

var snapshot = ScanProtocol.Read<AnalysisSnapshot>(Console.OpenStandardInput());
if (args.FirstOrDefault() == "--patterns")
{
    PatternChecks.Run(snapshot);
    return;
}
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
var grid = GraphLayout.Compute(classes, GraphLayoutPreset.Grid);
var gridRepeat = GraphLayout.Compute(classes, GraphLayoutPreset.Grid);
Require(grid.Count == classes.Nodes.Count && grid.Values.Select(point => (point.X, point.Y)).Distinct().Count() == grid.Count &&
        grid.All(item => item.Value.X == gridRepeat[item.Key].X && item.Value.Y == gridRepeat[item.Key].Y) &&
        grid.Any(item => item.Value.X != layout[item.Key].X || item.Value.Y != layout[item.Key].Y),
    "The alternate grid must place every node deterministically on a distinct cell and differ from the hierarchy.");
Console.WriteLine("PASS: alternate grid places all nodes in separate deterministic cells");
ArchitectureChecks.Run();
DiagnosticsChecks.Run();
RuleChecks.Run();

var scans = new ScanGeneration();
using var firstScan = scans.Begin();
Require(scans.IsCurrent(firstScan), "The initial scan must own publication.");
var lastPublished = snapshot;
Require(scans.Finish(firstScan), "A completed scan must relinquish ownership.");
using var canceled = scans.Begin();
Require(scans.Cancel() && canceled.IsCancellationRequested, "Cancel must signal the worker.");
if (scans.IsCurrent(canceled))
    lastPublished = null;
Require(ReferenceEquals(lastPublished, snapshot), "A canceled scan must preserve the last snapshot.");
using var stale = scans.Begin();
using var replacement = scans.Begin();
Require(stale.IsCancellationRequested && !scans.Finish(stale) && scans.IsCurrent(replacement),
    "Superseded work cannot publish or finish a newer scan.");
Require(scans.Finish(replacement) && !scans.IsRunning, "The replacement scan must complete normally.");
Console.WriteLine("PASS: cancellation and superseded scan generations preserve publication ownership");

var refresh = new ScanRefreshSchedule();
refresh.Queue(1);
refresh.Queue(1.5);
Require(!refresh.TryTake(2, false) && !refresh.TryTake(2.5, true),
    "A newer change must debounce the previous event and compilation must block refresh.");
Require(refresh.TryTake(2.5, false) && !refresh.TryTake(3, false), "A burst must trigger exactly one refresh.");
refresh.Queue(4);
refresh.Clear();
Require(!refresh.TryTake(9, false), "Clearing a pending refresh must suppress it.");
Console.WriteLine("PASS: debounced project refresh coalesces events and defers while blocked");
ExportChecks.Run(args.FirstOrDefault());

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}
