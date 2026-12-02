using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArchitectureVisualizer.Core.Models;

namespace ArchitectureVisualizer.Core.Graph
{
    internal sealed class GraphProjector
    {
        private readonly AnalysisSnapshot _snapshot;
        private readonly GraphQuery _query;
        private readonly Dictionary<string, AssemblyRecord> _assemblies;
        private readonly Dictionary<string, FileRecord> _files;
        private readonly Dictionary<string, FileRecord> _paths;
        private readonly Dictionary<string, TypeRecord> _types;
        private readonly HashSet<string> _fileScope;
        private readonly HashSet<string> _typeScope;
        private readonly string _folderRoot;
        private readonly Dictionary<string, Group> _groups = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Group> _fileGroups = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Group> _typeGroups = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Source, string Target), Edge> _edges = new();
        private readonly List<ProjectionIssue> _issues = new();

        public GraphProjector(AnalysisSnapshot snapshot, GraphQuery query)
        {
            _snapshot = snapshot;
            _query = query;
            _folderRoot = NormalizePath(string.IsNullOrWhiteSpace(query.FolderRoot) ? "Assets" : query.FolderRoot);
            _fileScope = query.FileScope?.ToHashSet(StringComparer.Ordinal);
            _typeScope = query.TypeScope?.ToHashSet(StringComparer.Ordinal);
            _assemblies = snapshot.Assemblies.ToDictionary(assembly => assembly.Id, StringComparer.Ordinal);
            var exclusions = query.ExcludedPaths.Select(NormalizePath).Where(path => path.Length > 0).ToArray();
            _files = snapshot.Files.Where(file => ShowAssembly(file.AssemblyId) &&
                    !exclusions.Any(path => IsWithin(file.Path, path, '/')))
                .ToDictionary(file => file.Id, StringComparer.Ordinal);
            _paths = _files.Values.ToDictionary(file => file.Path, StringComparer.Ordinal);
            _types = snapshot.Types.Where(type => ShowAssembly(type.AssemblyId) &&
                    (type.IsBoundary || type.Declarations.Any(location => _paths.ContainsKey(location.AssetPath))))
                .ToDictionary(type => type.Id, StringComparer.Ordinal);
        }

        public GraphProjection Project()
        {
            if (_query.View == GraphViewKind.Assembly)
                BuildAssemblyGroups();
            else if (_query.View == GraphViewKind.Class || _query.View == GraphViewKind.Namespace)
                BuildTypeGroups();
            else
                BuildFileGroups();

            AddObservedEdges();
            if (_query.View == GraphViewKind.Assembly)
                AddDeclarations();

            var edges = _edges.Values.Where(edge => edge.Evidence.Count > 0 || edge.Declarations.Count > 0)
                .Select(edge => edge.ToGraphEdge()).ToArray();
            var visibleIds = _groups.Values.Where(group => group.InScope)
                .Select(group => group.Id).ToHashSet(StringComparer.Ordinal);
            if (_query.ShowBoundary)
            {
                foreach (var edge in edges)
                {
                    if (_groups[edge.SourceId].InScope || _groups[edge.TargetId].InScope)
                    {
                        visibleIds.Add(edge.SourceId);
                        visibleIds.Add(edge.TargetId);
                    }
                }
            }
            var internalEdges = edges.Where(edge => edge.IsInternal && visibleIds.Contains(edge.SourceId)).ToArray();
            var visibleEdges = edges.Where(edge => (_query.ShowInternal || !edge.IsInternal) &&
                visibleIds.Contains(edge.SourceId) && visibleIds.Contains(edge.TargetId)).ToArray();
            var totalNodes = visibleIds.Count;
            var totalEdges = visibleEdges.Length;
            var search = _query.Search?.Trim();
            if (!string.IsNullOrEmpty(search))
                visibleIds.RemoveWhere(id => !_groups[id].Matches(search));

            visibleEdges = visibleEdges.Where(edge =>
                visibleIds.Contains(edge.SourceId) && visibleIds.Contains(edge.TargetId)).ToArray();
            if (_query.FocusNodeId != null && visibleIds.Contains(_query.FocusNodeId))
                visibleIds = Neighborhood(_query.FocusNodeId, visibleEdges);

            return new GraphProjection(visibleIds.Select(id => _groups[id].ToNode()),
                visibleEdges.Where(edge => visibleIds.Contains(edge.SourceId) && visibleIds.Contains(edge.TargetId)),
                internalEdges.Where(edge => visibleIds.Contains(edge.SourceId)),
                _issues.Where(issue => visibleIds.Contains(issue.SourceNodeId)), totalNodes, totalEdges);
        }

