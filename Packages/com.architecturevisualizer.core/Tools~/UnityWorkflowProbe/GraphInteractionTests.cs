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
    public IEnumerator MinimapTracksViewportAndRecentersWithoutScan()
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
            var published = Field<AnalysisSnapshot>(window, "_snapshot");
            var canvas = root.Q("av-graph");
            var minimap = canvas.Q("av-minimap");
            yield return Until(() => minimap.contentRect.width > 50 && minimap.contentRect.height > 40);

            Submit(root.Q<Button>("av-fit"));
            var bounds = Field<Rect>(minimap, "_graphBounds");
            var fit = Field<Rect>(minimap, "_viewport");
            Assert.That(bounds.width, Is.GreaterThan(1));
            Assert.That(Vector2.Distance(fit.center, bounds.center), Is.LessThan(0.01f));
            var hover = minimap.LocalToWorld(minimap.contentRect.center + new Vector2(16, -12));
            SendPointer<PointerDownEvent>(minimap, EventType.MouseDown, hover, 0);
            SendPointer<PointerUpEvent>(minimap, EventType.MouseUp, hover, 0);
            var recentered = Field<Rect>(minimap, "_viewport");
            Assert.That(Vector2.Distance(recentered.center, fit.center), Is.GreaterThan(1));
            Assert.That(recentered.width, Is.EqualTo(fit.width));

            var center = canvas.LocalToWorld(canvas.contentRect.center);
            using (var wheel = WheelEvent.GetPooled(new Event
                   { type = EventType.ScrollWheel, delta = new Vector2(0, -4), mousePosition = center }))
            {
                wheel.target = canvas;
                canvas.SendEvent(wheel);
            }
            var zoomed = Field<Rect>(minimap, "_viewport");
            Assert.That(zoomed.width, Is.LessThan(recentered.width));
            SendPointer<PointerDownEvent>(canvas, EventType.MouseDown, center, 2);
            SendPointer<PointerMoveEvent>(canvas, EventType.MouseDrag, center + new Vector2(25, 10), 2);
            SendPointer<PointerUpEvent>(canvas, EventType.MouseUp, center + new Vector2(25, 10), 2);
            Assert.That(Field<Rect>(minimap, "_viewport").center, Is.Not.EqualTo(zoomed.center));
            Assert.That(Field<AnalysisSnapshot>(window, "_snapshot"), Is.SameAs(published));

            root.Q<TextField>("av-search").value = "an unavailable script v6 test";
            Assert.That(minimap.style.display.value, Is.EqualTo(DisplayStyle.None));
        }
        finally
        {
            window.Close();
        }
    }

    [UnityTest]
    public IEnumerator GraphRemembersPositionsByViewAndLayout()
    {
        ArchitectureVisualizerWindow.OpenWindow();
        var window = EditorWindow.GetWindow<ArchitectureVisualizerWindow>();
        try
        {
            yield return ScanWindow();
            var root = window.rootVisualElement;
            var layout = root.Q<Button>("av-layout");
            Choose("Grid");
            root.Q<Toggle>("av-remember-positions").value = true;
            var reset = root.Q<Button>("av-reset-positions");
            if (reset.enabledSelf)
                Submit(reset);
            var canvas = root.Q("av-graph");
            var id = Field<GraphProjection>(window, "_projection").Nodes.Single(node => node.Label == "ReadmeEditor.cs").Id;
            var positions = Field<Dictionary<string, Vector2>>(canvas, "_positions");
            var original = positions[id];
            var start = Screen(canvas, original + new Vector2(94, 22));
            var end = start + new Vector2(25, 19);
            SendPointer<PointerDownEvent>(canvas, EventType.MouseDown, start, 0);
            SendPointer<PointerMoveEvent>(canvas, EventType.MouseDrag, end, 0);
            SendPointer<PointerUpEvent>(canvas, EventType.MouseUp, end, 0);
            var saved = positions[id];
            Assert.That(saved, Is.Not.EqualTo(original));
            Assert.That(reset.enabledSelf, Is.True);
            root.Q<TextField>("av-search").value = "Readme";
            Assert.That(positions[id], Is.EqualTo(saved));

            Choose("Left to right");
            Assert.That(positions[id], Is.Not.EqualTo(saved));
            Choose("Grid");
            Assert.That(positions[id], Is.EqualTo(saved));
            var view = root.Q<EnumField>("av-view");
            view.value = GraphViewKind.Class;
            Assert.That(positions.ContainsKey(id), Is.False);
            view.value = GraphViewKind.Script;
            Assert.That(positions[id], Is.EqualTo(saved));

            window.Close();
            ArchitectureVisualizerWindow.OpenWindow();
            window = EditorWindow.GetWindow<ArchitectureVisualizerWindow>();
            yield return ScanWindow();
            root = window.rootVisualElement;
            Assert.That(root.Q<Button>("av-layout").text, Is.EqualTo("Grid"));
            Assert.That(root.Q<Toggle>("av-remember-positions").value, Is.True);
            positions = Field<Dictionary<string, Vector2>>(root.Q("av-graph"), "_positions");
            Assert.That(positions[id], Is.EqualTo(saved));
            Submit(root.Q<Button>("av-reset-positions"));
            Assert.That(positions[id], Is.EqualTo(original));
            Assert.That(root.Q<Button>("av-reset-positions").enabledSelf, Is.False);
            root.Q<Toggle>("av-remember-positions").value = false;

            void Choose(string expected)
            {
                for (var attempt = 0; attempt < 3 && layout.text != expected; attempt++)
                    Submit(layout);
                Assert.That(layout.text, Is.EqualTo(expected));
            }

            IEnumerator ScanWindow()
            {
                if (window.rootVisualElement.Q<Button>("av-scan") == null)
                    window.CreateGUI();
                var scan = window.rootVisualElement.Q<Button>("av-scan");
                Submit(scan);
                yield return Until(() => Field<AnalysisSnapshot>(window, "_snapshot") != null && scan.enabledSelf);
            }
        }
        finally
        {
            if (window != null)
                window.Close();
        }
    }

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
