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
            var assemblies = CompilationPipeline.GetAssemblies(AssembliesType.Editor)
                .Where(assembly => assembly.sourceFiles.Any(path => IsProjectSource(AssetPath(root, path))))
                .OrderBy(assembly => assembly.name, StringComparer.Ordinal)
                .ToArray();
            var selected = new HashSet<string>(assemblies.Select(assembly => assembly.name), StringComparer.Ordinal);
            var selectedOutputs = new HashSet<string>(
                assemblies.Select(assembly => AbsolutePath(root, assembly.outputPath)), StringComparer.Ordinal);

            return new ScanRequest
            {
                ProjectRoot = root,
                ContextId = $"Unity {Application.unityVersion} | Editor | {EditorUserBuildSettings.activeBuildTarget}",
                Assemblies = assemblies.Select(assembly => CaptureAssembly(root, assembly, selected, selectedOutputs))
                    .ToArray()
            };
        }

        private static AssemblyInput CaptureAssembly(string root, Assembly assembly, HashSet<string> selected,
            HashSet<string> selectedOutputs)
        {
            var definition = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly.name);
            var options = assembly.compilerOptions;
            return new AssemblyInput
            {
                Name = assembly.name,
                DefinitionPath = definition,
                DefinitionGuid = string.IsNullOrEmpty(definition) ? null : AssetDatabase.AssetPathToGUID(definition),
                EditorOnly = (assembly.flags & AssemblyFlags.EditorAssembly) != 0,
                LanguageVersion = options.LanguageVersion,
                AllowUnsafe = options.AllowUnsafeCode,
                Defines = assembly.defines,
                CompilerArguments = options.AdditionalCompilerArguments ?? Array.Empty<string>(),
                ResponseFiles = (options.ResponseFiles ?? Array.Empty<string>())
                    .Select(path => AbsolutePath(root, path)).ToArray(),
                HasCompilerExtensions = options.RoslynAnalyzerDllPaths?.Length > 0,
                SourceReferences = assembly.assemblyReferences.Select(reference => reference.name)
                    .Where(selected.Contains).OrderBy(name => name, StringComparer.Ordinal).ToArray(),
                DeclaredReferences = ReadDeclaredReferences(root, definition),
                MetadataReferences = assembly.allReferences.Select(path => AbsolutePath(root, path))
                    .Where(path => !selectedOutputs.Contains(path)).Distinct(StringComparer.Ordinal)
                    .OrderBy(path => path, StringComparer.Ordinal).ToArray(),
                Sources = assembly.sourceFiles.Select(path => CaptureSource(root, path))
                    .OrderBy(source => source.AssetPath, StringComparer.Ordinal).ToArray()
            };
        }

        private static SourceInput CaptureSource(string root, string source)
        {
            var assetPath = AssetPath(root, source);
            return new SourceInput
            {
                AssetPath = assetPath,
                Path = ResolveFile(root, assetPath),
                AssetGuid = IsProjectSource(assetPath) ? AssetDatabase.AssetPathToGUID(assetPath) : null
            };
        }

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

        private static string[] ReadDeclaredReferences(string root, string definition)
        {
            if (string.IsNullOrEmpty(definition))
                return Array.Empty<string>();

            var path = ResolveFile(root, definition);
            return File.Exists(path)
                ? JsonUtility.FromJson<AssemblyDefinition>(File.ReadAllText(path))?.references ?? Array.Empty<string>()
                : Array.Empty<string>();
        }

        private static bool IsProjectSource(string path) =>
            path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);

        private static string AssetPath(string root, string path) =>
            Path.GetRelativePath(root, AbsolutePath(root, path)).Replace('\\', '/');

        private static string AbsolutePath(string root, string path) => Path.GetFullPath(Path.Combine(root, path));

        [Serializable]
        private sealed class AssemblyDefinition
        {
            public string[] references = Array.Empty<string>();
        }
    }
}
