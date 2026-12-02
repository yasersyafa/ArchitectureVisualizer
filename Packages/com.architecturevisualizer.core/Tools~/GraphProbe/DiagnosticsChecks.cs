using System;
using System.Collections.Generic;
using System.Linq;
using ArchitectureVisualizer.Core.Enums;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Diagnostics.Services;

internal static class DiagnosticsChecks
{
    public static void Run()
    {
        var snapshot = Fixture(crossTypeCycle: false);
        var folders = GraphProjection.Create(snapshot, GraphViewKind.Folder);
        var visible = GraphDiagnostics.Analyze(snapshot, folders, GraphViewKind.Folder, DiagnosticsScope.VisibleGraph, 1);
        var aggregate = visible.Cycles.Single();
        Require(aggregate.Level == CycleLevel.AggregateOnly && aggregate.View == GraphViewKind.Folder &&
            aggregate.Members.Select(node => node.Label).OrderBy(label => label).SequenceEqual(new[] { "Alpha", "Beta" }),
            "Grouped reciprocal arrows with unrelated underlying type endpoints are aggregate-only.");
        Require(aggregate.Locations.Any(location => location.AssetPath == "Assets/Alpha/Left.cs"),
            "Cycle evidence must keep the source path.");
        var coupling = visible.Metrics["folder:Assets/Alpha"];
        Require(coupling.Ca == 1 && coupling.Ce == 1 && coupling.Instability == 0.5 &&
            visible.HighCoupling.Count == 2, "Group metrics should count unique other neighbors and honor the threshold.");
        var disconnected = visible.Isolated.Single();
        Require(disconnected.Label == "Islands" && !visible.Metrics[disconnected.Id].Instability.HasValue,
            "An isolated node has no defined instability.");

        var whole = GraphDiagnostics.Analyze(snapshot, folders, GraphViewKind.Folder, DiagnosticsScope.WholeSnapshot, 0);
        var sourceCycle = whole.Cycles.Single(finding => finding.Level == CycleLevel.SourceTypes);
        Require(sourceCycle.Members.Single().Id == "Right", "Only explicit self-type references should be reported as self cycles.");
        var declarationCycle = whole.Cycles.Single(finding => finding.Level == CycleLevel.AssemblyDeclarations);
        Require(declarationCycle.Members.Count == 2 && declarationCycle.Locations.Count == 2,
            "Assembly declarations must have their own SCC and asmdef evidence.");
        Require(whole.Metrics["Left"].Ce == 1 && whole.Metrics["Use"].Ca == 1 &&
            whole.Metrics["Left"].Instability == 1 && whole.Metrics["Use"].Instability == 0 &&
            whole.HighCoupling.Count == 0, "Repeated relationships must not inflate Ca/Ce or enable a disabled threshold.");
        Require(whole.CrossAssembly.First().Relationships == 2 && whole.CrossAssembly.First().Occurrences == 3 &&
            whole.Unresolved.Single().TargetSymbol == "Missing", "Expected scoped cross-assembly use and unresolved evidence.");

        var filtered = GraphProjection.Create(snapshot, new GraphQuery { View = GraphViewKind.Class, Search = "Lonely" });
        var scoped = GraphDiagnostics.Analyze(snapshot, filtered, GraphViewKind.Class, DiagnosticsScope.VisibleGraph, 1);
        Require(scoped.Graph.Nodes.Single().Id == "Lonely" && scoped.Cycles.Count == 0 &&
            scoped.CrossAssembly.Count == 0 && scoped.Unresolved.Count == 0, "Visible metrics must honor the projection.");

        var cyclic = Fixture(crossTypeCycle: true);
        var cyclicFolders = GraphProjection.Create(cyclic, GraphViewKind.Folder);
        var grouped = GraphDiagnostics.Analyze(cyclic, cyclicFolders, GraphViewKind.Folder, DiagnosticsScope.VisibleGraph, 0);
        Require(grouped.Cycles.Single().Level == CycleLevel.Projected,
            "A source SCC crossing the grouped nodes must preserve the source-cycle distinction.");
        var types = GraphDiagnostics.Analyze(cyclic, cyclicFolders, GraphViewKind.Folder, DiagnosticsScope.WholeSnapshot, 0);
        Require(types.Cycles.Any(cycle => cycle.Level == CycleLevel.SourceTypes && cycle.Members.Count == 2),
            "Expected a canonical multi-type SCC.");
        Console.WriteLine("PASS: source, aggregate-only, projected and declaration SCCs, explicit self loops, scope, Ca/Ce and instability");
    }

    internal static AnalysisSnapshot Fixture(bool crossTypeCycle)
    {
        var left = File("Left", "Alpha");
        var right = File("Right", "Alpha");
        var use = File("Use", "Beta");
        var caller = File("Caller", "Beta");
        var lonely = File("Lonely", "Islands");
        var relationships = new List<DependencyRelationship>
        {
            Link(left, "Left", use, "Use", DependencyKind.FieldType, 1, 2),
            Link(left, "Left", use, "Use", DependencyKind.Invocation, 3),
            Link(caller, "Caller", right, "Right", DependencyKind.FieldType, 4),
            Link(right, "Right", right, "Right", DependencyKind.FieldType, 5),
            Link(caller, "Caller", caller, "Caller", DependencyKind.Invocation, 6),
            Link(left, "Left", null, null, DependencyKind.FieldType, 7)
        };
        if (crossTypeCycle)
            relationships.Add(Link(use, "Use", left, "Left", DependencyKind.FieldType, 8));
        var files = new[] { left, right, use, caller, lonely };
        var types = files.Select(file => new TypeRecord(file.DeclaredTypeIds.Single(), file.AssemblyId,
            file.AssemblyId + "." + file.DeclaredTypeIds.Single(), file.AssemblyId, NodeKind.Class,
            new[] { Location(file.Path, 1) }));
        return new AnalysisSnapshot("test", "diagnostics-fixture", "Editor", files, types, new[]
        {
            Assembly("Alpha", "Beta"),
            Assembly("Beta", "Alpha"),
            Assembly("Islands")
        }, relationships, Array.Empty<AnalysisDiagnostic>());
    }

    private static FileRecord File(string name, string module) =>
        new(new SourceInput { AssetPath = $"Assets/{module}/{name}.cs" }, module, new[] { name });

    private static AssemblyRecord Assembly(string name, params string[] references) =>
        new(name, new AssemblyInput { Name = name, DefinitionPath = $"Assets/{name}/{name}.asmdef",
            DeclaredReferences = references });

    private static DependencyRelationship Link(FileRecord from, string source, FileRecord to, string target,
        DependencyKind kind, params int[] lines) =>
        new(source, target, target == null ? "Missing" : null, kind,
            lines.Select(line => new DependencyEvidence(from.Id, source, target ?? "Missing", Location(from.Path, line),
                to == null ? Array.Empty<SourceLocation>() : new[] { Location(to.Path, 1) })));

    private static SourceLocation Location(string path, int line) => new(path, line, 2, line, 1);

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
