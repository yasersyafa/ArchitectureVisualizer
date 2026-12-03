using System;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Diagnostics.Rules;
using ArchitectureVisualizer.Diagnostics.Services;

internal static class RuleChecks
{
    public static void Run()
    {
        var snapshot = DiagnosticsChecks.Fixture(crossTypeCycle: false);
        var folders = GraphProjection.Create(snapshot, GraphViewKind.Folder);
        var whole = GraphDiagnostics.Analyze(snapshot, folders, GraphViewKind.Folder, DiagnosticsScope.WholeSnapshot, 0);
        var deny = new ArchitectureRule("alpha-to-beta", true, RuleEffect.Deny,
            new RuleSelector(path: "Assets/Alpha/"), new RuleSelector(namespacePrefix: "Beta", assembly: "Beta"));
        var disabled = new ArchitectureRule("reverse", false, RuleEffect.Deny,
            deny.Target, deny.Source);
        var empty = new ArchitectureRule("unspecified", true, RuleEffect.Deny, new RuleSelector(), deny.Target);
        Require(RuleEvaluator.Evaluate(snapshot, whole, Array.Empty<ArchitectureRule>()).Count == 0 &&
            RuleEvaluator.Evaluate(snapshot, whole, new[] { disabled, empty }).Count == 0,
            "Rules require explicit opt-in with both selectors present.");

        var violations = RuleEvaluator.Evaluate(snapshot, whole, new[] { deny, disabled });
        Require(violations.Count == 3 && violations.All(item => item.Source.Id == "Left" && item.Target.Id == "Use" &&
            item.Evidence.Source.AssetPath == "Assets/Alpha/Left.cs") &&
            violations.Select(item => item.Evidence.Source.Line).SequenceEqual(new[] { 1, 2, 3 }),
            "Deny must follow the configured direction and retain each occurrence.");
        var prefix = new ArchitectureRule("segments", true, RuleEffect.Deny,
            new RuleSelector(path: "Assets/Alph"), new RuleSelector(namespacePrefix: "Bet"));
        Require(RuleEvaluator.Evaluate(snapshot, whole, new[] { prefix }).Count == 0,
            "Path and namespace selectors must use whole segments.");
        var exception = new ArchitectureRule("exception", true, RuleEffect.Allow, new RuleSelector(assembly: "Alpha"),
            new RuleSelector(path: "Assets/Beta/Use.cs"));
        Require(RuleEvaluator.Evaluate(snapshot, whole, new[] { deny, exception }).Count == 0 &&
            RuleEvaluator.Evaluate(snapshot, whole, new[] { exception, deny }).Count == 0,
            "An explicit allow exception takes precedence independently of rule order.");
        var filtered = GraphProjection.Create(snapshot, new GraphQuery { View = GraphViewKind.Class, Search = "Lonely" });
        var report = GraphDiagnostics.Analyze(snapshot, filtered, GraphViewKind.Class, DiagnosticsScope.VisibleGraph, 0);
        Require(RuleEvaluator.Evaluate(snapshot, report, new[] { deny }).Count == 0,
            "Rules for the visible view may only use its evidence.");

        var original = snapshot.Relationships[0];
        var first = original.Evidence[0];
        var alternate = new SourceLocation("Assets/Beta/Allowed/Use.Part.cs", 9, 1, 0, 1);
        var ambiguous = new DependencyEvidence(first.SourceFileId, first.SourceSymbol, first.TargetSymbol,
            first.Source, first.Targets.Concat(new[] { alternate }));
        var partial = new AnalysisSnapshot("test", "partial-rule", snapshot.ContextId, snapshot.Files,
            snapshot.Types, snapshot.Assemblies, new[]
            {
                new DependencyRelationship(original.SourceTypeId, original.TargetTypeId, null,
                    original.Kind, new[] { ambiguous })
            }, snapshot.Diagnostics);
        var allowPartial = new ArchitectureRule("allow-part", true, RuleEffect.Allow,
            deny.Source, new RuleSelector(path: "Assets/Beta/Allowed"));
        var partialReport = GraphDiagnostics.Analyze(partial, folders, GraphViewKind.Folder, DiagnosticsScope.WholeSnapshot, 0);
        Require(RuleEvaluator.Evaluate(partial, partialReport, new[] { deny }).Count == 1 &&
            RuleEvaluator.Evaluate(partial, partialReport, new[] { deny, allowPartial }).Count == 0,
            "An ambiguous partial target is reportable only if every candidate violates the same rule.");
        Console.WriteLine("PASS: rule opt-in, directed selectors, explicit exceptions, visible scope and ambiguous-target evidence");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
