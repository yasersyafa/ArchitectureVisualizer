using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;

namespace ArchitectureVisualizer.Infrastructure.Export
{
    public enum ExportScope { VisibleGraph, WholeSnapshot }
    public enum ExportFormat { Json, Mermaid, Dot, Csv }

    public static class GraphExporter
    {
        private static readonly Regex LocalPath = new Regex(
            @"(?<![\w:/])(?:file:/+|[A-Za-z]:[\\/]|\\\\|//|/(?=[^/\s]))[^\r\n""'<>|]+",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static string Extension(ExportFormat format) => format == ExportFormat.Mermaid ? "mmd" :
            format.ToString().ToLowerInvariant();

        public static void Write(Stream output, AnalysisSnapshot snapshot, GraphProjection projection,
            GraphViewKind view, ExportScope scope, ExportFormat format)
        {
            var whole = scope == ExportScope.WholeSnapshot;
            var graph = whole
                ? GraphProjection.Create(snapshot, new GraphQuery
                    { View = GraphViewKind.Class, ShowBoundary = true, ShowInternal = true })
                : projection;
            var document = Build(snapshot, graph, whole ? GraphViewKind.Class : view, scope);
            if (format == ExportFormat.Json)
            {
                ScanProtocol.Write(output, document);
                return;
            }

            using var text = new StreamWriter(output, new UTF8Encoding(false), 4096, leaveOpen: true)
                { NewLine = format == ExportFormat.Csv ? "\r\n" : "\n" };
            if (format == ExportFormat.Csv)
                WriteCsv(text, document, whole);
            else
                WriteDiagram(text, document, format == ExportFormat.Mermaid);
        }

        public static void Save(string path, AnalysisSnapshot snapshot, GraphProjection graph, GraphViewKind view,
            ExportScope scope, ExportFormat format)
        {
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                    Write(output, snapshot, graph, view, scope, format);
                if (File.Exists(path))
                    File.Replace(temporary, path, null);
                else
                    File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }

        private static ExportDocument Build(AnalysisSnapshot snapshot, GraphProjection graph, GraphViewKind view, ExportScope scope)
        {
            var whole = scope == ExportScope.WholeSnapshot;
            using var hash = SHA256.Create();
            var hashed = new Dictionary<(string Kind, string Value), string>();
            var files = (whole ? snapshot.Files : graph.Nodes.SelectMany(node => node.Files).Distinct())
                .OrderBy(file => file.Id, StringComparer.Ordinal).ToArray();
            var paths = files.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
            var fileIds = files.Select(file => file.Id).ToHashSet(StringComparer.Ordinal);
            var types = (whole ? snapshot.Types : graph.Nodes.SelectMany(node => node.Types).Distinct())
                .OrderBy(type => type.Id, StringComparer.Ordinal).ToArray();
            var typeIds = types.Select(type => type.Id).ToHashSet(StringComparer.Ordinal);
            var assemblyIds = files.Select(file => file.AssemblyId).Concat(types.Select(type => type.AssemblyId))
                .Concat(view == GraphViewKind.Assembly ? graph.Nodes.Select(node => node.Id) : Array.Empty<string>())
                .ToHashSet(StringComparer.Ordinal);

            var issues = graph.Issues.Where(issue => issue.Kind != ProjectionIssueKind.OutsideScope).ToArray();
            var uses = whole
                ? snapshot.Relationships.SelectMany(relation => relation.Evidence.Select(site => (Relation: relation, Site: site)))
                : graph.Edges.SelectMany(edge => edge.Evidence).Concat(issues.Select(issue => issue.Evidence))
                    .Select(item => (Relation: item.Relationship, Site: item.Occurrence));
            var relationshipGroups = uses.GroupBy(use => use.Relation).OrderBy(group => RelationId(group.Key), StringComparer.Ordinal);
            var relationships = new List<ExportRelationship>();
            var evidence = new Dictionary<string, ExportEvidence>(StringComparer.Ordinal);
            foreach (var group in relationshipGroups)
            {
                var relation = group.Key;
                foreach (var site in group.Select(use => use.Site).Distinct())
                {
                    var id = EvidenceId(relation, site);
                    if (!evidence.ContainsKey(id))
                    {
                        evidence.Add(id, new ExportEvidence
                        {
                            Id = id,
                            SourceFile = fileIds.Contains(site.SourceFileId) ? Id("f", site.SourceFileId) : null,
                            SourceSymbol = SafeText(site.SourceSymbol),
                            TargetSymbol = SafeText(site.TargetSymbol),
                            Source = Location(site.Source),
                            Targets = Locations(site.Targets)
                        });
                    }
                }
                relationships.Add(new ExportRelationship
                {
                    Id = RelationId(relation),
                    Source = Id("t", relation.SourceTypeId),
                    Target = relation.TargetTypeId != null ? Id("t", relation.TargetTypeId) : null,
                    UnresolvedTarget = SafeText(relation.UnresolvedTarget),
                    Kind = relation.Kind.ToString(),
                    Confidence = relation.Confidence,
                    EvidenceIds = Sorted(group.Select(use => EvidenceId(relation, use.Site)))
                });
            }

            return new ExportDocument
            {
                SnapshotSchema = snapshot.SchemaVersion,
                AnalyzerVersion = SafeText(snapshot.AnalyzerVersion),
                InputFingerprint = SafeText(snapshot.InputFingerprint),
                Context = SafeText(snapshot.ContextId),
                Scope = scope.ToString(),
                View = view.ToString(),
                IsPartial = snapshot.IsPartial,
                NodeCount = graph.Nodes.Count,
                EdgeCount = graph.Edges.Count,
                Nodes = graph.Nodes.Select(node => new ExportNode
                {
                    Id = Id("n", node.Id), Label = SafeText(node.Label), Detail = SafeText(node.Detail),
                    IsBoundary = node.IsBoundary,
                    MemberIds = Sorted(node.Files.Select(file => Id("f", file.Id)).Concat(node.Types.Select(type => Id("t", type.Id))))
                }).ToArray(),
                Edges = graph.Edges.Select(edge => new ExportEdge
                {
                    Source = Id("n", edge.SourceId), Target = Id("n", edge.TargetId),
                    RelationshipCount = edge.RelationshipCount, OccurrenceCount = edge.OccurrenceCount,
                    InferredOccurrenceCount = edge.InferredOccurrenceCount,
                    RelationshipIds = Sorted(edge.Evidence.Select(item => RelationId(item.Relationship))),
                    EvidenceIds = Sorted(edge.Evidence.Select(item => EvidenceId(item.Relationship, item.Occurrence))),
                    DeclaredReferences = Sorted(edge.DeclaredReferences.Select(SafeText))
                }).ToArray(),
                Relationships = relationships.ToArray(),
                Evidence = evidence.Values.OrderBy(site => site.Id, StringComparer.Ordinal).ToArray(),
                Files = files.Select(file => new ExportFile
                {
                    Id = Id("f", file.Id), Path = SafePath(file.Path), AssetGuid = SafeText(file.AssetGuid),
                    Assembly = Id("a", file.AssemblyId), Asmref = SafePath(file.AssemblyReferencePath),
                    Types = Sorted(file.DeclaredTypeIds.Where(typeIds.Contains).Select(type => Id("t", type)))
                }).ToArray(),
                Types = types.Select(type => new ExportType
                {
                    Id = Id("t", type.Id), Assembly = Id("a", type.AssemblyId), Name = SafeText(type.MetadataName),
                    Namespace = SafeText(type.Namespace), Kind = type.Kind.ToString(), IsBoundary = type.IsBoundary,
                    Declarations = Locations(type.Declarations)
                }).ToArray(),
                Assemblies = snapshot.Assemblies.Where(assembly => whole || assemblyIds.Contains(assembly.Id))
                    .OrderBy(assembly => assembly.Id, StringComparer.Ordinal).Select(assembly => new ExportAssembly
                    {
                        Id = Id("a", assembly.Id), Name = SafeText(assembly.Name), Definition = SafePath(assembly.DefinitionPath),
                        Guid = SafeText(assembly.DefinitionGuid), IsEditor = assembly.EditorOnly, IsBoundary = assembly.IsBoundary,
                        DeclaredReferences = whole ? Sorted(assembly.DeclaredReferences.Select(SafeText)) : Array.Empty<string>()
                    }).ToArray(),
                Issues = issues.Select(issue => new ExportIssue
                {
                    Node = Id("n", issue.SourceNodeId), Kind = issue.Kind.ToString(),
                    Evidence = EvidenceId(issue.Evidence.Relationship, issue.Evidence.Occurrence)
                }).ToArray(),
                Diagnostics = snapshot.Diagnostics.Where(item => whole || item.Source != null && paths.Contains(item.Source.AssetPath))
                    .OrderBy(item => item.Source?.AssetPath, StringComparer.Ordinal).ThenBy(item => item.Source?.Line)
                    .ThenBy(item => item.Code, StringComparer.Ordinal).ThenBy(item => item.Message, StringComparer.Ordinal)
                    .Select(item => new ExportDiagnostic
                    {
                        Code = SafeText(item.Code), Message = SafeText(item.Message), Assembly = SafeText(item.Assembly),
                        Source = Location(item.Source), AffectsCompleteness = item.AffectsCompleteness
                    }).ToArray()
            };

            string Id(string kind, string value)
            {
                if (value == null)
                    return null;
                if (!hashed.TryGetValue((kind, value), out var id))
                {
                    id = kind + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "").ToLowerInvariant();
                    hashed.Add((kind, value), id);
                }
                return id;
            }

            string RelationId(DependencyRelationship relation) =>
                Id("r", relation.SourceTypeId + "\n" + relation.TargetTypeId + "\n" + relation.UnresolvedTarget + "\n" + relation.Kind);
            string EvidenceId(DependencyRelationship relation, DependencyEvidence site) =>
                Id("e", RelationId(relation) + "\n" + site.SourceFileId + "\n" +
                    Number(site.Source.SpanStart) + "\n" + Number(site.Source.SpanLength));
            ExportLocation[] Locations(IEnumerable<SourceLocation> locations) =>
                locations.Where(location => whole || paths.Contains(location.AssetPath))
                    .OrderBy(location => location.AssetPath, StringComparer.Ordinal).ThenBy(location => location.SpanStart)
                    .Select(Location).ToArray();
        }

