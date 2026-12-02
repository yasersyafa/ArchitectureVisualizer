using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using ArchitectureVisualizer.Core.Enums;

namespace ArchitectureVisualizer.Core.Models
{
    [DataContract]
    public sealed class AnalysisSnapshot
    {
        [DataMember] public int SchemaVersion { get; private set; }
        [DataMember] public string AnalyzerVersion { get; private set; }
        [DataMember] public string InputFingerprint { get; private set; }
        [DataMember] public string ContextId { get; private set; }
        [DataMember] public DateTime Timestamp { get; private set; }
        [DataMember] public bool IsPartial { get; private set; }
        [DataMember] public int ReusedAssemblyCount { get; private set; }
        [DataMember] private FileRecord[] _files;
        [DataMember] private TypeRecord[] _types;
        [DataMember] private AssemblyRecord[] _assemblies;
        [DataMember] private DependencyRelationship[] _relationships;
        [DataMember] private AnalysisDiagnostic[] _diagnostics;

        public IReadOnlyList<FileRecord> Files => Array.AsReadOnly(_files);
        public IReadOnlyList<TypeRecord> Types => Array.AsReadOnly(_types);
        public IReadOnlyList<AssemblyRecord> Assemblies => Array.AsReadOnly(_assemblies);
        public IReadOnlyList<DependencyRelationship> Relationships => Array.AsReadOnly(_relationships);
        public IReadOnlyList<AnalysisDiagnostic> Diagnostics => Array.AsReadOnly(_diagnostics);

        public AnalysisSnapshot(string analyzerVersion, string inputFingerprint, string contextId,
            IEnumerable<FileRecord> files, IEnumerable<TypeRecord> types, IEnumerable<AssemblyRecord> assemblies,
            IEnumerable<DependencyRelationship> relationships, IEnumerable<AnalysisDiagnostic> diagnostics,
            int reusedAssemblyCount = 0)
        {
            SchemaVersion = ScanRequest.CurrentSchemaVersion;
            AnalyzerVersion = analyzerVersion;
            InputFingerprint = inputFingerprint;
            ContextId = contextId;
            Timestamp = DateTime.UtcNow;
            _files = files.ToArray();
            _types = types.ToArray();
            _assemblies = assemblies.ToArray();
            _relationships = relationships.ToArray();
            _diagnostics = diagnostics.ToArray();
            IsPartial = _diagnostics.Any(diagnostic => diagnostic.AffectsCompleteness);
            ReusedAssemblyCount = reusedAssemblyCount;
        }
    }

    [DataContract]
    public sealed class SourceLocation
    {
        [DataMember] public string AssetPath { get; private set; }
        [DataMember] public int Line { get; private set; }
        [DataMember] public int Column { get; private set; }
        [DataMember] public int SpanStart { get; private set; }
        [DataMember] public int SpanLength { get; private set; }

        public SourceLocation(string assetPath, int line, int column, int spanStart, int spanLength)
        {
            AssetPath = assetPath;
            Line = line;
            Column = column;
            SpanStart = spanStart;
            SpanLength = spanLength;
        }

        public override string ToString() => $"{AssetPath}:{Line}:{Column}";
    }

    [DataContract]
    public sealed class FileRecord
    {
        [DataMember] public string AssetGuid { get; private set; }
        [DataMember] public string Path { get; private set; }
        [DataMember] public string AssemblyId { get; private set; }
        [DataMember] public string AssemblyReferencePath { get; private set; }
        [DataMember] private string[] _declaredTypeIds;

        public string Id => string.IsNullOrEmpty(AssetGuid) ? Path : AssetGuid;
        public IReadOnlyList<string> DeclaredTypeIds => Array.AsReadOnly(_declaredTypeIds);

        public FileRecord(SourceInput source, string assemblyId, IEnumerable<string> declaredTypeIds)
        {
            AssetGuid = source.AssetGuid;
            Path = source.AssetPath;
            AssemblyId = assemblyId;
            AssemblyReferencePath = source.AssemblyReferencePath;
            _declaredTypeIds = declaredTypeIds.ToArray();
        }
    }

    [DataContract]
    public sealed class TypeRecord
    {
        [DataMember] public string Id { get; private set; }
        [DataMember] public string AssemblyId { get; private set; }
        [DataMember] public string MetadataName { get; private set; }
        [DataMember] public string Namespace { get; private set; }
        [DataMember] public NodeKind Kind { get; private set; }
        [DataMember] public bool IsBoundary { get; private set; }
        [DataMember] private SourceLocation[] _declarations;

        public IReadOnlyList<SourceLocation> Declarations => Array.AsReadOnly(_declarations);

        public TypeRecord(string id, string assemblyId, string metadataName, string @namespace,
            NodeKind kind, IEnumerable<SourceLocation> declarations, bool isBoundary = false)
        {
            Id = id;
            AssemblyId = assemblyId;
            MetadataName = metadataName;
            Namespace = @namespace;
            Kind = kind;
            IsBoundary = isBoundary;
            _declarations = declarations.ToArray();
        }
    }

