using System;
using System.Reflection;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Editor.Windows;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

// Run in a fresh scratch Editor process without -quit so the native window can survive a reload.
internal static class ReloadProbe
{
    private const string FingerprintKey = "ArchitectureVisualizer.Probe.ReloadFingerprint";
    private const string WindowTitle = "Architecture Visualizer Reload Probe";
    private static readonly FieldInfo SnapshotField = typeof(ArchitectureVisualizerWindow)
        .GetField("_snapshot", BindingFlags.Instance | BindingFlags.NonPublic);

    private static ArchitectureVisualizerWindow _window;
    private static double _deadline;
    private static string _expectedFingerprint;

    public static void Run()
    {
        foreach (var window in Resources.FindObjectsOfTypeAll<ArchitectureVisualizerWindow>())
            window.Close();
        ArchitectureVisualizerWindow.OpenWindow();
        _window = EditorWindow.GetWindow<ArchitectureVisualizerWindow>();
        _window.titleContent = new GUIContent(WindowTitle);
        var scan = GetScanButton();
        using var submit = NavigationSubmitEvent.GetPooled();
        submit.target = scan;
        scan.SendEvent(submit);
        Watch();
    }

    [InitializeOnLoadMethod]
    private static void ResumeAfterReload()
    {
        _expectedFingerprint = SessionState.GetString(FingerprintKey, "");
        if (_expectedFingerprint.Length == 0)
            return;
        SessionState.EraseString(FingerprintKey);
        EditorApplication.delayCall += FindRestoredWindow;
    }

    private static void FindRestoredWindow()
    {
        _window = Array.Find(Resources.FindObjectsOfTypeAll<ArchitectureVisualizerWindow>(),
            candidate => candidate.titleContent.text == WindowTitle);
        if (_window == null)
        {
            Finish("The original window was not restored by Unity.");
            return;
        }
        GetScanButton();
        Watch();
    }

    private static Button GetScanButton()
    {
        if (_window.rootVisualElement.Q<Button>("av-scan") == null)
            _window.CreateGUI();
        return _window.rootVisualElement.Q<Button>("av-scan");
    }

    private static void Watch()
    {
        _deadline = EditorApplication.timeSinceStartup + 70;
        EditorApplication.update += CheckScan;
    }

    private static void CheckScan()
    {
        var snapshot = (AnalysisSnapshot)SnapshotField.GetValue(_window);
        if (snapshot == null || !GetScanButton().enabledSelf)
        {
            if (EditorApplication.timeSinceStartup > _deadline)
                Finish("No snapshot was published before the deadline. " + _window.rootVisualElement.Q<Label>("av-status").text);
            return;
        }

        if (string.IsNullOrEmpty(_expectedFingerprint))
        {
            EditorApplication.update -= CheckScan;
            SessionState.SetString(FingerprintKey, snapshot.InputFingerprint);
            EditorUtility.RequestScriptReload();
            return;
        }
        if (snapshot.Files.Count == 0 || snapshot.InputFingerprint != _expectedFingerprint || snapshot.ReusedAssemblyCount == 0)
        {
            Finish("The restored window did not publish the expected warm snapshot.");
            return;
        }
        Finish(null);
    }

    private static void Finish(string error)
    {
        EditorApplication.update -= CheckScan;
        if (_window != null)
            _window.Close();
        if (error == null)
            Debug.Log("AV RELOAD PASS: the original window automatically published a warm snapshot after script reload");
        else
            Debug.LogError("AV RELOAD FAIL: " + error);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}
