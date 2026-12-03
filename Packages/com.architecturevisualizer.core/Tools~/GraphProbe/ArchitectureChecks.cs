using System;
using System.Collections.Generic;
using System.Linq;
using ArchitectureVisualizer.Core.Enums;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;

internal static class ArchitectureChecks
{
    public static void Run()
    {
        var snapshot = Fixture();
        CheckGroups(snapshot);
        CheckAssemblies(snapshot);
        CheckQueries(snapshot);
    }

    private static void CheckGroups(AnalysisSnapshot snapshot)
    {
        var folder = new GraphQuery { View = GraphViewKind.Folder };
        var grouped = GraphProjection.Create(snapshot, folder);
        var feature = grouped.Nodes.Single(node => node.GroupPath == "Assets/Feature");
        var internalEdge = grouped.InternalEdges.Single(edge => edge.SourceId == feature.Id);
        Require(grouped.Edges.All(edge => !edge.IsInternal) && internalEdge.RelationshipCount == 2 &&
            internalEdge.OccurrenceCount == 3, "Folder aggregation must retain hidden internal evidence.");
        folder.ShowInternal = true;
        Require(GraphProjection.Create(snapshot, folder).Edges.Any(edge => edge.IsInternal), "Show Internal should draw loops.");

        folder.FolderRoot = feature.GroupPath;
        var levelOne = GraphProjection.Create(snapshot, folder);
        Require(levelOne.Nodes.Select(node => node.GroupPath).SequenceEqual(
            new[] { "Assets/Feature/Api", "Assets/Feature/Core" }), "Folder root must match full path segments.");
        var coreEdge = levelOne.Edges.Single(edge => !edge.IsInternal);
        Require(coreEdge.OccurrenceCount == 3 && coreEdge.Evidence[0].Occurrence.Targets.Count == 2,
            "A single group target should retain the two original partial-file candidates.");
        folder.GroupDepth = 2;
        var levelTwo = GraphProjection.Create(snapshot, folder);
        Require(levelTwo.Edges.Single(edge => !edge.IsInternal).OccurrenceCount == 1 &&
            levelTwo.Issues.Count(issue => issue.Kind == ProjectionIssueKind.AmbiguousTarget) == 2,
            "Moving the same candidates into separate groups must expose ambiguity.");

        var scripts = GraphProjection.Create(snapshot, new GraphQuery
            { View = GraphViewKind.Script, FileScope = feature.Files.Select(file => file.Id).ToArray() });
        Require(scripts.Nodes.Count == 3 && scripts.Nodes.All(node => node.Files[0].Path.StartsWith("Assets/Feature/")),
            "Folder drill-down must scope Script view to the selected files.");

        var ns = new GraphQuery { View = GraphViewKind.Namespace };
        var namespaces = GraphProjection.Create(snapshot, ns);
        Require(namespaces.Nodes.Any(node => node.Label == "(global namespace)") &&
            namespaces.Nodes.Any(node => node.GroupPath == "Product"), "Global and named namespaces must be distinct.");
        ns.NamespaceRoot = "Product.App";
        var narrowed = GraphProjection.Create(snapshot, ns);
        Require(narrowed.Nodes.Count == 1 && narrowed.Nodes.Single().Types.Single().Id == "A",
            "Namespace root must exclude adjacent segment prefixes.");
        var classes = GraphProjection.Create(snapshot, new GraphQuery
            { View = GraphViewKind.Class, TypeScope = narrowed.Nodes.Single().Types.Select(type => type.Id).ToArray() });
        Require(classes.Nodes.Count == 1 && classes.Nodes.Single().Id == "A", "Namespace drill-down lost its members.");
        Console.WriteLine("PASS: Folder root, depth, hidden internal evidence, partial ambiguity and Namespace/global drill-down");
    }

