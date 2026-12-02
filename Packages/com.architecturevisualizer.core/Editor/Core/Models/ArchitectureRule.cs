using ArchitectureVisualizer.Core.Graph;

namespace ArchitectureVisualizer.Core.Models
{
    public enum RuleEffect { Deny, Allow }

    public sealed class RuleSelector
    {
        public string Path { get; }
        public string Namespace { get; }
        public string Assembly { get; }
        public AssemblyVisibility Visibility { get; }
        public bool IsSpecified => Path != null || Namespace != null || Assembly != null || Visibility != AssemblyVisibility.All;

        public RuleSelector(string path = null, string namespacePrefix = null, string assembly = null,
            AssemblyVisibility visibility = AssemblyVisibility.All)
        {
            Path = NonEmpty(path?.Trim().Replace('\\', '/').Trim('/'));
            Namespace = NonEmpty(namespacePrefix?.Trim().Trim('.'));
            Assembly = NonEmpty(assembly?.Trim());
            Visibility = visibility;
        }

        private static string NonEmpty(string value) => string.IsNullOrEmpty(value) ? null : value;
    }

    public sealed class ArchitectureRule
    {
        public string Id { get; }
        public bool Enabled { get; }
        public RuleEffect Effect { get; }
        public RuleSelector Source { get; }
        public RuleSelector Target { get; }
        public bool IsConfigured => !string.IsNullOrWhiteSpace(Id) && Source?.IsSpecified == true && Target?.IsSpecified == true;

        public ArchitectureRule(string id, bool enabled, RuleEffect effect, RuleSelector source, RuleSelector target)
        {
            Id = id;
            Enabled = enabled;
            Effect = effect;
            Source = source;
            Target = target;
        }
    }
}
