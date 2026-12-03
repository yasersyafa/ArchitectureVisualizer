using System;
using System.Collections;
using System.Globalization;
using System.IO;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Editor.Windows;
using ArchitectureVisualizer.Infrastructure.Export;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

public sealed partial class GraphWorkflowTests
{
    [UnityTest]
    public IEnumerator LifecycleRetainsSnapshotAndDebouncesProjectChanges()
    {
        const string changeAsset = "Assets/ArchitectureLifecycleProbe.txt";
        var project = Path.GetDirectoryName(Application.dataPath);
        var path = Path.Combine(project, changeAsset);
        Assert.That(File.Exists(path), Is.False, "Use a clean scratch project for the lifecycle asset.");
        ArchitectureVisualizerWindow.OpenWindow();
        var window = EditorWindow.GetWindow<ArchitectureVisualizerWindow>();
        try
        {
            var root = window.rootVisualElement;
            if (root.Q<Button>("av-scan") == null)
                window.CreateGUI();
            var scan = root.Q<Button>("av-scan");
            var cancel = root.Q<Button>("av-cancel-scan");
            var status = root.Q<Label>("av-status");
            Assert.That(root.Q<Button>("av-export").enabledSelf, Is.False);
            Submit(scan);
            yield return Until(() => scan.enabledSelf);
            var first = Field<AnalysisSnapshot>(window, "_snapshot");
            Assert.That(first, Is.Not.Null, status.text);
            Assert.That(root.Q<Button>("av-export").enabledSelf, Is.True);
            Assert.That(Field<double>(window, "_lastScanMilliseconds"), Is.GreaterThan(0));
            Assert.That(Field<double>(window, "_lastGraphMilliseconds"), Is.GreaterThan(0));

            Submit(scan);
            Assert.That(cancel.enabledSelf, Is.True);
            Submit(cancel);
            Assert.That(Field<AnalysisSnapshot>(window, "_snapshot"), Is.SameAs(first));
            Assert.That(status.text, Does.Contain("Stale scan. Scan canceled."));
            Assert.That(scan.enabledSelf, Is.True);
            Submit(scan);
            yield return Until(() => scan.enabledSelf);
            var replacement = Field<AnalysisSnapshot>(window, "_snapshot");
            Assert.That(replacement, Is.Not.SameAs(first), status.text);
            Assert.That(replacement.InputFingerprint, Is.EqualTo(first.InputFingerprint));
            Assert.That(replacement.ReusedAssemblyCount, Is.GreaterThan(0));

            root.Q("av-graph").MarkDirtyRepaint();
            yield return null;
            yield return null;
            Assert.That(Field<AnalysisSnapshot>(window, "_snapshot"), Is.SameAs(replacement));
            Assert.That(scan.enabledSelf, Is.True);

            File.WriteAllText(path, "first");
            AssetDatabase.ImportAsset(changeAsset, ImportAssetOptions.ForceSynchronousImport);
            File.WriteAllText(path, "second");
            AssetDatabase.ImportAsset(changeAsset, ImportAssetOptions.ForceSynchronousImport);
            yield return Until(() => !ReferenceEquals(Field<AnalysisSnapshot>(window, "_snapshot"), replacement) && scan.enabledSelf);
            var refreshed = Field<AnalysisSnapshot>(window, "_snapshot");
            Assert.That(refreshed.InputFingerprint, Is.EqualTo(replacement.InputFingerprint));
            var idleUntil = EditorApplication.timeSinceStartup + 1.0;
            while (EditorApplication.timeSinceStartup < idleUntil)
                yield return null;
            Assert.That(Field<AnalysisSnapshot>(window, "_snapshot"), Is.SameAs(refreshed),
                "The asset-change burst should cause one debounced refresh.");

            var graph = Field<GraphProjection>(window, "_projection");
            var output = Path.Combine(project, "Temp", "ArchitectureVisualizerWorkflowExport.json");
            GraphExporter.Save(output, refreshed, graph, GraphViewKind.Script, ExportScope.VisibleGraph, ExportFormat.Json);
            var bytes = File.ReadAllBytes(output);
            GraphExporter.Save(output, refreshed, graph, GraphViewKind.Script, ExportScope.VisibleGraph, ExportFormat.Json);
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(output));
            Assert.That(File.ReadAllText(output), Does.Contain("VisibleGraph"));

            var layout = root.Q<Button>("av-layout");
            Submit(layout);
            var orientation = layout.text;
            var canvas = root.Q("av-graph");
            var paint = (double)canvas.GetType().GetProperty("LastEdgePaintMilliseconds").GetValue(canvas);
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "AV WORKFLOW PERF: cached scan {0:0.00} ms, graph {1:0.00} ms, edge paint {2}",
                Field<double>(window, "_lastScanMilliseconds"), Field<double>(window, "_lastGraphMilliseconds"),
                paint >= 0 ? paint.ToString("0.00", CultureInfo.InvariantCulture) + " ms" : "no visible paint sample"));
            window.Close();
            window = null;
            ArchitectureVisualizerWindow.OpenWindow();
            window = EditorWindow.GetWindow<ArchitectureVisualizerWindow>();
            if (window.rootVisualElement.Q<Button>("av-layout") == null)
                window.CreateGUI();
            Assert.That(window.rootVisualElement.Q<Button>("av-layout").text, Is.EqualTo(orientation));
            Assert.That(File.Exists(Path.Combine(project, "UserSettings", "ArchitectureVisualizerWindow.asset")), Is.True);
        }
        finally
        {
            if (window != null)
                window.Close();
            if (File.Exists(path))
                AssetDatabase.DeleteAsset(changeAsset);
        }
    }

    private static IEnumerator Until(Func<bool> predicate)
    {
        var deadline = EditorApplication.timeSinceStartup + 70;
        while (!predicate() && EditorApplication.timeSinceStartup < deadline)
            yield return null;
        Assert.That(predicate(), Is.True, "The Editor workflow exceeded its deadline.");
    }
}
