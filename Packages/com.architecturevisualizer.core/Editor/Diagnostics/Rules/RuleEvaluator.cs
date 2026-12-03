using System;
using System.Collections.Generic;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Diagnostics.Services;

namespace ArchitectureVisualizer.Diagnostics.Rules
{
    public sealed class RuleViolation
    {
        public ArchitectureRule Rule { get; }
        public TypeRecord Source { get; }
        public TypeRecord Target { get; }
        public DependencyKind Kind { get; }
        public DependencyEvidence Evidence { get; }

        internal RuleViolation(ArchitectureRule rule, TypeRecord source, TypeRecord target, DependencyKind kind,
            DependencyEvidence evidence)
        {
            Rule = rule;
            Source = source;
            Target = target;
            Kind = kind;
            Evidence = evidence;
        }
    }

    public static class RuleEvaluator
    {
        public static IReadOnlyList<RuleViolation> Evaluate(AnalysisSnapshot snapshot, DiagnosticsReport report,
            IEnumerable<ArchitectureRule> configuredRules)
        {
            var rules = configuredRules.Where(rule => rule.Enabled && rule.IsConfigured).ToArray();
            if (!rules.Any(rule => rule.Effect == RuleEffect.Deny))
                return Array.Empty<RuleViolation>();

            var types = snapshot.Types.ToDictionary(type => type.Id, StringComparer.Ordinal);
            var assemblies = snapshot.Assemblies.ToDictionary(assembly => assembly.Id, StringComparer.Ordinal);
            var confirmed = report.Scope == DiagnosticsScope.WholeSnapshot
                ? snapshot.Relationships.Where(relationship => relationship.IsConfirmed)
                    .SelectMany(relationship => relationship.Evidence.Select(site => (Relationship: relationship, Site: site)))
                : report.ObservedEvidence.Select(item => (item.Relationship, Site: item.Occurrence));
            var results = new List<RuleViolation>();
            foreach (var (relationship, site) in confirmed)
            {
                if (!types.TryGetValue(relationship.SourceTypeId, out var source) ||
                    !types.TryGetValue(relationship.TargetTypeId, out var target))
                    continue;

                assemblies.TryGetValue(source.AssemblyId, out var sourceAssembly);
                assemblies.TryGetValue(target.AssemblyId, out var targetAssembly);
                var applicable = rules.Where(rule => Matches(rule.Source, source, sourceAssembly, site.Source.AssetPath)).ToArray();
                if (!applicable.Any(rule => rule.Effect == RuleEffect.Deny))
                    continue;

                var locations = site.Targets.Count > 0 ? site.Targets : target.Declarations;
                var targetPaths = locations.Select(location => location.AssetPath).Distinct(StringComparer.Ordinal)
                    .DefaultIfEmpty(null);
                var denied = new HashSet<ArchitectureRule>(applicable.Where(rule => rule.Effect == RuleEffect.Deny));
                foreach (var path in targetPaths)
                {
                    if (applicable.Any(rule => rule.Effect == RuleEffect.Allow && Matches(rule.Target, target, targetAssembly, path)))
                    {
                        denied.Clear();
                        break;
                    }

                    denied.RemoveWhere(rule => !Matches(rule.Target, target, targetAssembly, path));
                    if (denied.Count == 0)
                        break;
                }

                foreach (var rule in denied.OrderBy(rule => rule.Id, StringComparer.Ordinal))
                    results.Add(new RuleViolation(rule, source, target, relationship.Kind, site));
            }

            return results.AsReadOnly();
        }

        private static bool Matches(RuleSelector selector, TypeRecord type, AssemblyRecord assembly, string path) =>
            (selector.Path == null || IsWithin(path, selector.Path, '/')) &&
            (selector.Namespace == null || IsWithin(type.Namespace, selector.Namespace, '.')) &&
            (selector.Assembly == null || selector.Assembly == assembly?.Name) &&
            (selector.Visibility == AssemblyVisibility.All || assembly != null &&
                assembly.EditorOnly == (selector.Visibility == AssemblyVisibility.Editor));

        private static bool IsWithin(string value, string prefix, char separator) =>
            value == prefix || (value != null && prefix.Length > 0 && value.StartsWith(prefix + separator, StringComparison.Ordinal));
    }
}
