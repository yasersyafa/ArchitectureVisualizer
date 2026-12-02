using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace ArchitectureVisualizer.Core.Models
{
    [DataContract]
    public sealed class ScanRequest
    {
        public const int CurrentSchemaVersion = 3;

        [DataMember] public int SchemaVersion = CurrentSchemaVersion;
        [DataMember] public string ProjectRoot;
        [DataMember] public string ContextId;
        [DataMember] public AssemblyInput[] Assemblies = Array.Empty<AssemblyInput>();
        [DataMember] public AssemblyInput[] BoundaryAssemblies = Array.Empty<AssemblyInput>();
    }

    [DataContract]
    public sealed class AssemblyInput
    {
        [DataMember] public string Name;
        [DataMember] public string DefinitionPath;
        [DataMember] public string DefinitionGuid;
        [DataMember] public bool EditorOnly;
        [DataMember] public bool IsBoundary;
        [DataMember] public string LanguageVersion;
        [DataMember] public bool AllowUnsafe;
        [DataMember] public string[] Defines = Array.Empty<string>();
        [DataMember] public string[] CompilerArguments = Array.Empty<string>();
        [DataMember] public string[] ResponseFiles = Array.Empty<string>();
        [DataMember] public string[] SourceReferences = Array.Empty<string>();
        [DataMember] public string[] DeclaredReferences = Array.Empty<string>();
        [DataMember] public string[] MetadataReferences = Array.Empty<string>();
        [DataMember] public SourceInput[] Sources = Array.Empty<SourceInput>();
        [DataMember] public bool HasCompilerExtensions;
    }

    [DataContract]
    public sealed class SourceInput
    {
        [DataMember] public string Path;
        [DataMember] public string AssetPath;
        [DataMember] public string AssetGuid;
        [DataMember] public string AssemblyReferencePath;
    }

    public static class ScanProtocol
    {
        public static T Read<T>(Stream stream)
        {
            return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
        }

        public static void Write<T>(Stream stream, T value)
        {
            new DataContractJsonSerializer(typeof(T)).WriteObject(stream, value);
        }
    }
}