    [DataContract]
    public sealed class AssemblyRecord
    {
        [DataMember] public string Id { get; private set; }
        [DataMember] public string Name { get; private set; }
        [DataMember] public string DefinitionPath { get; private set; }
        [DataMember] public string DefinitionGuid { get; private set; }
        [DataMember] public bool EditorOnly { get; private set; }
        [DataMember] public bool IsBoundary { get; private set; }
        [DataMember] private string[] _declaredReferences;

        public IReadOnlyList<string> DeclaredReferences => Array.AsReadOnly(_declaredReferences);
        public bool IsPredefined => string.IsNullOrEmpty(DefinitionPath) &&
            Name is "Assembly-CSharp" or "Assembly-CSharp-Editor" or
                "Assembly-CSharp-firstpass" or "Assembly-CSharp-Editor-firstpass";

        public AssemblyRecord(string id, AssemblyInput assembly)
        {
            Id = id;
            Name = assembly.Name;
            DefinitionPath = assembly.DefinitionPath;
            DefinitionGuid = assembly.DefinitionGuid;
            EditorOnly = assembly.EditorOnly;
            IsBoundary = assembly.IsBoundary;
            _declaredReferences = (assembly.DeclaredReferences ?? Array.Empty<string>()).ToArray();
        }
    }

    public enum DependencyKind
    {
        Inheritance, InterfaceImplementation, FieldType, PropertyType, ConstructorParameter,
        MethodParameter, ReturnType, Invocation, Instantiation, StaticAccess, GenericArgument,
        Attribute, Delegate, EventSubscribe, EventUnsubscribe, EventInvoke, ExtensionInvocation,
        Cast, TypeCheck, TypeOf, UnityComponentLookup, UnityObjectLookup, SerializedType,
        RequireComponent, UnityMonoBehaviour, UnityScriptableObject, UnityEventReference,
        ServiceLookup, ServiceRegistration, InferredServiceBinding, EventBusPublish, EventBusSubscribe,
        SingletonAccess, InferredSingletonRole, StateContract, StateTransition
    }

    [DataContract]
    public sealed class DependencyRelationship
    {
        [DataMember] public string SourceTypeId { get; private set; }
        [DataMember] public string TargetTypeId { get; private set; }
        [DataMember] public string UnresolvedTarget { get; private set; }
        [DataMember] public DependencyKind Kind { get; private set; }
        [DataMember] private DependencyEvidence[] _evidence;

        public bool IsResolved => TargetTypeId != null;
        public bool IsInferred => Kind is DependencyKind.InferredServiceBinding or DependencyKind.InferredSingletonRole;
        public bool IsConfirmed => IsResolved && !IsInferred;
        public string Confidence => IsInferred ? "Inferred" : IsResolved ? "Confirmed" : "Unresolved";
        public IReadOnlyList<DependencyEvidence> Evidence => Array.AsReadOnly(_evidence);

        public DependencyRelationship(string source, string target, string unresolved, DependencyKind kind,
            IEnumerable<DependencyEvidence> evidence)
        {
            SourceTypeId = source;
            TargetTypeId = target;
            UnresolvedTarget = unresolved;
            Kind = kind;
            _evidence = evidence.ToArray();
        }
    }

    [DataContract]
    public sealed class DependencyEvidence
    {
        [DataMember] public string SourceFileId { get; private set; }
        [DataMember] public string SourceSymbol { get; private set; }
        [DataMember] public string TargetSymbol { get; private set; }
        [DataMember] public SourceLocation Source { get; private set; }
        [DataMember] private SourceLocation[] _targets;

        public string AnalyzerId => "roslyn";
        public IReadOnlyList<SourceLocation> Targets => Array.AsReadOnly(_targets);

        public DependencyEvidence(string sourceFileId, string sourceSymbol, string targetSymbol,
            SourceLocation source, IEnumerable<SourceLocation> targets)
        {
            SourceFileId = sourceFileId;
            SourceSymbol = sourceSymbol;
            TargetSymbol = targetSymbol;
            Source = source;
            _targets = targets.ToArray();
        }
    }

    [DataContract]
    public sealed class AnalysisDiagnostic
    {
        [DataMember] public string Code { get; private set; }
        [DataMember] public string Message { get; private set; }
        [DataMember] public string Assembly { get; private set; }
        [DataMember] public SourceLocation Source { get; private set; }
        [DataMember] public bool AffectsCompleteness { get; private set; }

        public AnalysisDiagnostic(string code, string message, string assembly, SourceLocation source = null,
            bool affectsCompleteness = true)
        {
            Code = code;
            Message = message;
            Assembly = assembly;
            Source = source;
            AffectsCompleteness = affectsCompleteness;
        }
    }
}