        private void BuildFileGroups()
        {
            var folderView = _query.View == GraphViewKind.Folder;
            foreach (var file in _files.Values)
            {
                var inRoot = !folderView || IsWithin(file.Path, _folderRoot, '/');
                var folder = folderView ? FolderGroup(file.Path, inRoot ? _folderRoot : "Assets") : null;
                var id = folderView ? "folder:" + folder : file.Id;
                var group = GetGroup(id, Path.GetFileName(folder ?? file.Path), folder ?? file.Path, folder);
                group.InScope |= inRoot && (_fileScope == null || _fileScope.Contains(file.Id));
                group.Files.Add(file);
                foreach (var typeId in file.DeclaredTypeIds)
                {
                    if (_types.TryGetValue(typeId, out var type))
                        group.Types.Add(type);
                }
                if (!folderView)
                    group.Locations.Add(AtStart(file.Path));
                _fileGroups.Add(file.Id, group);
            }
        }

        private void BuildTypeGroups()
        {
            var namespaceView = _query.View == GraphViewKind.Namespace;
            foreach (var type in _types.Values.Where(type => !type.IsBoundary || _query.ShowBoundary))
            {
                var inRoot = !namespaceView || _query.NamespaceRoot == null ||
                    IsWithin(type.Namespace, _query.NamespaceRoot, '.');
                var path = namespaceView ? GroupPath(type.Namespace, inRoot ? _query.NamespaceRoot : null, '.') : null;
                var id = namespaceView ? "namespace:" + path : type.Id;
                var label = namespaceView ? (path.Length == 0 ? "(global namespace)" : path) :
                    type.MetadataName.Substring(type.Namespace.Length == 0 ? 0 : type.Namespace.Length + 1);
                var detail = namespaceView ? label : $"{type.Kind} {type.MetadataName}\n{type.AssemblyId}";
                var group = GetGroup(id, label, detail, path);
                group.Types.Add(type);
                var declarations = type.Declarations.Where(location => _paths.ContainsKey(location.AssetPath)).ToArray();
                foreach (var declaration in declarations)
                {
                    group.Files.Add(_paths[declaration.AssetPath]);
                }
                if (!namespaceView)
                    group.Locations.AddRange(type.IsBoundary ? type.Declarations : declarations);
                group.InScope |= !type.IsBoundary && inRoot && (_typeScope == null || _typeScope.Contains(type.Id)) &&
                    (_fileScope == null || declarations.Any(location => _fileScope.Contains(_paths[location.AssetPath].Id)));
                _typeGroups.Add(type.Id, group);
            }
        }

        private void BuildAssemblyGroups()
        {
            var byAssembly = _files.Values.ToLookup(file => file.AssemblyId, StringComparer.Ordinal);
            foreach (var assembly in _assemblies.Values.Where(assembly => ShowAssembly(assembly.Id)))
            {
                var classification = assembly.IsPredefined ? "Predefined" :
                    string.IsNullOrEmpty(assembly.DefinitionPath) ? "Compiled metadata" : "Assembly definition";
                var flags = assembly.EditorOnly ? "Editor" : "Player-compatible or external";
                var group = GetGroup(assembly.Id, assembly.Name, $"{classification} · {flags}\n{assembly.DefinitionPath}", null);
                if (!string.IsNullOrEmpty(assembly.DefinitionPath))
                    group.Locations.Add(AtStart(assembly.DefinitionPath));
                foreach (var file in byAssembly[assembly.Id])
                    group.Files.Add(file);
                foreach (var link in group.Files.Select(file => file.AssemblyReferencePath)
                             .Where(path => !string.IsNullOrEmpty(path)).Distinct(StringComparer.Ordinal)
                             .OrderBy(path => path, StringComparer.Ordinal))
                    group.Locations.Add(AtStart(link));
                group.InScope = !assembly.IsBoundary &&
                    group.Files.Any(file => _fileScope == null || _fileScope.Contains(file.Id));
            }

            foreach (var type in _types.Values)
            {
                if (_groups.TryGetValue(type.AssemblyId, out var group))
                    group.Types.Add(type);
            }
        }

