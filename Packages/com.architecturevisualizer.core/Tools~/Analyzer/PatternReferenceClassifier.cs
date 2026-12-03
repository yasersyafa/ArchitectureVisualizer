using System;
using System.Collections.Generic;
using System.Linq;
using ArchitectureVisualizer.Core.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace ArchitectureVisualizer.Analyzer
{
    internal sealed class PatternReferenceClassifier
    {
        private readonly HashSet<string> _lookups;
        private readonly HashSet<string> _registrations;
        private readonly HashSet<string> _publishers;
        private readonly HashSet<string> _subscribers;
        private readonly HashSet<string> _transitions;
        private readonly bool _singletonAnalysis;

        public PatternReferenceClassifier(PatternSettings settings)
        {
            _lookups = new HashSet<string>(settings.ServiceLookups, StringComparer.Ordinal);
            _registrations = new HashSet<string>(settings.ServiceRegistrations, StringComparer.Ordinal);
            _publishers = new HashSet<string>(settings.EventPublishers, StringComparer.Ordinal);
            _subscribers = new HashSet<string>(settings.EventSubscribers, StringComparer.Ordinal);
            _transitions = new HashSet<string>(settings.StateTransitions, StringComparer.Ordinal);
            _singletonAnalysis = settings.SingletonAnalysis;
        }

        public IEnumerable<ReferenceUse> Classify(SemanticModel model, SyntaxNode node, ReferenceUse ordinary)
        {
            if (_singletonAnalysis && ordinary.Kind is DependencyKind.StaticAccess or DependencyKind.Invocation &&
                SingletonOwner(ordinary.Symbol) is { } singleton)
            {
                yield return new ReferenceUse(ordinary.Syntax, ordinary.Symbol, DependencyKind.SingletonAccess);
                yield return new ReferenceUse(ordinary.Syntax, singleton, DependencyKind.InferredSingletonRole, singleton);
            }

            if ((_lookups.Count == 0 && _registrations.Count == 0 && _publishers.Count == 0 && _subscribers.Count == 0 &&
                    _transitions.Count == 0) ||
                node is not InvocationExpressionSyntax invocation ||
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
            if (_publishers.Contains(id))
                yield return new ReferenceUse(invocation, SelectedType(model, invocation, method), DependencyKind.EventBusPublish);
            if (_subscribers.Contains(id))
                yield return new ReferenceUse(invocation, SelectedType(model, invocation, method), DependencyKind.EventBusSubscribe);
            if (_transitions.Contains(id))
            {
                foreach (var contract in StateContracts(method))
                    yield return new ReferenceUse(invocation, contract, DependencyKind.StateContract);
                var state = SelectedType(model, invocation, method) ?? ConcreteArgument(FirstArgument(model, invocation));
                yield return new ReferenceUse(invocation, IsConcreteState(state) ? state : null, DependencyKind.StateTransition);
            }
        }

        private static INamedTypeSymbol SelectedType(SemanticModel model, InvocationExpressionSyntax invocation,
            IMethodSymbol method)
        {
            if (method.TypeArguments.Length == 1)
                return NamedTarget(method.TypeArguments[0]);
            if (method.TypeArguments.Length == 0 && FirstArgument(model, invocation) is ITypeOfOperation typeOf)
                return NamedTarget(typeOf.TypeOperand);
            return null;
        }

        private static IOperation FirstArgument(SemanticModel model, InvocationExpressionSyntax invocation) =>
            (model.GetOperation(invocation) as IInvocationOperation)?.Arguments
                .FirstOrDefault(argument => argument.Parameter?.Ordinal == 0)?.Value;

        private static INamedTypeSymbol ConcreteArgument(IOperation value)
        {
            while (value is IConversionOperation conversion && conversion.IsImplicit)
                value = conversion.Operand;
            var type = NamedTarget(value?.Type);
            return value is IObjectCreationOperation || type is { IsSealed: true } && value?.ConstantValue.HasValue == false
                ? type : null;
        }

        private static IEnumerable<INamedTypeSymbol> StateContracts(IMethodSymbol method)
        {
            if (method.TypeParameters.Length == 1)
                return method.TypeParameters[0].ConstraintTypes.OfType<INamedTypeSymbol>().Where(IsStateContract);
            return method.Parameters.FirstOrDefault()?.Type is INamedTypeSymbol type && IsStateContract(type)
                ? new[] { type } : Array.Empty<INamedTypeSymbol>();
        }

        private static bool IsStateContract(INamedTypeSymbol type) => type.TypeKind == TypeKind.Interface || type.IsAbstract;

        private static bool IsConcreteState(INamedTypeSymbol type) => type != null && !type.IsAbstract &&
            type.TypeKind is TypeKind.Class or TypeKind.Struct;

        private static INamedTypeSymbol SingletonOwner(ISymbol member)
        {
            if (member is not { IsStatic: true, ContainingType: { TypeKind: TypeKind.Class, IsAbstract: false } owner })
                return null;

            var type = member switch
            {
                IPropertySymbol property when property.GetMethod != null => property.Type,
                IFieldSymbol field => field.Type,
                IMethodSymbol { MethodKind: MethodKind.Ordinary, Parameters.Length: 0 } method => method.ReturnType,
                _ => null
            };
            return type is INamedTypeSymbol named && SymbolEqualityComparer.Default.Equals(owner, named) &&
                owner.InstanceConstructors.All(constructor => constructor.DeclaredAccessibility == Accessibility.Private) &&
                !member.DeclaringSyntaxReferences.Any(reference => ReturnsFreshInstance(reference.GetSyntax()))
                ? owner : null;
        }

        private static bool ReturnsFreshInstance(SyntaxNode syntax) => syntax switch
        {
            MethodDeclarationSyntax method => Allocates(method.ExpressionBody?.Expression, method.Body),
            PropertyDeclarationSyntax property => Allocates(property.ExpressionBody?.Expression, null) ||
                property.AccessorList?.Accessors.Any(accessor => accessor.Keyword.ValueText == "get" &&
                    Allocates(accessor.ExpressionBody?.Expression, accessor.Body)) == true,
            _ => false
        };

        private static bool Allocates(ExpressionSyntax expression, BlockSyntax body) =>
            expression is BaseObjectCreationExpressionSyntax || body is { Statements.Count: 1 } &&
                body.Statements[0] is ReturnStatementSyntax { Expression: BaseObjectCreationExpressionSyntax };

        private static INamedTypeSymbol NamedTarget(ITypeSymbol type) =>
            type is INamedTypeSymbol named && type.TypeKind != TypeKind.Error ? named : null;
    }
}
