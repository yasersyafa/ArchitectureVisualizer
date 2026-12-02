using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Editor.Windows;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

public sealed partial class GraphWorkflowTests
{
    [UnityTest]
    public IEnumerator PatternRolesAndConfidenceReachTheInspector()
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
            yield return Until(() => Field<AnalysisSnapshot>(window, "_snapshot") != null && scan.enabledSelf);
            var snapshot = Field<AnalysisSnapshot>(window, "_snapshot");
            Assert.That(snapshot.Relationships.Select(relation => relation.Kind), Is.SupersetOf(new[]
            {
                DependencyKind.ServiceLookup, DependencyKind.SingletonAccess, DependencyKind.InferredSingletonRole,
                DependencyKind.StateContract, DependencyKind.StateTransition
            }));

            root.Q<EnumField>("av-view").value = GraphViewKind.Class;
            var confidence = root.Q<EnumField>("av-confidence");
            var canvas = root.Q("av-graph");
            var inspector = root.Q("av-inspector");
            confidence.value = DependencyConfidence.Inferred;
            Inspect("IService", "Service", "InferredServiceBinding · Inferred");
            confidence.value = DependencyConfidence.Confirmed;
            Inspect("Publisher", "Updated", "EventBusPublish · Confirmed");
            Inspect("Subscriber", "Updated", "EventBusSubscribe · Confirmed");
            Assert.That(Field<AnalysisSnapshot>(window, "_snapshot"), Is.SameAs(snapshot));

            void Inspect(string owner, string target, string labelText)
            {
                var graph = Field<GraphProjection>(window, "_projection");
                var node = graph.Nodes.Single(item => item.Types.Any(type => type.MetadataName == "AvPatterns." + owner));
                var positions = Field<Dictionary<string, Vector2>>(canvas, "_positions");
                var cursor = Screen(canvas, positions[node.Id] + new Vector2(94, 22));
                SendPointer<PointerDownEvent>(canvas, EventType.MouseDown, cursor, 0);
                SendPointer<PointerUpEvent>(canvas, EventType.MouseUp, cursor, 0);
                var outgoing = inspector.Query<Foldout>().ToList().Single(foldout => foldout.text.StartsWith("Outgoing ("));
                Submit(outgoing.Query<Button>().ToList().Single(button => button.text.StartsWith(target + " ·")));
                Assert.That(inspector.Query<Label>().ToList().Any(label => label.text.Contains(labelText)), Is.True);
                Assert.That(inspector.Query<Button>("av-source").ToList().Any(button => button.userData is SourceLocation location &&
                    location.AssetPath.StartsWith("Assets/ArchitecturePatternFixture/")), Is.True);
            }
        }
        finally
        {
            window.Close();
        }
    }
}