        private void AddObservedEdges()
        {
            foreach (var relationship in _snapshot.Relationships)
            {
                var includedKind = _query.Kind == null || _query.Kind == relationship.Kind;
                _types.TryGetValue(relationship.TargetTypeId ?? string.Empty, out var targetType);
                foreach (var occurrence in relationship.Evidence)
                {
                    if (!_files.TryGetValue(occurrence.SourceFileId, out var file))
                        continue;
                    var source = relationship.Kind == DependencyKind.InferredServiceBinding &&
                        _types.TryGetValue(relationship.SourceTypeId, out var contract)
                        ? GroupForTarget(contract, contract.Declarations, out _)
                        : GroupForSource(relationship.SourceTypeId, file);
                    if (source == null ||
                        (source.InScope && _fileScope != null && !_fileScope.Contains(file.Id)))
                        continue;

                    var evidence = new GraphEvidence(relationship, occurrence);
                    if (!relationship.IsResolved)
                    {
                        if (includedKind && _query.Confidence is DependencyConfidence.All or DependencyConfidence.Unresolved)
                            _issues.Add(new ProjectionIssue(source.Id, ProjectionIssueKind.Unresolved,
                                evidence, occurrence.Targets));
                        continue;
                    }

                    var candidates = occurrence.Targets;
                    if (candidates.Count == 0 && targetType != null)
                        candidates = targetType.Declarations;
                    var target = GroupForTarget(targetType, candidates, out var ambiguous);
                    var confidence = relationship.IsInferred ? DependencyConfidence.Inferred : DependencyConfidence.Confirmed;
                    var includeEvidence = includedKind && (_query.Confidence == DependencyConfidence.All ||
                        _query.Confidence == confidence);
                    if (target == null || (!target.InScope && !_query.ShowBoundary))
                    {
                        if (includeEvidence)
                            _issues.Add(new ProjectionIssue(source.Id,
                                ambiguous ? ProjectionIssueKind.AmbiguousTarget : ProjectionIssueKind.OutsideScope,
                                evidence, candidates));
                        continue;
                    }

                    var edge = GetEdge(source.Id, target.Id);
                    edge.Observed |= relationship.IsConfirmed;
                    if (includeEvidence)
                        edge.Evidence.Add(evidence);
                }
            }
        }

        private Group GroupForSource(string typeId, FileRecord file)
        {
            if (_query.View == GraphViewKind.Assembly)
                return _groups.GetValueOrDefault(file.AssemblyId);
            if (_query.View == GraphViewKind.Folder || _query.View == GraphViewKind.Script)
                return _fileGroups.GetValueOrDefault(file.Id);
            return _typeGroups.GetValueOrDefault(typeId);
        }

        private Group GroupForTarget(TypeRecord type, IReadOnlyList<SourceLocation> candidates, out bool ambiguous)
        {
            ambiguous = false;
            if (_query.View == GraphViewKind.Assembly)
                return type == null ? null : _groups.GetValueOrDefault(type.AssemblyId);
            if (_query.View == GraphViewKind.Class || _query.View == GraphViewKind.Namespace)
                return type == null ? null : _typeGroups.GetValueOrDefault(type.Id);

            var paths = candidates.Select(location => location.AssetPath).Distinct(StringComparer.Ordinal).ToArray();
            if (paths.Length == 0)
                return null;
            var groups = paths.Select(path =>
            {
                if (_paths.TryGetValue(path, out var file))
                    return _fileGroups[file.Id];
                // Keep distinct unknown files distinct when deciding whether there is a unique target.
                return null;
            }).ToArray();
            if (paths.Length > 1 && (groups.Any(group => group == null) || groups.Distinct().Count() != 1))
            {
                ambiguous = true;
                return null;
            }
            return groups[0];
        }

        private void AddDeclarations()
        {
            if (_query.Confidence == DependencyConfidence.Inferred)
                return;
            var names = _assemblies.Values.ToLookup(assembly => assembly.Name, StringComparer.Ordinal);
            var guids = _assemblies.Values.Where(assembly => !string.IsNullOrEmpty(assembly.DefinitionGuid))
                .ToLookup(assembly => assembly.DefinitionGuid, StringComparer.OrdinalIgnoreCase);
            foreach (var assembly in _assemblies.Values)
            {
                if (!_groups.TryGetValue(assembly.Id, out var source))
                    continue;
                foreach (var declared in assembly.DeclaredReferences)
                {
                    var isGuid = declared.StartsWith("GUID:", StringComparison.OrdinalIgnoreCase);
                    var candidates = (isGuid ? guids[declared.Substring(5)] : names[declared]).ToArray();
                    var targetsInScope = candidates.Where(target => !target.IsBoundary).ToArray();
                    if (targetsInScope.Length > 0)
                        candidates = targetsInScope;
                    if (candidates.Length != 1)
                    {
                        if (_query.Confidence != DependencyConfidence.Confirmed)
                            source.Unresolved.Add(declared);
                        continue;
                    }
                    if (_query.Confidence != DependencyConfidence.Unresolved &&
                        _groups.TryGetValue(candidates[0].Id, out var target))
                        GetEdge(source.Id, target.Id).Declarations.Add(declared);
                }
            }
        }

