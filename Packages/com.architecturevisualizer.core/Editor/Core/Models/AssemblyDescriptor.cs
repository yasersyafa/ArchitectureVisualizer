using System;
using System.Collections.Generic;
using System.Linq;

namespace ArchitectureVisualizer.Core.Models
{
    public sealed class AssemblyDescriptor
    {
        public string Name { get; }
        public string OutputPath { get; }
        public string AssemblyDefinitionPath { get; }
        public bool IsEditorOnly { get; }
        public IReadOnlyList<string> SourceFiles { get; }
        public IReadOnlyList<string> AssemblyReferences { get; }
        public IReadOnlyList<string> CompiledAssemblyReferences { get; }
        public IReadOnlyList<string> AllReferencePaths { get; }
        public IReadOnlyList<string> Defines { get; }

        public bool HasAssemblyDefinition => !string.IsNullOrWhiteSpace(AssemblyDefinitionPath);

        public AssemblyDescriptor(
            string name,
            string outputPath,
            string assemblyDefinitionPath,
            bool isEditorOnly,
            IEnumerable<string> sourceFiles,
            IEnumerable<string> assemblyReferences,
            IEnumerable<string> compiledAssemblyReferences,
            IEnumerable<string> allReferencePaths,
            IEnumerable<string> defines)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException(
                    "Assembly name cannot be empty.",
                    nameof(name)
                );
            }

            Name = name;
            OutputPath = outputPath ?? string.Empty;
            AssemblyDefinitionPath = assemblyDefinitionPath ?? string.Empty;
            IsEditorOnly = isEditorOnly;
            SourceFiles = CreateSnapshot(sourceFiles);
            AssemblyReferences = CreateSnapshot(assemblyReferences);
            CompiledAssemblyReferences = CreateSnapshot(compiledAssemblyReferences);
            AllReferencePaths = CreateSnapshot(allReferencePaths);
            Defines = CreateSnapshot(defines);
        }

        private static IReadOnlyList<string> CreateSnapshot(IEnumerable<string> values)
        {
            var snapshot = (values ?? Enumerable.Empty<string>())
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray();


            return Array.AsReadOnly(snapshot);
        }
    }
}
