using System;
using System.Collections;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Editor.Windows;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

public sealed partial class GraphWorkflowTests
{
    private const string FixtureRoot = "Assets/ArchitectureMilestoneFixture";

    [UnityTest]
    public IEnumerator ArchitectureViewsShareSnapshotAndApplyQueries()
    {
        ArchitectureVisualizerWindow.OpenWindow();
        var window = EditorWindow.GetWindow<ArchitectureVisualizerWindow>();
        try
        {
            var root = window.rootVisualElement;
            if (root.Q<Button>("av-scan") == null)
                window.CreateGUI();
            var scan = root.Q<Button>("av-scan");
            Submit(scan);
            var deadline = EditorApplication.timeSinceStartup + 45;
            while (!scan.enabledSelf && EditorApplication.timeSinceStartup < deadline)
                yield return null;

            var snapshot = Field<AnalysisSnapshot>(window, "_snapshot");
            Assert.That(snapshot, Is.Not.Null, root.Q<Label>("av-status").text);
            var view = root.Q<EnumField>("av-view");
            var hierarchy = root.Q<ListView>("av-hierarchy");
            var inspector = root.Q("av-inspector");
            foreach (GraphViewKind kind in Enum.GetValues(typeof(GraphViewKind)))
            {
                view.value = kind;
                Assert.That(Field<AnalysisSnapshot>(window, "_snapshot"), Is.SameAs(snapshot), kind.ToString());
                Assert.That(Projection().Nodes.Count, Is.GreaterThan(0), kind.ToString());
            }

            view.value = GraphViewKind.Folder;
            var folder = root.Q<TextField>("av-folder-root");
            var groupDepth = root.Q<IntegerField>("av-group-depth");
            folder.value = FixtureRoot;
            groupDepth.value = 0;
            Assert.That(Projection().Nodes.Single().GroupPath, Is.EqualTo(FixtureRoot));
            Assert.That(Projection().Edges.Count, Is.Zero);
            Select(node => node.GroupPath == FixtureRoot);
            Submit(inspector.Q<Button>("av-inspect-internal"));
            Assert.That(inspector.Query<Button>("av-source").ToList().Any(button =>
                button.userData is SourceLocation location && location.AssetPath == FixtureRoot + "/Client/Consumer.cs"), Is.True);
            root.Q<Toggle>("av-internal").value = true;
            Assert.That(Projection().Edges.Single().IsInternal, Is.True);
            root.Q<Toggle>("av-internal").value = false;
            groupDepth.value = 1;
            Select(node => node.GroupPath == FixtureRoot + "/Domain");
            Submit(inspector.Q<Button>("av-drill-group"));
            Assert.That(folder.value, Is.EqualTo(FixtureRoot + "/Domain"));
            Select(node => node.GroupPath == FixtureRoot + "/Domain/Inner");
            Submit(inspector.Q<Button>("av-drill-scripts"));
            Assert.That(view.value, Is.EqualTo(GraphViewKind.Script));
            Assert.That(Projection().Nodes.Select(node => node.Label), Is.EquivalentTo(new[] { "Model.cs", "Detail.cs" }));
            Submit(root.Q<Button>("av-back"));
            Assert.That(view.value, Is.EqualTo(GraphViewKind.Folder));

            view.value = GraphViewKind.Namespace;
            Assert.That(Projection().Nodes.Any(node => node.Label == "(global namespace)"), Is.True);
            var globalIndex = hierarchy.itemsSource.Cast<GraphNode>().ToList().FindIndex(node => node.GroupPath == "");
            Assert.That(globalIndex, Is.GreaterThanOrEqualTo(0));
            var globalRow = (Label)hierarchy.makeItem();
            hierarchy.bindItem(globalRow, globalIndex);
            Assert.That(globalRow.text, Is.EqualTo("(global namespace)"));
            root.Q<TextField>("av-namespace-root").value = "ArchitectureFixture.Domain";
            Assert.That(Projection().Nodes.Select(node => node.GroupPath), Is.EquivalentTo(
                new[] { "ArchitectureFixture.Domain.Inner", "ArchitectureFixture.Domain.Linked" }));
            Select(node => node.GroupPath == "ArchitectureFixture.Domain.Linked");
            Submit(inspector.Q<Button>("av-drill-classes"));
            Assert.That(Projection().Nodes.Single().Label, Is.EqualTo("Shared"));

            view.value = GraphViewKind.Assembly;
            Select(node => node.Label == "AvFixture.Client");
            Submit(EdgeButton("AvFixture.Domain"));
            Assert.That(inspector.Query<Label>().ToList().Any(label => label.text.StartsWith("GUID:", StringComparison.Ordinal)), Is.True);
            Assert.That(inspector.Query<Button>("av-source").ToList().Count, Is.GreaterThan(0));
            Select(node => node.Label == "AvFixture.Client");
            Submit(EdgeButton("AvFixture.Spare"));
            Assert.That(inspector.Query<Label>().ToList().Any(label => label.text.Contains("no detected usage")), Is.True);
            Select(node => node.Label == "AvFixture.Domain");
            Assert.That(inspector.Query<Button>("av-source").ToList().Any(button =>
                button.userData is SourceLocation location &&
                location.AssetPath.EndsWith("/Linked/AvFixture.Domain.asmref", StringComparison.Ordinal)), Is.True);
            Assert.That(Projection().Nodes.Any(node => node.Label == "Assembly-CSharp"), Is.True);

            view.value = GraphViewKind.Class;
            var search = root.Q<TextField>("av-search");
            search.value = "client/consumer.cs";
            Assert.That(Projection().Nodes.Single().Label, Is.EqualTo("Consumer"));
            search.value = string.Empty;
            var exclude = root.Q<TextField>("av-exclude");
            exclude.value = FixtureRoot + "/Client";
            Assert.That(Projection().Nodes.Any(IsFixtureConsumer), Is.False);
            exclude.value = string.Empty;
            var filter = root.Q<EnumField>("av-assembly-filter");
            filter.value = AssemblyVisibility.Runtime;
            Assert.That(Projection().Nodes.Any(IsFixtureConsumer), Is.False);
            filter.value = AssemblyVisibility.All;
            var dependency = root.Q<DropdownField>("av-kind");
            dependency.value = nameof(DependencyKind.Invocation);
            Assert.That(Projection().Edges.SelectMany(edge => edge.Evidence)
                .All(item => item.Relationship.Kind == DependencyKind.Invocation), Is.True);
            dependency.value = "All";
            var confidence = root.Q<EnumField>("av-confidence");
            confidence.value = DependencyConfidence.Unresolved;
            Assert.That(Projection().Edges.Count, Is.Zero);
            confidence.value = DependencyConfidence.All;
            var boundary = root.Q<Toggle>("av-boundary");
            boundary.value = true;
            Assert.That(Projection().Nodes.Any(node => node.IsBoundary), Is.True);
            boundary.value = false;

            var direction = root.Q<EnumField>("av-direction");
            var depth = root.Q<IntegerField>("av-traversal-depth");
            direction.value = TraversalDirection.Outgoing;
            depth.value = 1;
            Select(IsFixtureConsumer);
            Submit(inspector.Q<Button>("av-focus"));
            Assert.That(Projection().Nodes.Select(node => node.Label), Is.EquivalentTo(new[] { "Consumer", "Model", "Shared" }));
            depth.value = 0;
            Assert.That(Projection().Nodes.Single().Label, Is.EqualTo("Consumer"));
            Submit(root.Q<Button>("av-clear-focus"));
            direction.value = TraversalDirection.Incoming;
            depth.value = 1;
            Select(node => node.Label == "Model");
            Submit(inspector.Q<Button>("av-focus"));
            Assert.That(Projection().Nodes.Select(node => node.Label), Is.EquivalentTo(new[] { "Consumer", "Detail", "Model" }));
            Assert.That(Field<AnalysisSnapshot>(window, "_snapshot"), Is.SameAs(snapshot));

            GraphProjection Projection() => Field<GraphProjection>(window, "_projection");

            bool IsFixtureConsumer(GraphNode node) => node.Types.Any(type =>
                type.MetadataName == "ArchitectureFixture.Client.Consumer");

            void Select(Func<GraphNode, bool> match)
            {
                var index = hierarchy.itemsSource.Cast<GraphNode>().Select((node, position) => (node, position))
                    .Single(entry => match(entry.node)).position;
                hierarchy.SetSelection(index);
            }

            Button EdgeButton(string label) => inspector.Query<Button>().ToList()
                .Single(button => button.text.StartsWith(label + " ·", StringComparison.Ordinal));
        }
        finally
        {
            window.Close();
        }
    }
}