    private static void CheckAssemblies(AnalysisSnapshot snapshot)
    {
        var query = new GraphQuery { View = GraphViewKind.Assembly };
        var graph = GraphProjection.Create(snapshot, query);
        var edge = graph.Edges.Single(item => item.SourceId == "Editor" && item.TargetId == "Runtime");
        Require(edge.DeclaredReferences.Single() == "GUID:runtime-guid" && edge.HasObservedUsage &&
            edge.RelationshipCount == 2 && edge.OccurrenceCount == 3, "GUID resolution or observed counts were lost.");
        var declared = graph.Edges.Single(item => item.SourceId == "Editor" && item.TargetId == "Leaf");
        Require(declared.DeclaredReferences.Single() == "Leaf" && !declared.HasObservedUsage &&
            declared.OccurrenceCount == 0, "Declared-only edges must remain distinct.");
        var observed = graph.Edges.Single(item => item.SourceId == "Runtime" && item.TargetId == "Leaf");
        Require(observed.DeclaredReferences.Count == 0 && observed.HasObservedUsage, "Observed-only edge was lost.");
        var runtime = graph.Nodes.Single(node => node.Id == "Runtime");
        Require(runtime.Files.Any(file => file.AssemblyReferencePath == "Assets/Feature/Core/Part/Runtime.asmref") &&
            runtime.Locations.Any(location => location.AssetPath.EndsWith(".asmref", StringComparison.Ordinal)),
            "Asmref provenance must be available in Assembly view.");
        Require(graph.Nodes.Any(node => node.Detail.StartsWith("Predefined", StringComparison.Ordinal)) &&
            graph.Nodes.Single(node => node.Id == "Editor").UnresolvedDeclarations.Single() == "GUID:missing",
            "Predefined or unresolved assembly declarations are missing.");
        query.Kind = DependencyKind.TypeOf;
        var filtered = GraphProjection.Create(snapshot, query).Edges.Single(item => item.TargetId == "Runtime");
        Require(filtered.HasObservedUsage && filtered.OccurrenceCount == 0,
            "A semantic-kind filter must not mislabel an observed declaration as having no detected usage.");
        query.Kind = null;
        query.AssemblyVisibility = AssemblyVisibility.Runtime;
        Require(GraphProjection.Create(snapshot, query).Nodes.All(node => node.Id != "Editor"),
            "The Assembly visibility filter included the Editor assembly.");
        Console.WriteLine("PASS: Assembly GUID and name declarations, observed channels, asmref, predefined and Editor filtering");
    }

    private static void CheckQueries(AnalysisSnapshot snapshot)
    {
        var query = new GraphQuery { View = GraphViewKind.Class, Search = "featureextra/c.cs" };
        var search = GraphProjection.Create(snapshot, query);
        Require(search.Nodes.Single().Id == "C" && search.TotalNodeCount > search.Nodes.Count,
            "Search must include paths and expose total counts.");
        query.Search = "product.foundation.sub.b";
        Require(GraphProjection.Create(snapshot, query).Nodes.Single().Id == "B", "Search must match qualified names.");
        query.Search = null;
        query.ExcludedPaths = new[] { "Assets/Feature/" };
        var exclusion = GraphProjection.Create(snapshot, query);
        Require(exclusion.Nodes.Any(node => node.Id == "C") &&
            exclusion.Nodes.All(node => node.Id != "A" && node.Id != "B"), "Exclusion must use complete path segments.");
        query.ExcludedPaths = Array.Empty<string>();
        query.FocusNodeId = "A";
        query.Direction = TraversalDirection.Outgoing;
        query.TraversalDepth = 1;
        Require(GraphProjection.Create(snapshot, query).Nodes.Select(node => node.Id).SequenceEqual(new[] { "A", "B" }),
            "Direct traversal exceeded its depth or spent the wrong direction.");
        query.TraversalDepth = 2;
        Require(GraphProjection.Create(snapshot, query).Nodes.Select(node => node.Id).SequenceEqual(new[] { "A", "B", "C" }),
            "Transitive traversal depth 2 should include C and exclude D.");
        query.FocusNodeId = "D";
        query.Direction = TraversalDirection.Incoming;
        Require(GraphProjection.Create(snapshot, query).Nodes.Select(node => node.Id).SequenceEqual(new[] { "B", "C", "D" }),
            "Incoming traversal should stop at the requested reverse depth.");
        query.FocusNodeId = null;
        query.Confidence = DependencyConfidence.Unresolved;
        var unresolved = GraphProjection.Create(snapshot, query);
        Require(unresolved.Edges.Count == 0 && unresolved.Issues.Single().Kind == ProjectionIssueKind.Unresolved,
            "Unresolved confidence must retain issues without confirmed arrows.");
        query.Confidence = DependencyConfidence.All;
        Require(GraphProjection.Create(snapshot, query).Nodes.All(node => node.Id != "X"), "Boundary should default to hidden.");
        query.ShowBoundary = true;
        var withBoundary = GraphProjection.Create(snapshot, query);
        Require(withBoundary.Nodes.Single(node => node.Id == "X").IsBoundary, "External target must show as a boundary.");
        query.View = GraphViewKind.Assembly;
        var assemblies = GraphProjection.Create(snapshot, query);
        Require(assemblies.Nodes.Any(node => node.Id == "External") && assemblies.Nodes.All(node => node.Id != "Further"),
            "Boundary mode must stop at one hop from scoped nodes.");
        Console.WriteLine("PASS: name/path search, segment exclusions, bounded incoming/outgoing traversal, confidence and one-hop boundaries");
    }

