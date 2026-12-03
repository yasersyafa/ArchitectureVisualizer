using System;
using System.Collections.Generic;
using System.Linq;
using ArchitectureVisualizer.Core.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace ArchitectureVisualizer.Analyzer
{
    internal sealed class UnityReferenceClassifier
    {
        private static readonly HashSet<string> ComponentLookups = new(StringComparer.Ordinal)
        {
            "GetComponent", "GetComponents", "GetComponentInChildren", "GetComponentsInChildren",
            "GetComponentInParent", "GetComponentsInParent", "TryGetComponent"
        };

        private static readonly HashSet<string> ObjectLookups = new(StringComparer.Ordinal)
        {
            "FindObjectOfType", "FindObjectsOfType", "FindFirstObjectByType", "FindAnyObjectByType", "FindObjectsByType"
        };

        private readonly HashSet<IAssemblySymbol> _engineAssemblies;
        private readonly INamedTypeSymbol _component;
        private readonly INamedTypeSymbol _gameObject;
        private readonly INamedTypeSymbol _object;
        private readonly INamedTypeSymbol _resources;
        private readonly INamedTypeSymbol _serializeField;
        private readonly INamedTypeSymbol _requireComponent;
        private readonly INamedTypeSymbol _monoBehaviour;
        private readonly INamedTypeSymbol _scriptableObject;
        private readonly INamedTypeSymbol _unityEventBase;
        private readonly INamedTypeSymbol _list;

        public UnityReferenceClassifier(CSharpCompilation compilation)
        {
            _engineAssemblies = compilation.References.OfType<PortableExecutableReference>()
                .Select(compilation.GetAssemblyOrModuleSymbol).OfType<IAssemblySymbol>()
                .Where(assembly => assembly.Name is "UnityEngine.CoreModule" or "UnityEngine" or "UnityEngine.UnityEventModule")
                .ToHashSet<IAssemblySymbol>(SymbolEqualityComparer.Default);
            _component = EngineType("UnityEngine.Component");
            _gameObject = EngineType("UnityEngine.GameObject");
            _object = EngineType("UnityEngine.Object");
            _resources = EngineType("UnityEngine.Resources");
            _serializeField = EngineType("UnityEngine.SerializeField");
            _requireComponent = EngineType("UnityEngine.RequireComponent");
            _monoBehaviour = EngineType("UnityEngine.MonoBehaviour");
            _scriptableObject = EngineType("UnityEngine.ScriptableObject");
            _unityEventBase = EngineType("UnityEngine.Events.UnityEventBase");
            _list = compilation.GetTypeByMetadataName("System.Collections.Generic.List`1");
        }

        public IEnumerable<ReferenceUse> Classify(SemanticModel model, SyntaxNode node, ReferenceUse ordinaryUse)
        {
            if (_engineAssemblies.Count == 0)
                yield break;

            switch (node)
            {
                case InvocationExpressionSyntax invocation when ordinaryUse.Symbol is IMethodSymbol method:
                    if (TryClassifyInvocation(model, invocation, method, out var call))
                        yield return call;
                    break;
                case AttributeSyntax attribute when ordinaryUse.Symbol is IMethodSymbol constructor:
                    foreach (var classified in ClassifyAttribute(model, attribute, constructor.ContainingType))
                        yield return classified;
                    break;
                case BaseTypeSyntax when ordinaryUse.Symbol is INamedTypeSymbol baseType:
                    if (DerivesFrom(baseType, _monoBehaviour))
                        yield return ordinaryUse with { Kind = DependencyKind.UnityMonoBehaviour };
                    else if (DerivesFrom(baseType, _scriptableObject))
                        yield return ordinaryUse with { Kind = DependencyKind.UnityScriptableObject };
                    break;
                default:
                    if ((ordinaryUse.Kind == DependencyKind.FieldType || ordinaryUse.Kind == DependencyKind.PropertyType) &&
                        DeclaredElement(ordinaryUse.Symbol as ITypeSymbol) is INamedTypeSymbol eventType &&
                        DerivesFrom(eventType, _unityEventBase))
                    {
                        yield return ordinaryUse with { Symbol = eventType, Kind = DependencyKind.UnityEventReference };
                    }
                    break;
            }
        }

        private bool TryClassifyInvocation(SemanticModel model, InvocationExpressionSyntax invocation, IMethodSymbol method,
            out ReferenceUse use)
        {
            use = default;
            var owner = method.ContainingType;
            if (owner == null || !_engineAssemblies.Contains(owner.ContainingAssembly))
                return false;

            DependencyKind kind;
            if ((IsType(owner, _component) || IsType(owner, _gameObject)) && ComponentLookups.Contains(method.Name))
                kind = DependencyKind.UnityComponentLookup;
            else if ((IsType(owner, _object) && ObjectLookups.Contains(method.Name)) ||
                (IsType(owner, _resources) && method.Name == "FindObjectsOfTypeAll"))
                kind = DependencyKind.UnityObjectLookup;
            else if (IsType(owner, _scriptableObject) && method.Name == "CreateInstance")
                kind = DependencyKind.UnityScriptableObject;
            else if (DerivesFrom(owner, _unityEventBase))
                return TryClassifyEventCall(model, invocation, method, out use);
            else
                return false;

            if (method.TypeArguments.FirstOrDefault() is INamedTypeSymbol generic && IsUsable(generic))
            {
                use = new ReferenceUse(invocation.Expression, generic, kind);
                return true;
            }

            if (model.GetOperation(invocation) is IInvocationOperation operation)
            {
                foreach (var argument in operation.Arguments)
                {
                    if (Unwrap(argument.Value) is ITypeOfOperation typeOf && IsUsable(typeOf.TypeOperand))
                    {
                        use = new ReferenceUse(typeOf.Syntax, typeOf.TypeOperand, kind);
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TryClassifyEventCall(SemanticModel model, InvocationExpressionSyntax invocation,
            IMethodSymbol method, out ReferenceUse use)
        {
            use = default;
            if (method.Name == "Invoke")
            {
                use = new ReferenceUse(invocation.Expression, method, DependencyKind.UnityEventReference);
                return true;
            }

            if ((method.Name == "AddListener" || method.Name == "RemoveListener") &&
                model.GetOperation(invocation) is IInvocationOperation operation)
            {
                var argument = operation.Arguments.FirstOrDefault();
                var value = Unwrap(argument?.Value);
                if (value is IDelegateCreationOperation creation)
                    value = Unwrap(creation.Target);
                if (value is IMethodReferenceOperation reference)
                {
                    use = new ReferenceUse(reference.Syntax, reference.Method, DependencyKind.UnityEventReference);
                    return true;
                }
            }

            return false;
        }

        private IEnumerable<ReferenceUse> ClassifyAttribute(SemanticModel model, AttributeSyntax attribute, INamedTypeSymbol owner)
        {
            if (IsType(owner, _requireComponent) && attribute.ArgumentList != null)
            {
                foreach (var argument in attribute.ArgumentList.Arguments)
                {
                    if (Unwrap(model.GetOperation(argument.Expression)) is ITypeOfOperation typeOf && IsUsable(typeOf.TypeOperand))
                        yield return new ReferenceUse(typeOf.Syntax, typeOf.TypeOperand, DependencyKind.RequireComponent);
                }
            }
            else if (IsType(owner, _serializeField) && attribute.Parent is AttributeListSyntax attributes)
            {
                var type = attributes.Parent switch
                {
                    FieldDeclarationSyntax field => field.Declaration.Type,
                    PropertyDeclarationSyntax property when attributes.Target?.Identifier.ValueText == "field" => property.Type,
                    _ => null
                };
                if (type == null)
                    yield break;
                var target = DeclaredElement(model.GetTypeInfo(type).Type);
                if (IsUsable(target))
                    yield return new ReferenceUse(type, target, DependencyKind.SerializedType);
            }
        }

        private ITypeSymbol DeclaredElement(ITypeSymbol type)
        {
            if (type is IArrayTypeSymbol array)
                return array.ElementType;
            if (type is INamedTypeSymbol named && IsType(named, _list) && named.TypeArguments.Length == 1)
                return named.TypeArguments[0];
            return type;
        }

        private INamedTypeSymbol EngineType(string name) =>
            _engineAssemblies.Select(assembly => assembly.GetTypeByMetadataName(name)).FirstOrDefault(type => type != null);

        private static bool DerivesFrom(INamedTypeSymbol type, INamedTypeSymbol expected)
        {
            if (expected == null)
                return false;
            for (var current = type; current != null && current.TypeKind != TypeKind.Error; current = current.BaseType)
                if (IsType(current, expected))
                    return true;
            return false;
        }

        private static bool IsType(INamedTypeSymbol type, INamedTypeSymbol expected) =>
            type != null && expected != null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, expected.OriginalDefinition);

        private static bool IsUsable(ITypeSymbol type) => type is INamedTypeSymbol named && named.TypeKind != TypeKind.Error;

        private static IOperation Unwrap(IOperation value)
        {
            while (value is IConversionOperation conversion)
                value = conversion.Operand;
            return value;
        }
    }
}
