using System;
using System.Collections.Generic;
using System.Linq;
using ArchitectureVisualizer.Core.Enums;
using ArchitectureVisualizer.Core.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace ArchitectureVisualizer.Analyzer
{
    internal static class SemanticAnalyzer
    {
        internal const string Version = "1.1.0";

        public static AnalysisSnapshot Analyze(ScanRequest request)
        {
            var diagnostics = new List<AnalysisDiagnostic>();
            var assemblies = new List<AssemblyRecord>();
            var files = new List<FileRecord>();
            var types = new Dictionary<string, TypeRecord>(StringComparer.Ordinal);
            var boundaryTypes = new Dictionary<string, TypeRecord>(StringComparer.Ordinal);
            var boundaryIdentities = new Dictionary<string, string>(StringComparer.Ordinal);
            var boundaryCatalog = (request.BoundaryAssemblies ?? Array.Empty<AssemblyInput>())
                .ToDictionary(assembly => assembly.Name, StringComparer.Ordinal);
            var relationships = new Dictionary<RelationshipKey, Dictionary<(string, int, int), DependencyEvidence>>();
            using var builder = new CompilationBuilder(request, diagnostics);
            foreach (var item in builder.Build())
            {
                var compilation = item.Compilation;
                var unity = new UnityReferenceClassifier(compilation);
                var assemblyId = compilation.Assembly.Identity.ToString();
                assemblies.Add(new AssemblyRecord(assemblyId, item.Input));
                var sources = item.Input.Sources.Where(source => IsAsset(source.AssetPath))
                    .ToDictionary(source => source.AssetPath, StringComparer.Ordinal);
                var fileTypes = sources.Keys.ToDictionary(path => path, _ => new List<string>(), StringComparer.Ordinal);
                foreach (var tree in compilation.SyntaxTrees)
                {
                    if (!sources.TryGetValue(tree.FilePath, out var source))
                        continue;

                    var model = compilation.GetSemanticModel(tree);
                    foreach (var node in tree.GetRoot().DescendantNodes())
                    {
                        if (IsTypeDeclaration(node) && model.GetDeclaredSymbol(node) is INamedTypeSymbol type)
                        {
                            var id = TypeId(type);
                            fileTypes[source.AssetPath].Add(id);
                            if (!types.ContainsKey(id))
                            {
                                types.Add(id, new TypeRecord(id, assemblyId, MetadataName(type), NamespaceName(type),
                                    ToNodeKind(type.TypeKind), Locations(type)));
                            }
                        }

                        if (TryGetUse(model, node, out var use))
                        {
                            RecordRelationship(model, source, use, relationships, boundaryTypes, boundaryIdentities);
                            foreach (var classified in unity.Classify(model, node, use))
                                RecordRelationship(model, source, classified, relationships, boundaryTypes, boundaryIdentities);
                        }
                    }
                }

                foreach (var source in sources.Values)
                {
                    files.Add(new FileRecord(source, assemblyId,
                        fileTypes[source.AssetPath].Distinct(StringComparer.Ordinal)));
                }

                foreach (var diagnostic in compilation.GetDiagnostics()
                             .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
                {
                    diagnostics.Add(new AnalysisDiagnostic(diagnostic.Id, diagnostic.GetMessage(),
                        item.Input.Name, diagnostic.Location.IsInSource ? LocationOf(diagnostic.Location) : null));
                }
            }

            foreach (var pair in boundaryTypes)
                types.TryAdd(pair.Key, pair.Value);
            var knownIds = assemblies.Select(assembly => assembly.Id).ToHashSet(StringComparer.Ordinal);
            var observedNames = boundaryIdentities.Values.ToHashSet(StringComparer.Ordinal);
            foreach (var pair in boundaryIdentities.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (knownIds.Contains(pair.Key))
                    continue;

                if (!boundaryCatalog.TryGetValue(pair.Value, out var info))
                {
                    info = new AssemblyInput
                    {
                        Name = pair.Value,
                        IsBoundary = true,
                        EditorOnly = pair.Value == "UnityEditor" || pair.Value.StartsWith("UnityEditor.", StringComparison.Ordinal)
                    };
                }
                assemblies.Add(new AssemblyRecord(pair.Key, info));
            }
            foreach (var info in boundaryCatalog.Values.Where(info => !observedNames.Contains(info.Name))
                         .OrderBy(info => info.Name, StringComparer.Ordinal))
                assemblies.Add(new AssemblyRecord(info.Name, info));

            return new AnalysisSnapshot(Version, builder.FinishFingerprint(), request.ContextId,
                files.OrderBy(file => file.Path, StringComparer.Ordinal),
                types.Values.OrderBy(type => type.Id, StringComparer.Ordinal), assemblies,
                relationships.Select(pair => new DependencyRelationship(pair.Key.Source, pair.Key.Target,
                    pair.Key.Unresolved, pair.Key.Kind, pair.Value.Values)), diagnostics);
        }

        private static void RecordRelationship(SemanticModel model, SourceInput source, ReferenceUse use,
            Dictionary<RelationshipKey, Dictionary<(string, int, int), DependencyEvidence>> relationships,
            Dictionary<string, TypeRecord> boundaryTypes, Dictionary<string, string> boundaryIdentities)
        {
            var enclosingType = use.Syntax.Ancestors().FirstOrDefault(IsTypeDeclaration);
            if (enclosingType == null || model.GetDeclaredSymbol(enclosingType) is not INamedTypeSymbol owner)
                return;

            var targetType = use.Symbol as ITypeSymbol ?? use.Symbol?.ContainingType;
            while (targetType is IArrayTypeSymbol array)
                targetType = array.ElementType;

            if (targetType != null && targetType is not INamedTypeSymbol)
                return;

            var target = targetType is INamedTypeSymbol named && named.TypeKind != TypeKind.Error ? named : null;
            var sourceId = TypeId(owner);
            var targetId = target == null ? null : TypeId(target);
            var unresolved = target == null ? use.Syntax.ToString() : null;
            var key = new RelationshipKey(sourceId, targetId, unresolved, use.Kind);
            if (!relationships.TryGetValue(key, out var evidence))
            {
                evidence = new Dictionary<(string, int, int), DependencyEvidence>();
                relationships.Add(key, evidence);
            }

            var span = use.Syntax.Span;
            var site = (source.AssetPath, span.Start, span.Length);
            if (evidence.ContainsKey(site))
                return;

            var targetSymbol = use.Symbol is ITypeSymbol ? target : use.Symbol;
            targetSymbol = targetSymbol?.OriginalDefinition;
            if (target != null && !boundaryTypes.ContainsKey(targetId))
            {
                var declarations = Locations(target.OriginalDefinition);
                if (!declarations.Any(location => IsAsset(location.AssetPath)))
                {
                    var assemblyId = target.ContainingAssembly.Identity.ToString();
                    boundaryIdentities.TryAdd(assemblyId, target.ContainingAssembly.Name);
                    boundaryTypes.Add(targetId, new TypeRecord(targetId, assemblyId, MetadataName(target),
                        NamespaceName(target), ToNodeKind(target.TypeKind), declarations, isBoundary: true));
                }
            }
            var sourceName = model.GetEnclosingSymbol(span.Start)?.ToDisplayString() ?? owner.ToDisplayString();
            evidence.Add(site, new DependencyEvidence(
                string.IsNullOrEmpty(source.AssetGuid) ? source.AssetPath : source.AssetGuid,
                sourceName, targetSymbol?.ToDisplayString() ?? unresolved, LocationOf(use.Syntax.GetLocation()),
                target != null ? Locations(targetSymbol ?? target) : Array.Empty<SourceLocation>()));
        }

        private static bool TryGetUse(SemanticModel model, SyntaxNode node, out ReferenceUse use)
        {
            switch (node)
            {
                case BaseTypeSyntax baseType:
                    var baseSymbol = model.GetTypeInfo(baseType.Type).Type;
                    var baseKind = baseSymbol?.TypeKind == TypeKind.Interface
                        ? DependencyKind.InterfaceImplementation : DependencyKind.Inheritance;
                    use = new ReferenceUse(baseType.Type, baseSymbol, baseKind);
                    return true;
                case VariableDeclarationSyntax variable when variable.Parent is FieldDeclarationSyntax:
                    use = NamedType(model, variable.Type, DependencyKind.FieldType);
                    return true;
                case VariableDeclarationSyntax variable when variable.Parent is EventFieldDeclarationSyntax:
                    use = NamedType(model, variable.Type, DependencyKind.Delegate);
                    return true;
                case EventDeclarationSyntax @event:
                    use = NamedType(model, @event.Type, DependencyKind.Delegate);
                    return true;
                case PropertyDeclarationSyntax property:
                    use = NamedType(model, property.Type, DependencyKind.PropertyType);
                    return true;
                case IndexerDeclarationSyntax indexer:
                    use = NamedType(model, indexer.Type, DependencyKind.PropertyType);
                    return true;
                case MethodDeclarationSyntax method:
                    use = NamedType(model, method.ReturnType, DependencyKind.ReturnType);
                    return true;
                case DelegateDeclarationSyntax @delegate:
                    use = NamedType(model, @delegate.ReturnType, DependencyKind.ReturnType);
                    return true;
                case ParameterSyntax parameter when parameter.Type != null:
                    var parameterKind = parameter.Parent?.Parent is ConstructorDeclarationSyntax
                        ? DependencyKind.ConstructorParameter : DependencyKind.MethodParameter;
                    use = NamedType(model, parameter.Type, parameterKind);
                    return true;
                case TypeSyntax argument when node.Parent is TypeArgumentListSyntax:
                    use = NamedType(model, argument, DependencyKind.GenericArgument);
                    return true;
                case AttributeSyntax attribute:
                    use = new ReferenceUse(attribute.Name, model.GetSymbolInfo(attribute).Symbol,
                        DependencyKind.Attribute);
                    return true;
                case BaseObjectCreationExpressionSyntax creation:
                    var creationSite = creation is ObjectCreationExpressionSyntax explicitCreation
                        ? (SyntaxNode)explicitCreation.Type : creation;
                    var constructor = model.GetSymbolInfo(creation).Symbol;
                    use = new ReferenceUse(creationSite, constructor ?? model.GetTypeInfo(creation).Type,
                        DependencyKind.Instantiation);
                    return true;
                case InvocationExpressionSyntax invocation:
                    use = Invocation(model, invocation);
                    return true;
                case AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.AddAssignmentExpression)
                                                              || assignment.IsKind(SyntaxKind.SubtractAssignmentExpression):
                    if (model.GetSymbolInfo(assignment.Left).Symbol is IEventSymbol eventSymbol)
                    {
                        var eventKind = assignment.IsKind(SyntaxKind.AddAssignmentExpression)
                            ? DependencyKind.EventSubscribe : DependencyKind.EventUnsubscribe;
                        use = new ReferenceUse(assignment.Left, eventSymbol, eventKind);
                        return true;
                    }
                    break;
                case MemberAccessExpressionSyntax access
                    when !(access.Parent is InvocationExpressionSyntax call && call.Expression == access):
                    var member = model.GetSymbolInfo(access).Symbol;
                    if (member?.IsStatic == true && member is IFieldSymbol or IPropertySymbol or IEventSymbol)
                    {
                        use = new ReferenceUse(access, member, DependencyKind.StaticAccess);
                        return true;
                    }
                    break;
                case CastExpressionSyntax cast:
                    use = NamedType(model, cast.Type, DependencyKind.Cast);
                    return true;
                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AsExpression)
                                                    || binary.IsKind(SyntaxKind.IsExpression):
                    use = NamedType(model, (TypeSyntax)binary.Right,
                        binary.IsKind(SyntaxKind.AsExpression) ? DependencyKind.Cast : DependencyKind.TypeCheck);
                    return true;
                case DeclarationPatternSyntax pattern:
                    use = NamedType(model, pattern.Type, DependencyKind.TypeCheck);
                    return true;
                case TypePatternSyntax pattern:
                    use = NamedType(model, pattern.Type, DependencyKind.TypeCheck);
                    return true;
                case TypeOfExpressionSyntax typeOf:
                    use = NamedType(model, typeOf.Type, DependencyKind.TypeOf);
                    return true;
            }

            use = default;
            return false;
        }

        private static ReferenceUse Invocation(SemanticModel model, InvocationExpressionSyntax invocation)
        {
            var operation = model.GetOperation(invocation) as IInvocationOperation;
            var method = model.GetSymbolInfo(invocation).Symbol as IMethodSymbol ?? operation?.TargetMethod;
            var symbol = model.GetSymbolInfo(invocation.Expression).Symbol as IEventSymbol ??
                         (operation?.Instance as IEventReferenceOperation)?.Event;
            if (symbol == null && operation?.Instance is IConditionalAccessInstanceOperation &&
                invocation.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault() is { } conditional)
            {
                symbol = model.GetSymbolInfo(conditional.Expression).Symbol as IEventSymbol;
            }

            if (symbol != null)
                return new ReferenceUse(invocation.Expression, symbol, DependencyKind.EventInvoke);
            if (method?.ReducedFrom != null)
                return new ReferenceUse(invocation.Expression, method.ReducedFrom, DependencyKind.ExtensionInvocation);

            var kind = method?.MethodKind == MethodKind.DelegateInvoke ? DependencyKind.Delegate : DependencyKind.Invocation;
            return new ReferenceUse(invocation.Expression, method, kind);
        }

        private static ReferenceUse NamedType(SemanticModel model, TypeSyntax type, DependencyKind kind) =>
            new(type, model.GetTypeInfo(type).Type, kind);

        private static bool IsTypeDeclaration(SyntaxNode node) =>
            node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax;

        private static bool IsAsset(string path) => path.StartsWith("Assets/", StringComparison.Ordinal);

        private static string NamespaceName(INamedTypeSymbol type) =>
            type.ContainingNamespace.IsGlobalNamespace ? string.Empty : type.ContainingNamespace.ToDisplayString();

        private static string MetadataName(INamedTypeSymbol type)
        {
            var names = new Stack<string>();
            for (var current = type.OriginalDefinition; current != null; current = current.ContainingType)
                names.Push(current.MetadataName);
            var prefix = NamespaceName(type);
            return (prefix.Length == 0 ? string.Empty : prefix + ".") + string.Join("+", names);
        }

        private static string TypeId(INamedTypeSymbol type) =>
            $"{type.ContainingAssembly.Identity}::{MetadataName(type)}";

        private static SourceLocation[] Locations(ISymbol symbol) =>
            symbol.Locations.Where(location => location.IsInSource).Select(LocationOf)
                .OrderBy(location => location.AssetPath, StringComparer.Ordinal).ThenBy(location => location.SpanStart)
                .ToArray();

        private static SourceLocation LocationOf(Location location)
        {
            // Use the physical source position so #line does not redirect AssetDatabase navigation.
            var lineSpan = location.GetLineSpan();
            return new SourceLocation(lineSpan.Path, lineSpan.StartLinePosition.Line + 1,
                lineSpan.StartLinePosition.Character + 1, location.SourceSpan.Start, location.SourceSpan.Length);
        }

        private static NodeKind ToNodeKind(TypeKind kind) => kind switch
        {
            TypeKind.Class => NodeKind.Class,
            TypeKind.Interface => NodeKind.Interface,
            TypeKind.Struct => NodeKind.Struct,
            TypeKind.Enum => NodeKind.Enum,
            TypeKind.Delegate => NodeKind.Delegate,
            _ => NodeKind.Unknown
        };

        private readonly record struct RelationshipKey(string Source, string Target, string Unresolved, DependencyKind Kind);
    }

    internal readonly record struct ReferenceUse(SyntaxNode Syntax, ISymbol Symbol, DependencyKind Kind);
}
