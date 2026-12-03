using System;
using System.Linq;
using System.Threading;
using ArchitectureVisualizer.Analysis.Discovery;
using ArchitectureVisualizer.Analysis.Pipeline;
using ArchitectureVisualizer.Core.Models;
using UnityEngine;

internal static class ScanProbe
{
    private const string Source = "Assets/TutorialInfo/Scripts/Editor/ReadmeEditor.cs";
    private const string Target = "Assets/TutorialInfo/Scripts/Readme.cs";

    public static void Run()
    {
        var request = UnityCompilationContext.Capture();
        var editor = request.Assemblies.Single(assembly => assembly.Sources.Any(source => source.AssetPath == Source));
        var runtime = request.Assemblies.Single(assembly => assembly.Sources.Any(source => source.AssetPath == Target));
        Require(editor.EditorOnly && !runtime.EditorOnly && editor.SourceReferences.Contains(runtime.Name),
            "Expected editor-to-runtime source assembly context.");
        Require(editor.Defines.Contains("UNITY_EDITOR") && editor.MetadataReferences.Length > 0 &&
                editor.Sources.Single(source => source.AssetPath == Source).AssetGuid?.Length == 32,
            "Expected Unity defines, metadata references, and an AssetDatabase GUID.");
        Debug.Log($"AV SCAN PASS: Unity capture for {editor.Name} and {runtime.Name}");

        var snapshot = RoslynWorker.Analyze(request, RoslynWorker.ExecutablePath(request.ProjectRoot),
            CancellationToken.None);
        Require(snapshot.ContextId == request.ContextId && snapshot.InputFingerprint.Length == 64,
            "The analyzer response did not identify its input.");
        var from = snapshot.Types.Single(type => type.MetadataName == "ReadmeEditor");
        var to = snapshot.Types.Single(type => type.MetadataName == "Readme");
        var edge = snapshot.Relationships.SingleOrDefault(relationship =>
            relationship.SourceTypeId == from.Id && relationship.TargetTypeId == to.Id &&
            relationship.Kind == DependencyKind.TypeOf);
        Require(edge != null && edge.Evidence.Any(evidence => evidence.Source.AssetPath == Source &&
            evidence.Source.Line == 9 && evidence.Targets.Any(target => target.AssetPath == Target)),
            "Expected ReadmeEditor → Readme at the typeof reference and its target declaration.");
        Debug.Log($"AV SCAN PASS: {snapshot.Files.Count} files, {snapshot.Types.Count} types, " +
                  $"{snapshot.Relationships.Count} relationships, {snapshot.Diagnostics.Count} diagnostics, " +
                  $"partial={snapshot.IsPartial}");
        foreach (var group in snapshot.Diagnostics.GroupBy(diagnostic => diagnostic.Code))
            Debug.Log($"AV SCAN DIAGNOSTIC: {group.Key} ({group.Count()}) {group.First().Message}");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
