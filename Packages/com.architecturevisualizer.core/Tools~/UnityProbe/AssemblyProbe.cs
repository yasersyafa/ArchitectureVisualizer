using System;
using System.Linq;
using System.Threading;
using ArchitectureVisualizer.Analysis.Discovery;
using ArchitectureVisualizer.Analysis.Pipeline;
using UnityEngine;

internal static class AssemblyProbe
{
    private const string Prefix = "Assets/ArchitectureMilestoneFixture/";
    private const string Domain = "AvFixture.Domain";
    private const string Client = "AvFixture.Client";
    private const string Spare = "AvFixture.Spare";
    private const string DomainGuid = "2911e7e1a66f483994f569cc001fb37a";
    private const string SpareGuid = "2911e7e1a66f483994f569cc001fb37b";

    public static void Run()
    {
        var request = UnityCompilationContext.Capture();
        var client = request.Assemblies.Single(item => item.Name == Client);
        var domain = request.Assemblies.Single(item => item.Name == Domain);
        var spare = request.Assemblies.Single(item => item.Name == Spare);
        Require(client.EditorOnly && !domain.EditorOnly && !spare.EditorOnly,
            "The compiler context did not distinguish Editor and runtime assemblies.");
        Require(domain.DefinitionGuid == DomainGuid && spare.DefinitionGuid == SpareGuid &&
                client.DeclaredReferences.Contains("GUID:" + DomainGuid) &&
                client.DeclaredReferences.Contains("GUID:" + SpareGuid),
            "Expected GUID declarations and matching definition GUIDs.");
        var linkedSource = domain.Sources.Single(item => item.AssetPath == Prefix + "Linked/Shared.cs");
        Require(linkedSource.AssemblyReferencePath == Prefix + "Linked/AvFixture.Domain.asmref",
            "The linked script lost its asmref provenance.");
        Debug.Log("AV ASSEMBLY PASS: GUID declarations, Editor/runtime distinction and asmref ownership");

        var snapshot = RoslynWorker.Analyze(request, RoslynWorker.ExecutablePath(request.ProjectRoot),
            CancellationToken.None);
        var domainRecord = snapshot.Assemblies.Single(item => item.Name == Domain);
        var clientRecord = snapshot.Assemblies.Single(item => item.Name == Client);
        var linkedFile = snapshot.Files.Single(item => item.Path == linkedSource.AssetPath);
        Require(linkedFile.AssemblyId == domainRecord.Id &&
                linkedFile.AssemblyReferencePath == linkedSource.AssemblyReferencePath &&
                snapshot.Assemblies.Any(item => item.IsPredefined && item.Name == "Assembly-CSharp"),
            "Actual asmref and predefined membership did not survive the worker boundary.");
        Require(clientRecord.DeclaredReferences.Count == 2 &&
                snapshot.Relationships.Any(edge => edge.TargetTypeId != null &&
                    edge.TargetTypeId.StartsWith(domainRecord.Id + "::", StringComparison.Ordinal) &&
                    edge.SourceTypeId.StartsWith(clientRecord.Id + "::", StringComparison.Ordinal)) &&
                snapshot.Assemblies.Any(item => item.IsBoundary),
            "Expected observed type usage, declared references and metadata-only boundary assemblies.");
        Debug.Log("AV ASSEMBLY PASS: immutable snapshot preserved asmref, predefined and boundary assemblies");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