        private HashSet<string> Neighborhood(string start, IEnumerable<GraphEdge> edges)
        {
            var outgoing = edges.ToLookup(edge => edge.SourceId, StringComparer.Ordinal);
            var incoming = edges.ToLookup(edge => edge.TargetId, StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal) { start };
            var queue = new Queue<(string Id, int Depth)>();
            queue.Enqueue((start, 0));
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (current.Depth >= _query.TraversalDepth)
                    continue;
                if (_query.Direction != TraversalDirection.Incoming)
                    foreach (var edge in outgoing[current.Id])
                        Enqueue(edge.TargetId);
                if (_query.Direction != TraversalDirection.Outgoing)
                    foreach (var edge in incoming[current.Id])
                        Enqueue(edge.SourceId);

                void Enqueue(string id)
                {
                    if (seen.Add(id))
                        queue.Enqueue((id, current.Depth + 1));
                }
            }
            return seen;
        }

        private Group GetGroup(string id, string label, string detail, string path)
        {
            if (!_groups.TryGetValue(id, out var group))
            {
                group = new Group(id, label, detail, path);
                _groups.Add(id, group);
            }
            return group;
        }

        private Edge GetEdge(string source, string target)
        {
            if (!_edges.TryGetValue((source, target), out var edge))
            {
                edge = new Edge(source, target);
                _edges.Add((source, target), edge);
            }
            return edge;
        }

        private bool ShowAssembly(string id)
        {
            if (_query.AssemblyVisibility == AssemblyVisibility.All || !_assemblies.TryGetValue(id, out var assembly))
                return true;
            return assembly.EditorOnly == (_query.AssemblyVisibility == AssemblyVisibility.Editor);
        }

        private string FolderGroup(string file, string root) => GroupPath(file.Substring(0, file.LastIndexOf('/')), root, '/');

        private string GroupPath(string path, string root, char separator)
        {
            if (string.IsNullOrEmpty(path))
                return string.Empty;
            var segments = path.Split(separator);
            var count = Math.Max(1, Math.Max(0, _query.GroupDepth) +
                (string.IsNullOrEmpty(root) ? 0 : root.Split(separator).Length));
            return string.Join(separator.ToString(), segments.Take(count));
        }

        private static bool IsWithin(string path, string root, char separator) =>
            path == root || (root.Length > 0 && path.StartsWith(root + separator, StringComparison.Ordinal));

        private static string NormalizePath(string path) => path.Trim().Replace('\\', '/').Trim('/');
        private static SourceLocation AtStart(string path) => new SourceLocation(path, 1, 1, 0, 0);

        private sealed class Group
        {
            public readonly string Id;
            public readonly string Label;
            public readonly string Detail;
            public readonly string Path;
            public readonly HashSet<FileRecord> Files = new();
            public readonly HashSet<TypeRecord> Types = new();
            public readonly List<SourceLocation> Locations = new();
            public readonly HashSet<string> Unresolved = new(StringComparer.Ordinal);
            public bool InScope;

            public Group(string id, string label, string detail, string path)
            {
                Id = id;
                Label = label;
                Detail = detail;
                Path = path;
            }

            public GraphNode ToNode() => new GraphNode(Id, Label, Detail, Locations, Path, !InScope, Files, Types, Unresolved);

            public bool Matches(string search)
            {
                return Contains(Label) || Contains(Detail) || Locations.Any(location => Contains(location.AssetPath)) ||
                    Files.Any(file => Contains(file.Path) || Contains(file.AssemblyReferencePath)) ||
                    Types.Any(type => Contains(type.MetadataName));

                bool Contains(string value) =>
                    value != null && value.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        private sealed class Edge
        {
            public readonly string Source;
            public readonly string Target;
            public readonly List<GraphEvidence> Evidence = new();
            public readonly HashSet<string> Declarations = new(StringComparer.Ordinal);
            public bool Observed;

            public Edge(string source, string target)
            {
                Source = source;
                Target = target;
            }

            public GraphEdge ToGraphEdge() => new GraphEdge(Source, Target, Evidence, Declarations, Observed);
        }
    }
}
