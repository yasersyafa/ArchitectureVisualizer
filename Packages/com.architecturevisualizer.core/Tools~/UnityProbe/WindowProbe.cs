using System;
using System.Linq;
using ArchitectureVisualizer.Core.Enums;
using ArchitectureVisualizer.Editor.Windows;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using UnityEngine.UIElements;

internal static class WindowProbe
{
    private const string MenuPath = "Tools/Architecture Visualizer/Open Window";
    private const string StylePath =
        "Packages/com.architecturevisualizer.core/Editor/Presentation/Styles/ArchitectureVisualizer.uss";

    public static void Run()
    {
        Require(CompilationPipeline.GetAssemblies(AssembliesType.Editor)
            .Any(assembly => assembly.name == "ArchitectureVisualizer.Editor"),
            "The window assembly is missing from Editor compilation.");
        Require(!CompilationPipeline.GetAssemblies(AssembliesType.Player)
            .Any(assembly => assembly.name.StartsWith("ArchitectureVisualizer.", StringComparison.Ordinal)),
            "An Architecture Visualizer assembly was included in player compilation.");
        Require(!typeof(NodeKind).Assembly.GetReferencedAssemblies()
            .Any(assembly => assembly.Name.StartsWith("Unity", StringComparison.Ordinal)),
            "Core references a Unity assembly.");
        Debug.Log("AV PROBE PASS: editor/player assembly boundaries");

        Require(EditorApplication.ExecuteMenuItem(MenuPath), "The menu command did not execute.");
        var window = EditorWindow.GetWindow<ArchitectureVisualizerWindow>();
        try
        {
            var root = window.rootVisualElement;
            if (root.Q<Button>(className: "av-button") == null)
            {
                window.CreateGUI();
            }

            var styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            Require(styleSheet != null && root.styleSheets.Contains(styleSheet),
                "The window did not load its stylesheet.");
            var button = root.Q<Button>(className: "av-button");
            Require(button != null, "The smoke button is missing.");
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = button;
                button.SendEvent(submit);
            }

            Require(root.Q<Label>(className: "av-result")?.text.Contains("Core assembly reference: PASS") == true,
                "The smoke button did not report a successful Core check.");
            Debug.Log("AV PROBE PASS: menu, stylesheet, Core smoke button");

            var canvas = new VisualElement();
            canvas.generateVisualContent += context => DrawDirectedEdge(context.painter2D);
            root.Add(canvas);

            using var painter = new Painter2D();
            DrawDirectedEdge(painter);
            var image = ScriptableObject.CreateInstance<VectorImage>();
            try
            {
                Require(painter.SaveToVectorImage(image), "The painter could not generate directed geometry.");
                Debug.Log("AV PROBE PASS: directed edge painter generated a vector image");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(image);
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static void DrawDirectedEdge(Painter2D painter)
    {
        painter.strokeColor = Color.white;
        painter.lineWidth = 2;
        painter.BeginPath();
        painter.MoveTo(new Vector2(4, 8));
        painter.LineTo(new Vector2(28, 8));
        painter.MoveTo(new Vector2(22, 4));
        painter.LineTo(new Vector2(28, 8));
        painter.LineTo(new Vector2(22, 12));
        painter.Stroke();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
