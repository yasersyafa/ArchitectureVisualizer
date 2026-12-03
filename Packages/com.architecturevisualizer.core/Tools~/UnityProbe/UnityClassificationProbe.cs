using System;
using System.IO;
using System.Linq;
using System.Threading;
using ArchitectureVisualizer.Analysis.Discovery;
using ArchitectureVisualizer.Analysis.Pipeline;
using ArchitectureVisualizer.Core.Models;
using UnityEngine;

internal static class UnityClassificationProbe
{
    private const string FixturePath = "Assets/ArchitectureDiagnosticsFixture/Unity/ClassifiedConsumer.cs";

    public static void Run()
    {
        var request = UnityCompilationContext.Capture();
        var snapshot = RoslynWorker.Analyze(request, RoslynWorker.ExecutablePath(request.ProjectRoot), CancellationToken.None);
        Require(snapshot.SchemaVersion == ScanRequest.CurrentSchemaVersion, "The fixture used an incompatible worker.");
        var source = snapshot.Types.Single(type => type.MetadataName == "AvDiagnostics.Native.ClassifiedConsumer");
        var receiver = snapshot.Types.Single(type => type.MetadataName == "AvDiagnostics.Native.Receiver");
        var asset = snapshot.Types.Single(type => type.MetadataName == "AvDiagnostics.Native.SettingsAsset");
        var uses = snapshot.Relationships.Where(relationship => relationship.SourceTypeId == source.Id).ToArray();
        var lines = File.ReadAllLines(Path.Combine(request.ProjectRoot, FixturePath));

        foreach (var code in new[] { "GetComponent<Receiver>();", "GetComponentInParent(typeof(Receiver));",
                     "TryGetComponent<Receiver>(out _);", "GetComponentsInChildren<Receiver>(true);" })
            Require(Has(DependencyKind.UnityComponentLookup, receiver.Id, code), "Missing component lookup: " + code);
        foreach (var code in new[] { "FindAnyObjectByType<Receiver>();", "FindObjectsOfTypeAll(typeof(Receiver));" })
            Require(Has(DependencyKind.UnityObjectLookup, receiver.Id, code), "Missing object lookup: " + code);
        foreach (var code in new[] { "Receiver _target = null;", "List<Receiver> _targets", "public Receiver Stored" })
            Require(Has(DependencyKind.SerializedType, receiver.Id, code), "Missing serialized type: " + code);
        Require(Has(DependencyKind.RequireComponent, receiver.Id, "[RequireComponent") &&
                uses.Any(edge => edge.Kind == DependencyKind.RequireComponent &&
                    edge.Evidence.Any(site => site.TargetSymbol == "UnityEngine.Transform")),
            "RequireComponent must report both resolved type arguments.");
        Require(Has(DependencyKind.UnityScriptableObject, asset.Id, "CreateInstance<SettingsAsset>();") &&
                snapshot.Relationships.Any(edge => edge.SourceTypeId == asset.Id &&
                    edge.Kind == DependencyKind.UnityScriptableObject &&
                    edge.Evidence.Any(site => site.TargetSymbol == "UnityEngine.ScriptableObject")),
            "Expected ScriptableObject base and creation references.");
        Require(uses.Any(edge => edge.Kind == DependencyKind.UnityMonoBehaviour &&
                edge.Evidence.Any(site => site.TargetSymbol == "AvDiagnostics.Native.FixtureBehaviour")) &&
                snapshot.Relationships.Any(edge => edge.SourceTypeId == receiver.Id &&
                    edge.Kind == DependencyKind.UnityMonoBehaviour), "Expected direct and indirect MonoBehaviour inheritance.");
        foreach (var code in new[] { "AddListener(_target.Handle);", "RemoveListener(_target.Handle);" })
            Require(Has(DependencyKind.UnityEventReference, receiver.Id, code),
                "Expected a UnityEvent method group target at " + code);
        Require(Has(DependencyKind.UnityEventReference, null, "public UnityEvent Alarm") &&
                Has(DependencyKind.UnityEventReference, null, "Alarm.Invoke();"), "Expected UnityEvent field and invoke evidence.");

        Require(!Has(DependencyKind.UnityComponentLookup, null, "GetComponent(name);") &&
                !Has(DependencyKind.UnityComponentLookup, null, "GetComponent(type);") &&
                !Has(DependencyKind.UnityEventReference, null, "AddListener(() => _target.Handle());"),
            "An unresolved runtime target must not gain a Unity-specific edge.");
        var lookalikes = snapshot.Types.Where(type => type.Namespace == "AvDiagnostics.Lookalikes" &&
            type.MetadataName.EndsWith(".LookalikeConsumer", StringComparison.Ordinal)).Select(type => type.Id).ToArray();
        Require(lookalikes.Length == 1 && !snapshot.Relationships.Any(edge =>
                lookalikes.Contains(edge.SourceTypeId) && edge.Kind >= DependencyKind.UnityComponentLookup),
            "Same-name custom APIs and attributes must not receive Unity classifications.");
        var hiding = snapshot.Types.Single(type => type.MetadataName == "AvDiagnostics.Lookalikes.HidingConsumer");
        Require(!snapshot.Relationships.Any(edge => edge.SourceTypeId == hiding.Id &&
            edge.Kind == DependencyKind.UnityComponentLookup), "A project-defined method hiding Unity's API must be ignored.");
        Debug.Log("AV UNITY PASS: resolved component/object lookups, field/require attributes, bases and UnityEvent evidence");
        Debug.Log("AV UNITY PASS: same-name APIs, hidden methods and dynamic targets do not gain static Unity classifications");

        bool Has(DependencyKind kind, string target, string text)
        {
            var line = Array.FindIndex(lines, lineText => lineText.Contains(text)) + 1;
            return line > 0 && uses.Any(edge => edge.Kind == kind && edge.IsResolved &&
                (target == null || target == edge.TargetTypeId) &&
                edge.Evidence.Any(site => site.Source.AssetPath == FixturePath && site.Source.Line == line));
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
