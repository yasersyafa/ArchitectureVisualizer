using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Editor.Windows;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

public sealed partial class GraphWorkflowTests
{
    private const string ReadmeEditor = "Assets/TutorialInfo/Scripts/Editor/ReadmeEditor.cs";
    private static string _sourceToIntercept;
    private static int _openedLine;
    private static int _openedColumn;

    [UnityTest]
    public IEnumerator ScanAssetsAndInspectDirectedEvidence()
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
            var deadline = EditorApplication.timeSinceStartup + 40;
            while (!scan.enabledSelf && EditorApplication.timeSinceStartup < deadline)
                yield return null;

            var status = root.Q<Label>("av-status");
            Assert.That(Field<AnalysisSnapshot>(window, "_snapshot"), Is.Not.Null, status.text);
            Assert.That(status.text, Does.Contain("nodes").And.Contain("edges"));
            var snapshot = Field<AnalysisSnapshot>(window, "_snapshot");
            var canvas = root.Q("av-graph");
            var inspector = root.Q("av-inspector");
            var graph = Field<GraphProjection>(window, "_projection");
            var from = graph.Nodes.Single(node => node.Label == "ReadmeEditor.cs");
            var to = graph.Nodes.Single(node => node.Label == "Readme.cs");
            Assert.That(graph.Edges.Any(edge => edge.SourceId == from.Id && edge.TargetId == to.Id), Is.True);
            Assert.That(canvas.Query<Label>(className: "av-node").ToList().Count, Is.EqualTo(graph.Nodes.Count));

            var positions = Field<Dictionary<string, Vector2>>(canvas, "_positions");
            var before = positions[from.Id];
            var click = Screen(canvas, before + new Vector2(92, 21));
            SendPointer<PointerDownEvent>(canvas, EventType.MouseDown, click, 0);
            Assert.That(Field<HashSet<string>>(canvas, "_selectedIds"), Is.EquivalentTo(new[] { from.Id }));
            SendPointer<PointerMoveEvent>(canvas, EventType.MouseDrag, click + new Vector2(15, 12), 0);
            SendPointer<PointerUpEvent>(canvas, EventType.MouseUp, click + new Vector2(15, 12), 0);
            Assert.That(positions[from.Id], Is.Not.EqualTo(before), "Dragging should move the selected node.");
            Assert.That(inspector.Query<Foldout>().ToList().Any(foldout => foldout.text.StartsWith("Incoming (")), Is.True);
            var outgoing = inspector.Query<Foldout>().ToList().Single(foldout => foldout.text.StartsWith("Outgoing ("));
            Submit(outgoing.Query<Button>().ToList().Single(button => button.text.StartsWith("Readme.cs ·")));
            Assert.That(inspector.Query<Label>().ToList().Any(label => label.text == "ReadmeEditor.cs → Readme.cs"), Is.True);
            var source = inspector.Query<Button>("av-source").ToList().First(button =>
                button.userData is SourceLocation location && location.AssetPath == ReadmeEditor && location.Line == 9);
            Assert.That(AssetDatabase.LoadAssetAtPath<MonoScript>(ReadmeEditor), Is.Not.Null);
            _sourceToIntercept = ReadmeEditor;
            Submit(source);
            Assert.That(_openedLine, Is.EqualTo(9), "The evidence button should navigate to its source line.");
            Assert.That(_openedColumn, Is.EqualTo(((SourceLocation)source.userData).Column));
            _sourceToIntercept = null;

            var pan = Field<Vector2>(canvas, "_pan");
            SendPointer<PointerDownEvent>(canvas, EventType.MouseDown, click, 2);
            SendPointer<PointerMoveEvent>(canvas, EventType.MouseDrag, click + new Vector2(20, -8), 2);
            SendPointer<PointerUpEvent>(canvas, EventType.MouseUp, click + new Vector2(20, -8), 2);
            Assert.That(Field<Vector2>(canvas, "_pan"), Is.Not.EqualTo(pan), "Middle drag should pan.");
            var zoom = Field<float>(canvas, "_zoom");
            using (var wheel = WheelEvent.GetPooled(new Event
                   { type = EventType.ScrollWheel, delta = new Vector2(0, -4), mousePosition = click }))
            {
                wheel.target = canvas;
                canvas.SendEvent(wheel);
            }
            Assert.That(Field<float>(canvas, "_zoom"), Is.GreaterThan(zoom));
            Assert.That(canvas.contentRect.width, Is.GreaterThan(44), "Fit needs a laid-out graph viewport.");
            Assert.That(canvas.contentRect.height, Is.GreaterThan(44), "Fit needs a laid-out graph viewport.");
            Submit(root.Q<Button>("av-fit"));
            Assert.That(Field<float>(canvas, "_zoom"), Is.LessThanOrEqualTo(1));
            var layout = root.Q<Button>("av-layout");
            while (layout.text != "Left to right")
                Submit(layout);
            Submit(layout);
            Assert.That(layout.text, Is.EqualTo("Top to bottom"));
            Assert.That(positions[to.Id].y, Is.GreaterThan(positions[from.Id].y));

            root.Q<EnumField>("av-view").value = GraphViewKind.Class;
            Assert.That(Field<AnalysisSnapshot>(window, "_snapshot"), Is.SameAs(snapshot));
            Assert.That(canvas.Query<Label>(className: "av-node").ToList().Any(label => label.text == "ReadmeEditor"), Is.True);
        }
        finally
        {
            _sourceToIntercept = null;
            _openedLine = 0;
            _openedColumn = 0;
            window.Close();
        }
    }

    [OnOpenAsset(0)]
#if UNITY_6000_6_OR_NEWER
    private static bool DetectOpen(EntityId assetId, int line, int column)
#else
    private static bool DetectOpen(int assetId, int line, int column)
#endif
    {
        if (_sourceToIntercept == null || AssetDatabase.GetAssetPath(assetId) != _sourceToIntercept)
            return false;
        _openedLine = line;
        _openedColumn = column;
        return true;
    }

    private static Vector2 Screen(VisualElement canvas, Vector2 world) =>
        canvas.LocalToWorld(world * Field<float>(canvas, "_zoom") + Field<Vector2>(canvas, "_pan"));

    private static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target);

    private static void Submit(VisualElement element)
    {
        using var evt = NavigationSubmitEvent.GetPooled();
        evt.target = element;
        element.SendEvent(evt);
    }

    private static void SendPointer<T>(VisualElement element, EventType type, Vector2 position, int button,
        EventModifiers modifiers = 0)
        where T : PointerEventBase<T>, new()
    {
        using var evt = PointerEventBase<T>.GetPooled(new Event
            { type = type, mousePosition = position, button = button, clickCount = 1, modifiers = modifiers });
        evt.target = element;
        element.SendEvent(evt);
    }
}
