using System;
using System.Collections.Generic;
using ArchitectureVisualizer.Core.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ArchitectureVisualizer.Analyzer
{
    internal sealed class PatternReferenceClassifier
    {
        private readonly HashSet<string> _lookups;
        private readonly HashSet<string> _registrations;

        public PatternReferenceClassifier(PatternSettings settings)
        {
            _lookups = new HashSet<string>(settings.ServiceLookups, StringComparer.Ordinal);
            _registrations = new HashSet<string>(settings.ServiceRegistrations, StringComparer.Ordinal);
        }

        public IEnumerable<ReferenceUse> Classify(SemanticModel model, SyntaxNode node)
        {
            if ((_lookups.Count == 0 && _registrations.Count == 0) || node is not InvocationExpressionSyntax invocation ||
                model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
                yield break;

            var id = (method.ReducedFrom ?? method).OriginalDefinition.GetDocumentationCommentId();
            if (_lookups.Contains(id))
            {
                var contract = method.TypeArguments.Length == 1 ? NamedTarget(method.TypeArguments[0]) : null;
                yield return new ReferenceUse(invocation, contract, DependencyKind.ServiceLookup);
            }
            if (_registrations.Contains(id))
            {
                var contract = method.TypeArguments.Length == 2 ? NamedTarget(method.TypeArguments[0]) : null;
                var implementation = method.TypeArguments.Length == 2 ? NamedTarget(method.TypeArguments[1]) : null;
                if (implementation is { IsAbstract: true } || implementation?.TypeKind == TypeKind.Interface)
                    implementation = null;
                yield return new ReferenceUse(invocation, implementation, DependencyKind.ServiceRegistration);
                if (contract != null && implementation != null && !SymbolEqualityComparer.Default.Equals(contract, implementation) &&
                    model.Compilation.ClassifyCommonConversion(implementation, contract).IsImplicit)
                    yield return new ReferenceUse(invocation, implementation, DependencyKind.InferredServiceBinding, contract);
            }
        }

        private static INamedTypeSymbol NamedTarget(ITypeSymbol type) =>
            type is INamedTypeSymbol named && type.TypeKind != TypeKind.Error ? named : null;
    }
}