    private static AnalysisSnapshot Fixture()
    {
        var a = File("Assets/Feature/Api/A.cs", "Editor", "A");
        var b = File("Assets/Feature/Core/B.cs", "Runtime", "B");
        var part = File("Assets/Feature/Core/Part/B.cs", "Runtime", "B", "Assets/Feature/Core/Part/Runtime.asmref");
        var c = File("Assets/FeatureExtra/C.cs", "Leaf", "C");
        var d = File("Assets/Cascade/D.cs", "Assembly-CSharp", "D");
        var global = File("Assets/Global.cs", "Runtime", "G");
        var bLocations = new[] { Location(b.Path), Location(part.Path) };
        return new AnalysisSnapshot("test", "fixture", "shared", new[] { a, b, part, c, d, global }, new[]
        {
            Type("A", a, "Product.App", Location(a.Path)),
            Type("B", b, "Product.Foundation.Sub", bLocations),
            Type("C", c, "Product.Apple", Location(c.Path)),
            Type("D", d, "Product.Extra", Location(d.Path)),
            Type("G", global, "", Location(global.Path)),
            new TypeRecord("X", "External", "Package.Type", "Package", NodeKind.Class,
                Array.Empty<SourceLocation>(), isBoundary: true)
        }, new[]
        {
            Assembly("Editor", "Assets/Feature/Api/Editor.asmdef", "editor-guid", true, false,
                "GUID:runtime-guid", "Leaf", "GUID:missing"),
            Assembly("Runtime", "Assets/Feature/Core/Runtime.asmdef", "runtime-guid", false, false),
            Assembly("Leaf", "Assets/FeatureExtra/Leaf.asmdef", null, false, false),
            Assembly("Assembly-CSharp", null, null, false, false),
            Assembly("External", "Packages/example/External.asmdef", null, false, true, "Further"),
            Assembly("Further", "Packages/example/Further.asmdef", null, false, true)
        }, new[]
        {
            Edge(a, "A", "B", DependencyKind.FieldType, bLocations, 3, 4),
            Edge(a, "A", "B", DependencyKind.Invocation, new[] { Location(b.Path) }, 5),
            Edge(b, "B", "C", DependencyKind.FieldType, new[] { Location(c.Path) }, 6),
            Edge(c, "C", "D", DependencyKind.FieldType, new[] { Location(d.Path) }, 7),
            Edge(a, "A", "X", DependencyKind.FieldType, Array.Empty<SourceLocation>(), 8),
            Edge(a, "A", null, DependencyKind.FieldType, Array.Empty<SourceLocation>(), 9)
        }, Array.Empty<AnalysisDiagnostic>());
    }

    private static FileRecord File(string path, string assembly, string type, string asmref = null) =>
        new(new SourceInput { AssetPath = path, AssemblyReferencePath = asmref }, assembly, new[] { type });

    private static TypeRecord Type(string id, FileRecord file, string ns, params SourceLocation[] locations) =>
        new(id, file.AssemblyId, ns.Length == 0 ? id : ns + "." + id, ns, NodeKind.Class, locations);

    private static AssemblyRecord Assembly(string name, string path, string guid, bool editor, bool boundary,
        params string[] references) => new(name, new AssemblyInput
        {
            Name = name, DefinitionPath = path, DefinitionGuid = guid, EditorOnly = editor,
            IsBoundary = boundary, DeclaredReferences = references
        });

    private static DependencyRelationship Edge(FileRecord file, string source, string target, DependencyKind kind,
        IReadOnlyList<SourceLocation> targets, params int[] lines) =>
        new(source, target, target == null ? "Missing" : null, kind, lines.Select(line =>
            new DependencyEvidence(file.Id, source, target ?? "Missing", Location(file.Path, line), targets)));

    private static SourceLocation Location(string path, int line = 1) => new(path, line, 1, line, 1);

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
