using System;
using System.Collections.Generic;
using System.IO;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using UnityEngine;

namespace ArchitectureVisualizer.Infrastructure.Settings
{
    public sealed class ProjectRuleSettings
    {
        public const string FileName = "ArchitectureVisualizerRules.json";

        public IReadOnlyList<ArchitectureRule> Rules { get; }
        public IReadOnlyList<string> Errors { get; }

        private ProjectRuleSettings(List<ArchitectureRule> rules, List<string> errors)
        {
            Rules = rules.AsReadOnly();
            Errors = errors.AsReadOnly();
        }

        public static ProjectRuleSettings Load(string projectRoot)
        {
            var path = Path.Combine(projectRoot, "ProjectSettings", FileName);
            var rules = new List<ArchitectureRule>();
            var errors = new List<string>();
            var result = new ProjectRuleSettings(rules, errors);
            if (!File.Exists(path))
                return result;

            try
            {
                var document = JsonUtility.FromJson<RuleDocument>(File.ReadAllText(path));
                if (document == null)
                {
                    errors.Add("Rule settings could not be read as a JSON object.");
                    return result;
                }

                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in document.rules ?? Array.Empty<RuleEntry>())
                {
                    if (item == null || !item.enabled)
                        continue;

                    if (!TryReadSelector(item.source, out var source) || !TryReadSelector(item.target, out var target) ||
                        !TryReadEffect(item.effect, out var effect))
                    {
                        errors.Add($"Rule {item.id ?? "(missing id)"} requires valid source, target, and effect fields.");
                        continue;
                    }

                    var rule = new ArchitectureRule(item.id?.Trim(), true, effect, source, target);
                    if (!rule.IsConfigured || !ids.Add(rule.Id))
                    {
                        errors.Add($"Rule {item.id ?? "(missing id)"} requires a unique id and explicit selectors.");
                        continue;
                    }

                    rules.Add(rule);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                errors.Add($"Unable to load {FileName}. {exception.Message}");
            }

            return result;
        }

        private static bool TryReadSelector(SelectorEntry item, out RuleSelector result)
        {
            result = null;
            if (item == null)
                return false;
            var visibility = item.platform?.Trim().ToLowerInvariant() switch
            {
                null or "" or "all" => AssemblyVisibility.All,
                "editor" => AssemblyVisibility.Editor,
                "runtime" => AssemblyVisibility.Runtime,
                _ => (AssemblyVisibility?)null
            };
            if (!visibility.HasValue)
                return false;
            result = new RuleSelector(item.path, item.namespacePrefix, item.assembly, visibility.Value);
            return true;
        }

        private static bool TryReadEffect(string value, out RuleEffect effect)
        {
            effect = RuleEffect.Deny;
            var name = value?.Trim();
            if (string.Equals(name, "allow", StringComparison.OrdinalIgnoreCase))
            {
                effect = RuleEffect.Allow;
                return true;
            }
            return string.Equals(name, "deny", StringComparison.OrdinalIgnoreCase);
        }

        [Serializable]
        private sealed class RuleDocument
        {
            public RuleEntry[] rules = null;
        }

        [Serializable]
        private sealed class RuleEntry
        {
            public string id = null;
            public bool enabled = false;
            public string effect = null;
            public SelectorEntry source = null;
            public SelectorEntry target = null;
        }

        [Serializable]
        private sealed class SelectorEntry
        {
            public string path = null;
            public string namespacePrefix = null;
            public string assembly = null;
            public string platform = null;
        }
    }
}
