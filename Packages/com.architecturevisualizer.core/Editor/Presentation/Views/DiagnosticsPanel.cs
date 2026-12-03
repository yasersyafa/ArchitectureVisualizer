using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Diagnostics.Rules;
using ArchitectureVisualizer.Diagnostics.Services;
using ArchitectureVisualizer.Infrastructure.Settings;
using UnityEngine.UIElements;

namespace ArchitectureVisualizer.Editor.Views
{
    internal sealed class DiagnosticsPanel : ScrollView
    {
        private readonly VisualElement _report = new();
        private readonly EnumField _scope;
        private readonly IntegerField _threshold;
        private readonly Action<SourceLocation> _open;

        public DiagnosticsScope Scope => (DiagnosticsScope)_scope.value;
        public int Threshold => _threshold.value;

        public DiagnosticsPanel(Action changed, Action reloadRules, Action<SourceLocation> open)
        {
            name = "av-diagnostics";
            AddToClassList("av-inspector");
            _open = open;
            var title = new Label("Diagnostics");
            title.AddToClassList("av-inspector-title");
            Add(title);
            _scope = new EnumField("Scope", DiagnosticsScope.VisibleGraph) { name = "av-diagnostic-scope" };
            _scope.RegisterValueChangedCallback(_ => changed());
            Add(_scope);
            _threshold = new IntegerField("High coupling", 0) { name = "av-coupling-threshold", isDelayed = true,
                tooltip = "Flag a node when Ca or Ce reaches this value. Enter zero to disable." };
            _threshold.RegisterValueChangedCallback(evt =>
            {
                _threshold.SetValueWithoutNotify(Math.Max(0, evt.newValue));
                changed();
            });
            Add(_threshold);
            Add(new Button(reloadRules) { name = "av-reload-rules", text = "Reload rules" });
            Add(_report);
        }

        public void Show(AnalysisSnapshot snapshot, DiagnosticsReport report, ProjectRuleSettings settings,
            IReadOnlyList<RuleViolation> violations)
        {
            _report.Clear();
            if (snapshot == null)
            {
                Text(_report, "Scan Assets to evaluate diagnostics.");
                return;
            }

            var scope = report.Scope == DiagnosticsScope.WholeSnapshot
                ? "Whole snapshot · Class · project types under Assets"
                : $"Visible graph · {report.View}";
            var scopeLabel = Text(_report, scope);
            scopeLabel.name = "av-diagnostic-scope-label";
            Text(_report, snapshot.ContextId);
            if (snapshot.IsPartial)
                Text(_report, "Partial scan · findings use the confirmed evidence available.");

            ShowCycles(report.Cycles);
            ShowMetrics(report);
            ShowRules(settings, violations);
            if (report.CrossAssembly.Count > 0)
            {
                var crossAssembly = Section($"Observed cross-assembly use ({report.CrossAssembly.Count})");
                foreach (var usage in report.CrossAssembly)
                    Text(crossAssembly, $"{usage.Source} → {usage.Target} · {usage.Relationships} relationships · " +
                        $"{usage.Occurrences} occurrences");
            }
            if (report.Unresolved.Count > 0)
            {
                var unresolved = Section($"Unresolved references ({report.Unresolved.Count})");
                foreach (var item in report.Unresolved)
                {
                    Text(unresolved, item.TargetSymbol);
                    unresolved.Add(new SourceLocationButton(item.Source, _open));
                }
            }
        }

        private void ShowCycles(IReadOnlyList<CycleFinding> cycles)
        {
            var group = Section($"Cycles ({cycles.Count})", "av-diagnostic-cycles");
            foreach (var cycle in cycles)
            {
                var label = cycle.Level switch
                {
                    CycleLevel.SourceTypes => "Source type cycle",
                    CycleLevel.Projected => $"{cycle.View} cycle · source types involved",
                    CycleLevel.AggregateOnly => $"{cycle.View} aggregate-only cycle",
                    _ => "Assembly declaration cycle"
                };
                var details = new Foldout { text = label };
                Text(details, string.Join(" · ", cycle.Members.Select(node => node.Label)));
                foreach (var location in cycle.Locations)
                    details.Add(new SourceLocationButton(location, _open));
                group.Add(details);
            }
        }

        private void ShowMetrics(DiagnosticsReport report)
        {
            var group = Section($"Coupling ({report.Metrics.Count} nodes)", "av-diagnostic-coupling");
            Text(group, "Ca incoming · Ce outgoing · I = Ce / (Ca + Ce)");
            var nodes = report.Graph.Nodes.OrderBy(node => node.Label, StringComparer.Ordinal).ToList();
            var list = new ListView
            {
                name = "av-diagnostic-metrics",
                itemsSource = nodes,
                selectionType = SelectionType.None,
                fixedItemHeight = 22,
                makeItem = () => new Label(),
                bindItem = (element, index) =>
                {
                    var node = nodes[index];
                    var metrics = report.Metrics[node.Id];
                    var instability = metrics.Instability?.ToString("0.###", CultureInfo.InvariantCulture) ?? "N/A";
                    var label = (Label)element;
                    label.text = $"{node.Label} · Ca {metrics.Ca} · Ce {metrics.Ce} · I {instability}";
                    label.tooltip = node.Detail;
                }
            };
            list.style.height = Math.Min(nodes.Count, 8) * 22;
            group.Add(list);

            var high = Section($"High coupling ({report.HighCoupling.Count})", "av-diagnostic-high");
            foreach (var node in report.HighCoupling)
            {
                var metrics = report.Metrics[node.Id];
                Text(high, $"{node.Label} · Ca {metrics.Ca} · Ce {metrics.Ce}");
            }
            var isolated = Section($"Potentially isolated ({report.Isolated.Count})", "av-diagnostic-isolated");
            foreach (var node in report.Isolated)
                Text(isolated, node.Label);
        }

        private void ShowRules(ProjectRuleSettings settings, IReadOnlyList<RuleViolation> violations)
        {
            var group = Section($"Rule violations ({violations.Count})", "av-diagnostic-violations");
            Text(group, $"{settings.Rules.Count} enabled · ProjectSettings/{ProjectRuleSettings.FileName}");
            foreach (var error in settings.Errors)
                Text(group, error);
            foreach (var finding in violations.GroupBy(item => item.Rule.Id))
            {
                var details = new Foldout { text = $"{finding.Key} ({finding.Count()})" };
                foreach (var item in finding)
                {
                    Text(details, $"{item.Source.MetadataName} → {item.Target.MetadataName} · {item.Kind}");
                    details.Add(new SourceLocationButton(item.Evidence.Source, _open));
                }
                group.Add(details);
            }
        }

        private Foldout Section(string title, string name = null)
        {
            var foldout = new Foldout { text = title, name = name ?? string.Empty, value = false };
            _report.Add(foldout);
            return foldout;
        }

        private static Label Text(VisualElement parent, string value)
        {
            var label = new Label(value);
            label.AddToClassList("av-detail");
            parent.Add(label);
            return label;
        }
    }
}