        private static ExportLocation Location(SourceLocation site) => site == null ? null : new ExportLocation
        {
            Path = SafePath(site.AssetPath), Line = site.Line, Column = site.Column,
            SpanStart = site.SpanStart, SpanLength = site.SpanLength
        };

        private static string SafePath(string value)
        {
            if (value == null)
                return null;
            var normalized = value.Replace('\\', '/');
            return normalized.StartsWith("/", StringComparison.Ordinal) || normalized.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ||
                (normalized.Length > 1 && normalized[1] == ':') || normalized.Split('/').Contains("..")
                ? "[external path]" : normalized;
        }

        private static string SafeText(string value) => value == null ? null : LocalPath.Replace(value, "[external path]");
        private static string[] Sorted(IEnumerable<string> values) => values.Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal).ToArray();
        private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);
        private static string Summary(ExportDocument doc) =>
            $"{doc.Scope} · {doc.View} · {Number(doc.NodeCount)} nodes · {Number(doc.EdgeCount)} edges · " +
            (doc.IsPartial ? "partial" : "complete");

        private static void WriteDiagram(TextWriter output, ExportDocument doc, bool mermaid)
        {
            output.WriteLine((mermaid ? "%% " : "// ") + Summary(doc));
            output.WriteLine(mermaid ? "flowchart LR" : "digraph ArchitectureVisualizer {\n  rankdir=LR;");
            foreach (var node in doc.Nodes)
                output.WriteLine(mermaid
                    ? $"  {node.Id}[\"{Mermaid(node.Label)}\"]"
                    : $"  \"{node.Id}\" [label=\"{Dot(node.Label)}\"];");
            foreach (var edge in doc.Edges)
            {
                var label = $"{Number(edge.OccurrenceCount - edge.InferredOccurrenceCount)} observed, " +
                    $"{Number(edge.DeclaredReferences.Length)} declared";
                if (edge.InferredOccurrenceCount > 0)
                    label += $", {Number(edge.InferredOccurrenceCount)} inferred";
                output.WriteLine(mermaid
                    ? $"  {edge.Source} -->|{label}| {edge.Target}"
                    : $"  \"{edge.Source}\" -> \"{edge.Target}\" [label=\"{label}\"];");
            }
            if (!mermaid)
                output.WriteLine("}");
        }

        private static string Mermaid(string value)
        {
            var text = new StringBuilder();
            foreach (var character in value)
            {
                if (char.IsControl(character))
                    text.Append(' ');
                else if ("\"#&<>[]{}|\\".IndexOf(character) >= 0)
                    text.Append('#').Append(Number(character)).Append(';');
                else
                    text.Append(character);
            }
            return text.ToString();
        }

        private static string Dot(string value) =>
            value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r\n", "\\n").Replace("\n", "\\n").Replace("\r", "\\n");

        private static void WriteCsv(TextWriter output, ExportDocument doc, bool whole)
        {
            var evidence = doc.Evidence.ToDictionary(site => site.Id, StringComparer.Ordinal);
            var relationships = doc.Relationships.SelectMany(relation => relation.EvidenceIds.Select(id => (Id: id, Relation: relation)))
                .ToDictionary(item => item.Id, item => item.Relation, StringComparer.Ordinal);
            CsvRow(output, new[] { "scope", "view", "completeness", "nodes", "edges", "record", "source", "target",
                "kind", "assetPath", "line", "column", "evidenceId", "confidence" });
            Row("summary");
            if (whole)
            {
                var typeLabels = doc.Types.ToDictionary(type => type.Id, type => type.Name, StringComparer.Ordinal);
                foreach (var relation in doc.Relationships)
                    foreach (var site in relation.EvidenceIds.Select(id => evidence[id]))
                        Row("evidence", typeLabels.GetValueOrDefault(relation.Source) ?? relation.Source,
                            relation.Target != null ? typeLabels.GetValueOrDefault(relation.Target) ?? relation.Target :
                                relation.UnresolvedTarget, relation.Kind, site, relation.Confidence);
                foreach (var assembly in doc.Assemblies)
                    foreach (var declaration in assembly.DeclaredReferences)
                        Row("declaration", assembly.Name, declaration, "DeclaredAssemblyReference");
            }
            else
            {
                var nodeLabels = doc.Nodes.ToDictionary(node => node.Id, node => node.Label, StringComparer.Ordinal);
                foreach (var edge in doc.Edges)
                {
                    foreach (var site in edge.EvidenceIds.Select(id => evidence[id]))
                    {
                        var relation = relationships[site.Id];
                        Row("evidence", nodeLabels[edge.Source], nodeLabels[edge.Target], relation.Kind, site, relation.Confidence);
                    }
                    foreach (var declaration in edge.DeclaredReferences)
                        Row("declaration", nodeLabels[edge.Source], nodeLabels[edge.Target], declaration);
                }
                foreach (var issue in doc.Issues)
                {
                    var site = evidence[issue.Evidence];
                    Row("issue", nodeLabels[issue.Node], site.TargetSymbol, issue.Kind, site, relationships[site.Id].Confidence);
                }
            }

            void Row(string record, string source = null, string target = null, string kind = null,
                ExportEvidence site = null, string confidence = null)
            {
                CsvRow(output, new[] { doc.Scope, doc.View, doc.IsPartial ? "partial" : "complete",
                    Number(doc.NodeCount), Number(doc.EdgeCount), record, source, target, kind, site?.Source?.Path,
                    site?.Source == null ? null : Number(site.Source.Line), site?.Source == null ? null : Number(site.Source.Column),
                    site?.Id, confidence });
            }
        }

        private static void CsvRow(TextWriter output, IEnumerable<string> values) =>
            output.WriteLine(string.Join(",", values.Select(value =>
            {
                var cell = value ?? string.Empty;
                var trimmed = cell.TrimStart();
                if (cell.Length > 0 && ("\t\r\n".IndexOf(cell[0]) >= 0 ||
                    trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0))
                    cell = "'" + cell;
                return "\"" + cell.Replace("\"", "\"\"") + "\"";
            })));
    }
}
