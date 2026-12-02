using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using ArchitectureVisualizer.Core.Enums;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Infrastructure.Export;

internal static class ExportChecks
{
    public static void Run(string destination)
    {
        const string label = "=SUM(1,2) \"Quote\" [#]";
        const string secretUnix = "/Users/example/private/reference.json";
        const string secretWindows = "C:\\Users\\example\\private\\reference.json";
        var source = FixtureFile("a", "Assets/Visible/From.cs");
        var target = FixtureFile("b", "Assets/Visible/To.cs");
        var hidden = FixtureFile("h", "Assets/Hidden/Private.cs");
        var types = new[] { Type(source, label), Type(target, "Target"), Type(hidden, "HiddenMember") };
        var files = new[] { source, target, hidden };
        var assembly = new AssemblyRecord("Fixture", new AssemblyInput { Name = "Fixture" });
        var snapshot = new AnalysisSnapshot("test", "export-test", "Fixture | Editor", files, types, new[] { assembly },
            new[]
            {
                Link(source, target, "Target", new[] { Location(target.Path, 3), Location(secretWindows, 4) }),
                Link(source, hidden, "HiddenMember", new[] { Location(hidden.Path, 3) }),
                Link(source, null, "Missing", Array.Empty<SourceLocation>())
            }, new[]
            {
                new AnalysisDiagnostic("VISIBLE", $"Failed opening \"{secretUnix}\" and \"{secretWindows}\".",
                    "Fixture", Location(source.Path, 9)),
                new AnalysisDiagnostic("HIDDEN", "Hidden diagnostic", "Fixture", Location(hidden.Path, 1))
            });
        var graph = GraphProjection.Create(snapshot, new GraphQuery
        {
            View = GraphViewKind.Class,
            ExcludedPaths = new[] { "Assets/Hidden" }
        });

        foreach (var scope in Enum.GetValues<ExportScope>())
        {
            foreach (var format in Enum.GetValues<ExportFormat>())
            {
                var bytes = Write(scope, format);
                Require(bytes.SequenceEqual(Write(scope, format)), "Repeat export must be byte-identical.");
                var output = Encoding.UTF8.GetString(bytes);
                Require(!output.Contains("example/private") && !output.Contains("example\\private") &&
                    !output.Contains("/Users/example") && !output.Contains("C:\\\\Users"), "Absolute paths were exported.");
                if (scope == ExportScope.VisibleGraph)
                    Require(!output.Contains("HiddenMember") && !output.Contains("Private.cs"), "The export leaked an excluded node.");
                if (format == ExportFormat.Json)
                    CheckJson(bytes, scope, label);
                if (format == ExportFormat.Mermaid)
                    Require(output.Contains("flowchart LR") && output.Contains("#34;") && output.Contains("-->"), "Mermaid syntax lost escaping or direction.");
                if (format == ExportFormat.Dot)
                    Require(output.Contains("digraph") && output.Contains("\\\"Quote\\\"") && output.Contains(" -> "), "DOT syntax lost escaping or direction.");
                if (format == ExportFormat.Csv)
                    Require(output.Contains("\"'=SUM(1,2) \"\"Quote\"\" [#]\"") && output.Contains("\"evidenceId\""),
                        "CSV formula-like labels must be escaped and source evidence must be addressable.");
                if (!string.IsNullOrEmpty(destination))
                {
                    Directory.CreateDirectory(destination);
                    var path = Path.Combine(destination, scope + "." + GraphExporter.Extension(format));
                    GraphExporter.Save(path, snapshot, graph, GraphViewKind.Class, scope, format);
                    GraphExporter.Save(path, snapshot, graph, GraphViewKind.Class, scope, format);
                    Require(File.ReadAllBytes(path).SequenceEqual(bytes), "Atomic replacement changed the export.");
                }
            }
        }
        Console.WriteLine("PASS: deterministic scoped JSON, Mermaid, DOT and CSV with evidence, redaction and formula safety");

        byte[] Write(ExportScope scope, ExportFormat format)
        {
            using var output = new MemoryStream();
            GraphExporter.Write(output, snapshot, graph, GraphViewKind.Class, scope, format);
            return output.ToArray();
        }
    }

    private static void CheckJson(byte[] bytes, ExportScope scope, string label)
    {
        using var json = JsonDocument.Parse(bytes);
        var root = json.RootElement;
        var whole = scope == ExportScope.WholeSnapshot;
        Require(root.GetProperty("Scope").GetString() == scope.ToString() &&
            root.GetProperty("IsPartial").GetBoolean() && root.GetProperty("SchemaVersion").GetInt32() == 1,
            "JSON must describe scope, completeness and schema.");
        Require(root.GetProperty("NodeCount").GetInt32() == (whole ? 3 : 2) &&
            root.GetProperty("EdgeCount").GetInt32() == (whole ? 2 : 1), "JSON graph counts do not match scope.");
        Require(root.GetProperty("Nodes").EnumerateArray().Any(node => node.GetProperty("Label").GetString() == label),
            "JSON must preserve quoted labels.");
        var ids = root.GetProperty("Evidence").EnumerateArray().Select(site => site.GetProperty("Id").GetString()).ToHashSet();
        var relationships = root.GetProperty("Relationships").EnumerateArray().ToArray();
        Require(ids.Count == (whole ? 3 : 2) && relationships.Length == (whole ? 3 : 2) &&
            relationships.SelectMany(relation => relation.GetProperty("EvidenceIds").EnumerateArray())
                .All(id => ids.Contains(id.GetString())), "JSON relationship evidence links must resolve.");
        Require(root.GetProperty("Diagnostics").GetArrayLength() == (whole ? 2 : 1), "JSON diagnostics must match scope.");
    }

    private static FileRecord FixtureFile(string id, string path) =>
        new(new SourceInput { AssetPath = path, AssetGuid = id }, "Fixture", new[] { id });

    private static TypeRecord Type(FileRecord file, string name) =>
        new(file.Id, "Fixture", name, "", NodeKind.Class, new[] { Location(file.Path, 1) });

    private static DependencyRelationship Link(FileRecord source, FileRecord target, string name, SourceLocation[] targets) =>
        new(source.Id, target?.Id, target == null ? name : null, DependencyKind.FieldType,
            new[] { new DependencyEvidence(source.Id, "Fixture.Field", name, Location(source.Path, 2), targets) });

    private static SourceLocation Location(string path, int line) => new(path, line, 2, line, 1);

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
