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
    public IEnumerator GraphSupportsBoxSelectionAndGroupDragging()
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
            yield return Until(() => scan.enabledSelf && Field<AnalysisSnapshot>(window, "_snapshot") != null);

            var canvas = root.Q("av-graph");
            var graph = Field<GraphProjection>(window, "_projection");
            var first = graph.Nodes.Single(node => node.Label == "ReadmeEditor.cs").Id;
            var second = graph.Nodes.Single(node => node.Label == "Readme.cs").Id;
            var positions = Field<Dictionary<string, Vector2>>(canvas, "_positions");
            var selection = Field<HashSet<string>>(canvas, "_selectedIds");
            var center = new Vector2(94, 22);
            var firstClick = Screen(canvas, positions[first] + center);
            var secondClick = Screen(canvas, positions[second] + center);
            Click(firstClick);
            Click(secondClick, EventModifiers.Command);
            Assert.That(selection, Is.EquivalentTo(new[] { first, second }));
            Assert.That(root.Q("av-inspector").Query<Label>().ToList().Any(label => label.text == "2 nodes selected"), Is.True);

            var firstBefore = positions[first];
            var secondBefore = positions[second];
            Drag(firstClick, firstClick + new Vector2(26, 19));
            Assert.That(positions[first], Is.Not.EqualTo(firstBefore));
            Assert.That(Vector2.Distance(positions[first] - firstBefore, positions[second] - secondBefore), Is.LessThan(0.01f));
            Submit(root.Q<Button>("av-layout"));
            root.Q<TextField>("av-search").value = "Readme";
            Assert.That(Field<GraphProjection>(window, "_projection"), Is.Not.SameAs(graph));
            Assert.That(selection, Is.EquivalentTo(new[] { first, second }), "Selection must survive a filtered projection by ID.");

            Click(Screen(canvas, positions[second] + center), EventModifiers.Command);
            Assert.That(selection, Is.EquivalentTo(new[] { first }));
            Box(second, EventModifiers.Shift | EventModifiers.Command);
            Assert.That(selection, Is.EquivalentTo(new[] { first, second }), "Modified boxes add to the existing selection.");
            Box(second, EventModifiers.Shift);
            Assert.That(selection, Is.EquivalentTo(new[] { second }), "Unmodified boxes replace the selection.");
            Assert.That(canvas.Query<Label>(className: "av-node-selected").ToList(), Has.Count.EqualTo(1));

            void Box(string node, EventModifiers modifiers) => Drag(Screen(canvas, positions[node] + center + new Vector2(31, 27)),
                Screen(canvas, positions[node] + center - new Vector2(31, 27)), modifiers);

            void Click(Vector2 point, EventModifiers modifiers = 0)
            {
                SendPointer<PointerDownEvent>(canvas, EventType.MouseDown, point, 0, modifiers);
                SendPointer<PointerUpEvent>(canvas, EventType.MouseUp, point, 0, modifiers);
            }

            void Drag(Vector2 from, Vector2 to, EventModifiers modifiers = 0)
            {
                SendPointer<PointerDownEvent>(canvas, EventType.MouseDown, from, 0, modifiers);
                SendPointer<PointerMoveEvent>(canvas, EventType.MouseDrag, to, 0, modifiers);
                SendPointer<PointerUpEvent>(canvas, EventType.MouseUp, to, 0, modifiers);
            }
        }
        finally
        {
            window.Close();
        }
    }
}
