using System.Runtime.Serialization;

namespace ArchitectureVisualizer.Infrastructure.Export
{
    [DataContract]
    internal sealed class ExportDocument
    {
        [DataMember] public int SchemaVersion = 1;
        [DataMember] public int SnapshotSchema;
        [DataMember] public string AnalyzerVersion;
        [DataMember] public string InputFingerprint;
        [DataMember] public string Context;
        [DataMember] public string Scope;
        [DataMember] public string View;
        [DataMember] public bool IsPartial;
        [DataMember] public int NodeCount;
        [DataMember] public int EdgeCount;
        [DataMember] public ExportNode[] Nodes;
        [DataMember] public ExportEdge[] Edges;
        [DataMember] public ExportRelationship[] Relationships;
        [DataMember] public ExportEvidence[] Evidence;
        [DataMember] public ExportFile[] Files;
        [DataMember] public ExportType[] Types;
        [DataMember] public ExportAssembly[] Assemblies;
        [DataMember] public ExportIssue[] Issues;
        [DataMember] public ExportDiagnostic[] Diagnostics;
    }

    [DataContract]
    internal sealed class ExportNode
    {
        [DataMember] public string Id;
        [DataMember] public string Label;
        [DataMember] public string Detail;
        [DataMember] public bool IsBoundary;
        [DataMember] public string[] MemberIds;
    }

    [DataContract]
    internal sealed class ExportEdge
    {
        [DataMember] public string Source;
        [DataMember] public string Target;
        [DataMember] public int RelationshipCount;
        [DataMember] public int OccurrenceCount;
        [DataMember] public int InferredOccurrenceCount;
        [DataMember] public string[] RelationshipIds;
        [DataMember] public string[] EvidenceIds;
        [DataMember] public string[] DeclaredReferences;
    }

    [DataContract]
    internal sealed class ExportRelationship
    {
        [DataMember] public string Id;
        [DataMember] public string Source;
        [DataMember] public string Target;
        [DataMember] public string UnresolvedTarget;
        [DataMember] public string Kind;
        [DataMember] public string Confidence;
        [DataMember] public string[] EvidenceIds;
    }

    [DataContract]
    internal sealed class ExportEvidence
    {
        [DataMember] public string Id;
        [DataMember] public string SourceFile;
        [DataMember] public string SourceSymbol;
        [DataMember] public string TargetSymbol;
        [DataMember] public ExportLocation Source;
        [DataMember] public ExportLocation[] Targets;
    }

    [DataContract]
    internal sealed class ExportLocation
    {
        [DataMember] public string Path;
        [DataMember] public int Line;
        [DataMember] public int Column;
        [DataMember] public int SpanStart;
        [DataMember] public int SpanLength;
    }

    [DataContract]
    internal sealed class ExportFile
    {
        [DataMember] public string Id;
        [DataMember] public string Path;
        [DataMember] public string AssetGuid;
        [DataMember] public string Assembly;
        [DataMember] public string Asmref;
        [DataMember] public string[] Types;
    }

    [DataContract]
    internal sealed class ExportType
    {
        [DataMember] public string Id;
        [DataMember] public string Assembly;
        [DataMember] public string Name;
        [DataMember] public string Namespace;
        [DataMember] public string Kind;
        [DataMember] public bool IsBoundary;
        [DataMember] public ExportLocation[] Declarations;
    }

    [DataContract]
    internal sealed class ExportAssembly
    {
        [DataMember] public string Id;
        [DataMember] public string Name;
        [DataMember] public string Definition;
        [DataMember] public string Guid;
        [DataMember] public bool IsEditor;
        [DataMember] public bool IsBoundary;
        [DataMember] public string[] DeclaredReferences;
    }

    [DataContract]
    internal sealed class ExportIssue
    {
        [DataMember] public string Node;
        [DataMember] public string Kind;
        [DataMember] public string Evidence;
    }

    [DataContract]
    internal sealed class ExportDiagnostic
    {
        [DataMember] public string Code;
        [DataMember] public string Message;
        [DataMember] public string Assembly;
        [DataMember] public ExportLocation Source;
        [DataMember] public bool AffectsCompleteness;
    }
}
