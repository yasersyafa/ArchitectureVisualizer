using System.Linq;
using System.Text;
using ArchitectureVisualizer.Analysis.Discovery;
using ArchitectureVisualizer.Core.Enums;
using ArchitectureVisualizer.Core.Interfaces;
using UnityEditor;
using UnityEngine;

namespace ArchitectureVisualizer.Editor.Bootstrap
{
    internal static class AssemblyDiscoveryProbe
    {
        [MenuItem(
            "Tools/Architecture Visualizer/Debug/Discover Assemblies"
        )]
        private static void DiscoverAssemblies()
        {
            IAssemblyDiscoveryService service =
                new AssemblyDiscoveryService();

            var assemblies = service.Discover(
                CompilationContext.Editor
            );

            var report = new StringBuilder();

            report.AppendLine(
                "[Architecture Visualizer] Assembly Discovery"
            );

            report.AppendLine($"Total assemblies: {assemblies.Count}");

            report.AppendLine(
                $"Editor-only assemblies: " +
                assemblies.Count(assembly => assembly.IsEditorOnly)
            );

            report.AppendLine(
                $"Total source files: " +
                assemblies.Sum(assembly => assembly.SourceFiles.Count)
            );

            report.AppendLine();

            foreach (var assembly in assemblies)
            {
                report.AppendLine($"Assembly: {assembly.Name}");

                report.AppendLine(
                    $"  Editor only: {assembly.IsEditorOnly}"
                );

                report.AppendLine(
                    $"  Has asmdef: {assembly.HasAssemblyDefinition}"
                );

                report.AppendLine(
                    $"  Source files: {assembly.SourceFiles.Count}"
                );

                report.AppendLine(
                    $"  Script assembly references: " +
                    assembly.AssemblyReferences.Count
                );

                report.AppendLine(
                    $"  Compiled references: " +
                    assembly.CompiledAssemblyReferences.Count
                );

                report.AppendLine(
                    $"  All reference paths: " +
                    assembly.AllReferencePaths.Count
                );

                report.AppendLine(
                    $"  Defines: {assembly.Defines.Count}"
                );

                report.AppendLine(
                    $"  Output: {assembly.OutputPath}"
                );

                report.AppendLine(
                    $"  Definition: {assembly.AssemblyDefinitionPath}"
                );

                report.AppendLine();
            }

            Debug.Log(report.ToString());
        }
    }
}