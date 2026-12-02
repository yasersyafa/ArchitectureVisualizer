using System;
using System.Collections.Generic;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using UnityEngine.UIElements;

namespace ArchitectureVisualizer.Editor.Views
{
    internal sealed class GraphQueryPanel : VisualElement
    {
        private readonly GraphQuery _query;
        private readonly TextField _folder;
        private readonly TextField _namespace;
        private readonly IntegerField _groupDepth;
        private readonly Button _allNamespaces;
        private readonly Button _back;
        private readonly Button _clearFocus;
        private readonly ListView _hierarchy;
        private List<GraphNode> _nodes = new();

        public GraphQueryPanel(GraphQuery query, Action changed, Action back, Action<GraphNode> select)
        {
            _query = query;
            AddToClassList("av-query-panel");
            _back = new Button(back) { name = "av-back", text = "Back" };
            Add(_back);

            var controls = new ScrollView { name = "av-query-controls" };
            controls.AddToClassList("av-query-controls");
            _folder = Text("Folder root", "av-folder-root", query.FolderRoot, value => query.FolderRoot = value);
            _namespace = Text("Namespace root", "av-namespace-root", query.NamespaceRoot,
                value => query.NamespaceRoot = string.IsNullOrWhiteSpace(value) ? null : value.Trim().Trim('.'));
            _allNamespaces = new Button(() => { query.NamespaceRoot = null; changed(); }) { text = "All namespaces" };
            _groupDepth = Number("Group depth", "av-group-depth", query.GroupDepth, value => query.GroupDepth = value);
            controls.Add(_folder);
            controls.Add(_namespace);
            controls.Add(_allNamespaces);
            controls.Add(_groupDepth);

            var filters = new Foldout { text = "Filters", value = true };
            filters.Add(EnumControl("Assemblies", "av-assembly-filter", query.AssemblyVisibility,
                value => query.AssemblyVisibility = value));
            filters.Add(EnumControl("Confidence", "av-confidence", query.Confidence, value => query.Confidence = value));
            var kinds = new List<string> { "All" };
            kinds.AddRange(Enum.GetNames(typeof(DependencyKind)));
            var kind = new DropdownField("Dependency kind", kinds, query.Kind.HasValue ? kinds.IndexOf(query.Kind.ToString()) : 0)
                { name = "av-kind" };
            kind.RegisterValueChangedCallback(evt =>
            {
                query.Kind = Enum.TryParse<DependencyKind>(evt.newValue, out var parsed) ? parsed : (DependencyKind?)null;
                changed();
            });
            filters.Add(kind);
            var exclusions = Text("Exclude paths", "av-exclude", string.Join(";", query.ExcludedPaths),
                value => query.ExcludedPaths = value.Split(';').Select(path => path.Trim())
                    .Where(path => path.Length > 0).ToArray());
            exclusions.tooltip = "Enter project paths separated by semicolons.";
            filters.Add(exclusions);
            filters.Add(Check("Show boundary dependencies", "av-boundary", query.ShowBoundary, value => query.ShowBoundary = value));
            filters.Add(Check("Show internal arrows", "av-internal", query.ShowInternal, value => query.ShowInternal = value));
            controls.Add(filters);

            var traversal = new Foldout { text = "Neighborhood", value = true };
            traversal.Add(EnumControl("Direction", "av-direction", query.Direction, value => query.Direction = value));
            traversal.Add(Number("Depth", "av-traversal-depth", query.TraversalDepth, value => query.TraversalDepth = value));
            _clearFocus = new Button(() => { query.FocusNodeId = null; changed(); })
                { name = "av-clear-focus", text = "Clear focus" };
            traversal.Add(_clearFocus);
            controls.Add(traversal);
            Add(controls);

            var heading = new Label("Hierarchy");
            heading.AddToClassList("av-hierarchy-heading");
            Add(heading);
            _hierarchy = new ListView
            {
                name = "av-hierarchy",
                fixedItemHeight = 22,
                selectionType = SelectionType.Single,
                makeItem = () => new Label(),
                bindItem = (element, index) =>
                {
                    var node = _nodes[index];
                    var label = (Label)element;
                    label.text = string.IsNullOrEmpty(node.GroupPath) ? node.Label : node.GroupPath;
                    label.tooltip = node.Detail;
                }
            };
            _hierarchy.AddToClassList("av-hierarchy");
            _hierarchy.selectionChanged += items =>
            {
                if (items.OfType<GraphNode>().FirstOrDefault() is { } node)
                    select(node);
            };
            Add(_hierarchy);

            TextField Text(string label, string name, string value, Action<string> apply)
            {
                var field = new TextField(label) { name = name, isDelayed = true, value = value ?? string.Empty };
                field.RegisterValueChangedCallback(evt => { apply(evt.newValue); changed(); });
                return field;
            }

            IntegerField Number(string label, string name, int value, Action<int> apply)
            {
                var field = new IntegerField(label) { name = name, isDelayed = true, value = value };
                field.RegisterValueChangedCallback(evt =>
                {
                    var depth = Math.Min(32, Math.Max(0, evt.newValue));
                    field.SetValueWithoutNotify(depth);
                    apply(depth);
                    changed();
                });
                return field;
            }

            EnumField EnumControl<T>(string label, string name, T value, Action<T> apply) where T : Enum
            {
                var field = new EnumField(label, value) { name = name };
                field.RegisterValueChangedCallback(evt => { apply((T)evt.newValue); changed(); });
                return field;
            }

            Toggle Check(string label, string name, bool value, Action<bool> apply)
            {
                var toggle = new Toggle(label) { name = name, value = value };
                toggle.RegisterValueChangedCallback(evt => { apply(evt.newValue); changed(); });
                return toggle;
            }
        }

        public void Show(GraphProjection projection, bool canGoBack)
        {
            var folders = _query.View == GraphViewKind.Folder;
            var namespaces = _query.View == GraphViewKind.Namespace;
            _folder.style.display = folders ? DisplayStyle.Flex : DisplayStyle.None;
            _namespace.style.display = namespaces ? DisplayStyle.Flex : DisplayStyle.None;
            _allNamespaces.style.display = namespaces && _query.NamespaceRoot != null ? DisplayStyle.Flex : DisplayStyle.None;
            _groupDepth.style.display = folders || namespaces ? DisplayStyle.Flex : DisplayStyle.None;
            _folder.SetValueWithoutNotify(_query.FolderRoot);
            _namespace.SetValueWithoutNotify(_query.NamespaceRoot ?? string.Empty);
            _groupDepth.SetValueWithoutNotify(_query.GroupDepth);
            _back.SetEnabled(canGoBack);
            _clearFocus.SetEnabled(_query.FocusNodeId != null);
            _hierarchy.SetSelectionWithoutNotify(Array.Empty<int>());
            _nodes = projection?.Nodes.OrderBy(node => node.GroupPath ?? node.Label, StringComparer.Ordinal).ToList()
                ?? new List<GraphNode>();
            _hierarchy.itemsSource = _nodes;
        }

        public void Select(GraphNode node)
        {
            var index = node == null ? -1 : _nodes.IndexOf(node);
            _hierarchy.SetSelectionWithoutNotify(index < 0 ? Array.Empty<int>() : new[] { index });
        }
    }
}
