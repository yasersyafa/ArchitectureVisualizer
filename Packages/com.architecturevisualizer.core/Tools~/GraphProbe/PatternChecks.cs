using System;
using System.IO;
using System.Linq;
using System.Text;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Diagnostics.Rules;
using ArchitectureVisualizer.Diagnostics.Services;
using ArchitectureVisualizer.Infrastructure.Export;

internal static class PatternChecks
{
    public static void Run(AnalysisSnapshot snapshot)
    {
        var graph = Project(DependencyConfidence.Inferred);
        var edge = graph.Edges.Single(item => !item.IsInternal);
        var service = graph.Nodes.Single(node => node.Label == "Service");
        var contract = graph.Nodes.Single(node => node.Label == "IService");
        Require(edge.SourceId == contract.Id && edge.TargetId == service.Id && edge.InferredOccurrenceCount == 1 &&
            !edge.HasObservedUsage, "Expected the inferred interface-to-implementation link only.");
        Require(Project(DependencyConfidence.Confirmed).Edges.All(item => item.InferredOccurrenceCount == 0),
            "Confirmed filtering must exclude inferred evidence.");
        Require(Project(DependencyConfidence.Unresolved).Issues.Count(issue =>
            issue.Evidence.Relationship.Kind is DependencyKind.ServiceLookup or DependencyKind.ServiceRegistration) == 2,
            "Unresolved lookup and registration must stay visible as evidence.");

        var full = Project(DependencyConfidence.All);
        var report = GraphDiagnostics.Analyze(snapshot, full, GraphViewKind.Class, DiagnosticsScope.WholeSnapshot, 0);
        Require(report.Metrics[contract.Id].Ce == 0 && report.Cycles.All(cycle =>
            cycle.Members.All(member => member.Id != contract.Id)), "Inferred links must stay outside confirmed diagnostics.");
        var rule = new ArchitectureRule("pattern-fixture", true, RuleEffect.Deny,
            new RuleSelector(namespacePrefix: "AvPatterns"), new RuleSelector(namespacePrefix: "AvPatterns"));
        Require(RuleEvaluator.Evaluate(snapshot, report, new[] { rule }).All(item => item.Kind != DependencyKind.InferredServiceBinding),
            "Inferred bindings must stay outside rules.");

        foreach (var format in Enum.GetValues<ExportFormat>())
        {
            using var output = new MemoryStream();
            GraphExporter.Write(output, snapshot, graph, GraphViewKind.Class, ExportScope.VisibleGraph, format);
            Require(Encoding.UTF8.GetString(output.ToArray()).Contains("inferred", StringComparison.OrdinalIgnoreCase),
                $"{format} must label inferred evidence.");
        }
        Console.WriteLine("PASS: pattern confidence filtering, confirmed diagnostics and rules, and export labels");

        var eventRoles = full.Edges.SelectMany(edge => edge.Evidence).Where(item =>
            item.Relationship.Kind is DependencyKind.EventBusPublish or DependencyKind.EventBusSubscribe).ToArray();
        var eventId = full.Nodes.Single(node => node.Label == "Updated").Id;
        Require(eventRoles.Length == 3 && eventRoles.All(item => item.Relationship.TargetTypeId == eventId) &&
            eventRoles.Select(item => item.Relationship.Kind).Distinct().Count() == 2,
            "The graph must retain distinct event roles pointing only to the event type.");
        foreach (var format in new[] { ExportFormat.Json, ExportFormat.Csv })
        {
            using var output = new MemoryStream();
            GraphExporter.Write(output, snapshot, full, GraphViewKind.Class, ExportScope.VisibleGraph, format);
            var contents = Encoding.UTF8.GetString(output.ToArray());
            Require(contents.Contains("EventBusPublish", StringComparison.Ordinal) &&
                contents.Contains("EventBusSubscribe", StringComparison.Ordinal), $"{format} must preserve both event roles.");
        }
        Console.WriteLine("PASS: event role projection and JSON/CSV metadata without delivery edges");

        var singleton = graph.Edges.Single(item => item.IsInternal);
        var inferredReport = GraphDiagnostics.Analyze(snapshot, graph, GraphViewKind.Class, DiagnosticsScope.VisibleGraph, 0);
        Require(singleton.Evidence.All(item => item.Relationship.Kind == DependencyKind.InferredSingletonRole) &&
            singleton.InferredOccurrenceCount == 2 && inferredReport.Cycles.Count == 0 &&
            inferredReport.Metrics[singleton.SourceId].IsIsolated, "Singleton role is inferred, outside confirmed diagnostics.");
        var states = Project(DependencyConfidence.Confirmed).Edges.SelectMany(item => item.Evidence).ToArray();
        Require(states.Count(item => item.Relationship.Kind == DependencyKind.StateContract) == 7 &&
            states.Count(item => item.Relationship.Kind == DependencyKind.StateTransition) == 3,
            "Confirmed state contracts and explicit concrete state targets must remain separate.");
        Console.WriteLine("PASS: inferred singleton roles and confirmed state relationships stay separate");

        GraphProjection Project(DependencyConfidence confidence) => GraphProjection.Create(snapshot,
            new GraphQuery { View = GraphViewKind.Class, Confidence = confidence, ShowInternal = true });
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
