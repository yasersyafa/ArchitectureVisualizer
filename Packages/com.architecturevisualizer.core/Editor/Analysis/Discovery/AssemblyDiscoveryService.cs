using System;
using System.Collections.Generic;
using System.Linq;
using ArchitectureVisualizer.Core.Enums;
using ArchitectureVisualizer.Core.Interfaces;
using ArchitectureVisualizer.Core.Models;
using UnityEditor.Compilation;

namespace ArchitectureVisualizer.Analysis.Discovery
{
    public sealed class AssemblyDiscoveryService
        : IAssemblyDiscoveryService
    {
        public IReadOnlyList<AssemblyDescriptor> Discover(
            CompilationContext context)
        {
            var assembliesType = MapContext(context);

            var unityAssemblies =
                CompilationPipeline.GetAssemblies(assembliesType);

            var descriptors = unityAssemblies
                .Select(MapAssembly)
                .OrderBy(
                    assembly => assembly.Name,
                    StringComparer.Ordinal
                )
                .ToArray();

            return Array.AsReadOnly(descriptors);
        }

        private static AssemblyDescriptor MapAssembly(
            Assembly assembly)
        {
            var definitionPath = CompilationPipeline
                .GetAssemblyDefinitionFilePathFromAssemblyName(
                    assembly.name
                );

            var isEditorOnly =
                (assembly.flags & AssemblyFlags.EditorAssembly) != 0;

            var assemblyReferences = assembly.assemblyReferences
                .Select(reference => reference.name);

            return new AssemblyDescriptor(
                name: assembly.name,
                outputPath: assembly.outputPath,
                assemblyDefinitionPath: definitionPath,
                isEditorOnly: isEditorOnly,
                sourceFiles: assembly.sourceFiles,
                assemblyReferences: assemblyReferences,
                compiledAssemblyReferences:
                    assembly.compiledAssemblyReferences,
                allReferencePaths: assembly.allReferences,
                defines: assembly.defines
            );
        }

        private static AssembliesType MapContext(
            CompilationContext context)
        {
            switch (context)
            {
                case CompilationContext.Editor:
                    return AssembliesType.Editor;

                case CompilationContext.Player:
                    return AssembliesType.Player;

                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(context),
                        context,
                        "Unsupported compilation context."
                    );
            }
        }
    }
}