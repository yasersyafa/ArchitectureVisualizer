using System.Collections;
using System.IO;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Diagnostics.Services;
using ArchitectureVisualizer.Editor.Windows;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

public sealed partial class GraphWorkflowTests
{
    private const string DiagnosticsRoot = "Assets/ArchitectureDiagnosticsFixture";
    private const string LeftSource = DiagnosticsRoot + "/Alpha/Left.cs";

    [UnityTest]
    public IEnumerator DiagnosticsShowCorrectScopeRulesAndEvidence()
    {
        var config = Path.Combine(Path.GetDirectoryName(Application.dataPath), "ProjectSettings", "ArchitectureVisualizerRules.json");
        Assert.That(File.Exists(config), Is.False, "This test requires a scratch project with no existing rules file.");
        ArchitectureVisualizerWindow.OpenWindow();
        var window = EditorWindow.GetWindow<ArchitectureVisualizerWindow>();
        try
        {
            var root = window.rootVisualElement;
            if (root.Q<Button>("av-scan") == null)
                window.CreateGUI();
            var scan = root.Q<Button>("av-scan");
            Submit(scan);
            var deadline = EditorApplication.timeSinceStartup + 60;
            while (!scan.enabledSelf && EditorApplication.timeSinceStartup < deadline)
                yield return null;

            var snapshot = Field<AnalysisSnapshot>(window, "_snapshot");
            Assert.That(snapshot, Is.Not.Null, root.Q<Label>("av-status").text);
            var view = root.Q<EnumField>("av-view");
            view.value = GraphViewKind.Folder;
            root.Q<TextField>("av-folder-root").value = DiagnosticsRoot;
            Submit(root.Q<Button>("av-show-diagnostics"));
            var panel = root.Q("av-diagnostics");

            Assert.That(panel.Q<Label>("av-diagnostic-scope-label").text, Is.EqualTo("Visible graph · Folder"));
            Assert.That(panel.Query<Foldout>().ToList().Any(foldout => foldout.text == "Folder aggregate-only cycle"), Is.True);
            Assert.That(panel.Query<Foldout>().ToList().Any(foldout => foldout.text == "Source type cycle"), Is.False);
            Assert.That(panel.Q<Foldout>("av-diagnostic-violations").text, Is.EqualTo("Rule violations (0)"));
            Assert.That(panel.Query<Label>().ToList().Any(label => label.text.StartsWith("0 enabled")), Is.True);

            var metrics = panel.Q<ListView>("av-diagnostic-metrics");
            var nodeList = metrics.itemsSource.Cast<GraphNode>().ToList();
            var row = (Label)metrics.makeItem();
            var index = nodeList.FindIndex(node => node.Label == "Islands");
            Assert.That(index, Is.GreaterThanOrEqualTo(0));
            metrics.bindItem(row, index);
            Assert.That(row.text, Is.EqualTo("Islands · Ca 0 · Ce 0 · I N/A"));
            Assert.That(panel.Q<Foldout>("av-diagnostic-isolated").Query<Label>().ToList()
                .Any(label => label.text == "Islands"), Is.True);
            index = nodeList.FindIndex(node => node.Label == "Alpha");
            Assert.That(index, Is.GreaterThanOrEqualTo(0));
            metrics.bindItem(row, index);
            Assert.That(row.text, Is.EqualTo("Alpha · Ca 1 · Ce 1 · I 0.5"));
            panel.Q<IntegerField>("av-coupling-threshold").value = 1;
            Assert.That(panel.Q<Foldout>("av-diagnostic-high").text, Is.EqualTo("High coupling (2)"));

            File.WriteAllText(config, @"{ ""rules"": [
                { ""id"": ""fixture-direction"", ""effect"": ""deny"", ""enabled"": true,
                  ""source"": { ""namespacePrefix"": ""AvDiagnostics.Alpha"" },
                  ""target"": { ""namespacePrefix"": ""AvDiagnostics.Beta"" } },
                { ""id"": ""disabled-reverse"", ""effect"": ""deny"", ""enabled"": false,
                  ""source"": { ""namespacePrefix"": ""AvDiagnostics.Beta"" },
                  ""target"": { ""namespacePrefix"": ""AvDiagnostics.Alpha"" } }
            ]}");
            Submit(panel.Q<Button>("av-reload-rules"));
            var ruleFindings = panel.Q<Foldout>("av-diagnostic-violations");
            Assert.That(ruleFindings.text, Is.EqualTo("Rule violations (2)"));
            Assert.That(ruleFindings.Query<Label>().ToList().Count(label =>
                label.text.Contains("AvDiagnostics.Alpha.Left → AvDiagnostics.Beta.Use")), Is.EqualTo(2));
            var site = ruleFindings.Query<Button>("av-source").ToList().First(button =>
                button.userData is SourceLocation location && location.AssetPath == LeftSource);
            var expected = (SourceLocation)site.userData;
            _sourceToIntercept = LeftSource;
            Submit(site);
            Assert.That(_openedLine, Is.EqualTo(expected.Line));
            Assert.That(_openedColumn, Is.EqualTo(expected.Column));
            _sourceToIntercept = null;

            var search = root.Q<TextField>("av-search");
            search.value = "Lonely.cs";
            Assert.That(panel.Q<Foldout>("av-diagnostic-cycles").text, Is.EqualTo("Cycles (0)"));
            Assert.That(panel.Q<Foldout>("av-diagnostic-violations").text, Is.EqualTo("Rule violations (0)"));
            panel.Q<EnumField>("av-diagnostic-scope").value = DiagnosticsScope.WholeSnapshot;
            Assert.That(panel.Q<Label>("av-diagnostic-scope-label").text, Does.Contain("Whole snapshot · Class"));
            Assert.That(panel.Query<Label>().ToList().Any(label =>
                label.text.Contains("LinksBack") && label.text.Contains("LinksForward")), Is.True);
            Assert.That(panel.Q<Foldout>("av-diagnostic-violations").text, Is.EqualTo("Rule violations (2)"));
            File.Delete(config);
            Submit(panel.Q<Button>("av-reload-rules"));
            Assert.That(panel.Q<Foldout>("av-diagnostic-violations").text, Is.EqualTo("Rule violations (0)"));
            Assert.That(Field<AnalysisSnapshot>(window, "_snapshot"), Is.SameAs(snapshot));

            Submit(root.Q<Button>("av-show-diagnostics"));
            search.value = string.Empty;
            view.value = GraphViewKind.Class;
            root.Q<DropdownField>("av-kind").value = nameof(DependencyKind.UnityComponentLookup);
            var graph = Field<GraphProjection>(window, "_projection");
            var consumer = graph.Nodes.Single(node => node.Label == "ClassifiedConsumer");
            var receiver = graph.Nodes.Single(node => node.Label == "Receiver");
            var edge = graph.Edges.Single(item => item.SourceId == consumer.Id && item.TargetId == receiver.Id);
            Assert.That(edge.OccurrenceCount, Is.EqualTo(4));
            Assert.That(graph.Edges.SelectMany(item => item.Evidence).All(item =>
                item.Relationship.Kind == DependencyKind.UnityComponentLookup), Is.True);
        }
        finally
        {
            if (File.Exists(config))
                File.Delete(config);
            _sourceToIntercept = null;
            _openedLine = 0;
            _openedColumn = 0;
            window.Close();
        }
    }
}
