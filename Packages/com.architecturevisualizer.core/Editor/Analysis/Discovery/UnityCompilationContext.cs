using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArchitectureVisualizer.Core.Models;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace ArchitectureVisualizer.Analysis.Discovery
{
    public static class UnityCompilationContext
    {
        // Capture on Unity's main thread. The request no longer needs Unity API access.
        public static ScanRequest Capture()
        {
            if (EditorApplication.isCompiling)
                throw new InvalidOperationException("Wait for Unity to finish compiling before scanning.");

            var root = Path.GetDirectoryName(Application.dataPath);
            var available = CompilationPipeline.GetAssemblies(AssembliesType.Editor)
                .ToDictionary(assembly => assembly.name, StringComparer.Ordinal);
            var assemblies = available.Values
                .Where(assembly => assembly.sourceFiles.Any(path => IsProjectSource(AssetPath(root, path))))
                .OrderBy(assembly => assembly.name, StringComparer.Ordinal)
                .ToArray();
            var selected = new HashSet<string>(assemblies.Select(assembly => assembly.name), StringComparer.Ordinal);
            var selectedOutputs = new HashSet<string>(
                assemblies.Select(assembly => AbsolutePath(root, assembly.outputPath)), StringComparer.Ordinal);
            var boundaries = AssetDatabase.GetAllAssetPaths()
                .Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) &&
                    (path.EndsWith(".asmdef", StringComparison.Ordinal) || path.EndsWith(".asmref", StringComparison.Ordinal)))
                .GroupBy(path => path.Substring(0, path.LastIndexOf('/')), StringComparer.Ordinal)
                .ToDictionary(folder => folder.Key,
                    folder => ReadBoundary(root, folder.OrderBy(path => path, StringComparer.Ordinal).First()),
                    StringComparer.Ordinal);
            var inputs = assemblies
                .Select(assembly => CaptureAssembly(root, assembly, selected, selectedOutputs, boundaries)).ToArray();
            var referenced = new Dictionary<string, AssemblyInput>(StringComparer.Ordinal);
            foreach (var assembly in assemblies.SelectMany(item => item.assemblyReferences))
            {
                if (!selected.Contains(assembly.name) && !referenced.ContainsKey(assembly.name))
                    referenced.Add(assembly.name, DescribeAssembly(root, assembly.name, assembly, isBoundary: true));
            }
            foreach (var reference in inputs.SelectMany(input => input.DeclaredReferences).Distinct(StringComparer.Ordinal))
            {
                var definition = DefinitionForReference(reference);
                var name = reference.StartsWith("GUID:", StringComparison.OrdinalIgnoreCase)
                    ? ReadDefinition(root, definition)?.name : reference;
                if (string.IsNullOrEmpty(name) || selected.Contains(name) || referenced.ContainsKey(name) ||
                    string.IsNullOrEmpty(definition))
                    continue;

                available.TryGetValue(name, out var assembly);
                referenced.Add(name, DescribeAssembly(root, name, assembly, isBoundary: true, definition));
            }

            return new ScanRequest
            {
                ProjectRoot = root,
                ContextId = $"Unity {Application.unityVersion} | Editor | {EditorUserBuildSettings.activeBuildTarget}",
                Assemblies = inputs,
                BoundaryAssemblies = referenced.Values.OrderBy(assembly => assembly.Name, StringComparer.Ordinal).ToArray()
            };
        }

        private static AssemblyInput CaptureAssembly(string root, Assembly assembly, HashSet<string> selected,
            HashSet<string> selectedOutputs, Dictionary<string, (string ReferencePath, string TargetDefinition)> boundaries)
        {
            var input = DescribeAssembly(root, assembly.name, assembly, isBoundary: false);
            var options = assembly.compilerOptions;
            input.LanguageVersion = options.LanguageVersion;
            input.AllowUnsafe = options.AllowUnsafeCode;
            input.Defines = assembly.defines;
            input.CompilerArguments = options.AdditionalCompilerArguments ?? Array.Empty<string>();
            input.ResponseFiles = (options.ResponseFiles ?? Array.Empty<string>())
                .Select(path => AbsolutePath(root, path)).ToArray();
            input.HasCompilerExtensions = options.RoslynAnalyzerDllPaths?.Length > 0;
            input.SourceReferences = assembly.assemblyReferences.Select(reference => reference.name)
                .Where(selected.Contains).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            input.MetadataReferences = assembly.allReferences.Select(path => AbsolutePath(root, path))
                .Where(path => !selectedOutputs.Contains(path)).Distinct(StringComparer.Ordinal)
                .OrderBy(path => path, StringComparer.Ordinal).ToArray();
            input.Sources = assembly.sourceFiles.Select(path => CaptureSource(root, path, input, boundaries))
                .OrderBy(source => source.AssetPath, StringComparer.Ordinal).ToArray();
            return input;
        }

        private static AssemblyInput DescribeAssembly(string root, string name, Assembly assembly, bool isBoundary,
            string definition = null)
        {
            definition ??= CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(name);
            var info = ReadDefinition(root, definition);
            return new AssemblyInput
            {
                Name = name,
                DefinitionPath = definition,
                DefinitionGuid = string.IsNullOrEmpty(definition) ? null : AssetDatabase.AssetPathToGUID(definition),
                EditorOnly = assembly != null ? (assembly.flags & AssemblyFlags.EditorAssembly) != 0
                    : info?.includePlatforms?.SequenceEqual(new[] { "Editor" }) == true,
                IsBoundary = isBoundary,
                DeclaredReferences = info?.references ?? Array.Empty<string>()
            };
        }

        private static SourceInput CaptureSource(string root, string source, AssemblyInput assembly,
            Dictionary<string, (string ReferencePath, string TargetDefinition)> boundaries)
        {
            var assetPath = AssetPath(root, source);
            return new SourceInput
            {
                AssetPath = assetPath,
                Path = ResolveFile(root, assetPath),
                AssetGuid = IsProjectSource(assetPath) ? AssetDatabase.AssetPathToGUID(assetPath) : null,
                AssemblyReferencePath = FindAssemblyReference(assetPath, assembly, boundaries)
            };
        }

        private static (string ReferencePath, string TargetDefinition) ReadBoundary(string root, string path)
        {
            if (!path.EndsWith(".asmref", StringComparison.Ordinal))
                return default;
            var reference = ReadDefinition(root, path)?.reference;
            return string.IsNullOrEmpty(reference) ? default : (path, DefinitionForReference(reference));
        }

        private static string FindAssemblyReference(string assetPath, AssemblyInput assembly,
            Dictionary<string, (string ReferencePath, string TargetDefinition)> boundaries)
        {
            var folderEnd = assetPath.LastIndexOf('/');
            while (folderEnd > 0)
            {
                var folder = assetPath.Substring(0, folderEnd);
                if (boundaries.TryGetValue(folder, out var boundary))
                    return !string.IsNullOrEmpty(boundary.TargetDefinition) &&
                        boundary.TargetDefinition == assembly.DefinitionPath ? boundary.ReferencePath : null;
                folderEnd = folder.LastIndexOf('/');
            }
            return null;
        }

        private static string DefinitionForReference(string reference) =>
            reference.StartsWith("GUID:", StringComparison.OrdinalIgnoreCase)
                ? AssetDatabase.GUIDToAssetPath(reference.Substring(5))
                : CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(reference);

        private static string ResolveFile(string root, string assetPath)
        {
            var path = AbsolutePath(root, assetPath);
            if (File.Exists(path) || !assetPath.StartsWith("Packages/", StringComparison.Ordinal))
                return path;

            var package = PackageInfo.FindForAssetPath(assetPath);
            return package == null
                ? path
                : Path.Combine(package.resolvedPath, assetPath.Substring(package.assetPath.Length + 1));
        }

        private static AssemblyDefinition ReadDefinition(string root, string definition)
        {
            if (string.IsNullOrEmpty(definition))
                return null;

            var path = ResolveFile(root, definition);
            return File.Exists(path)
                ? JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(path)) : null;
        }

        private static bool IsProjectSource(string path) =>
            path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);

        private static string AssetPath(string root, string path) =>
            Path.GetRelativePath(root, AbsolutePath(root, path)).Replace('\\', '/');

        private static string AbsolutePath(string root, string path) => Path.GetFullPath(Path.Combine(root, path));

        [Serializable]
        private sealed class AssemblyDefinition
        {
            public string name = null;
            public string reference = null;
            public string[] includePlatforms = Array.Empty<string>();
            public string[] references = Array.Empty<string>();
        }
    }
}
