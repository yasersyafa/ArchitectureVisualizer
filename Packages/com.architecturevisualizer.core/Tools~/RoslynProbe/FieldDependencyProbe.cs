using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ArchitectureVisualizer.Analysis.RoslynProbe;

internal sealed record FieldDependency(
    string SourceId,
    string? TargetId,
    string ReferenceText,
    string Path,
    int Line,
    int Column)
{
    public bool IsResolved => TargetId != null;
}

internal static class FieldDependencyProbe
{
    public static IEnumerable<FieldDependency> Analyze(CSharpCompilation compilation)
    {
        foreach (var tree in compilation.SyntaxTrees)
        {
            var model = compilation.GetSemanticModel(tree);
            foreach (var field in tree.GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>())
            {
                if (field.Parent is not TypeDeclarationSyntax declaration ||
                    model.GetDeclaredSymbol(declaration) is not INamedTypeSymbol source)
                {
                    continue;
                }

                var reference = field.Declaration.Type;
                if (model.GetTypeInfo(reference).Type is not INamedTypeSymbol target)
                {
                    continue;
                }

                var location = reference.GetLocation().GetLineSpan();
                yield return new FieldDependency(
                    GetTypeId(source),
                    target.TypeKind == TypeKind.Error ? null : GetTypeId(target),
                    reference.ToString(),
                    location.Path,
                    location.StartLinePosition.Line + 1,
                    location.StartLinePosition.Character + 1);
            }
        }
    }

    private static string GetTypeId(INamedTypeSymbol type)
    {
        var definition = type.OriginalDefinition;
        var names = new Stack<string>();
        for (var current = definition; current != null; current = current.ContainingType)
        {
            names.Push(current.MetadataName);
        }

        var namespacePrefix = definition.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : definition.ContainingNamespace.ToDisplayString() + ".";
        return $"{definition.ContainingAssembly.Identity}::{namespacePrefix}{string.Join("+", names)}";
    }
}
