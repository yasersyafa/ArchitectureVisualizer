using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ArchitectureVisualizer.Analysis.Discovery;
using ArchitectureVisualizer.Analysis.Pipeline;
using ArchitectureVisualizer.Core.Enums;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Diagnostics.Rules;
using ArchitectureVisualizer.Diagnostics.Services;
using ArchitectureVisualizer.Editor.Graph;
using ArchitectureVisualizer.Editor.Views;
using ArchitectureVisualizer.Infrastructure.Export;
using ArchitectureVisualizer.Infrastructure.Settings;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using UnityEngine.UIElements;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace ArchitectureVisualizer.Editor.Windows
{
    public sealed class ArchitectureVisualizerWindow : EditorWindow
    {
        private const string WindowTitle = "Architecture Visualizer";
        private const string StyleSheetPath =
            "Packages/com.architecturevisualizer.core/Editor/Presentation/Styles/ArchitectureVisualizer.uss";

        private AnalysisSnapshot _snapshot;
        [SerializeField] private bool _refreshAfterReload;
        private GraphProjection _projection;
        private readonly GraphQuery _query = new();
        private readonly Stack<(GraphViewKind View, string Folder, string Namespace, int Depth,
            IReadOnlyCollection<string> Files, IReadOnlyCollection<string> Types, string Focus)> _navigation = new();
        private GraphLayoutPreset _layout;
        private bool _rememberPositions;
        private string _scanError;
        private readonly ScanGeneration _scans = new();
        private readonly ScanRefreshSchedule _refresh = new();
        private DependencyCanvas _canvas;
        private DependencyInspector _inspector;
        private DiagnosticsPanel _diagnostics;
        private Button _diagnosticsButton;
        private ProjectRuleSettings _ruleSettings;
        private bool _showDiagnostics;
        private GraphQueryPanel _queryPanel;
        private EnumField _viewMenu;
        private Button _scanButton;
        private Button _cancelScanButton;
        private Button _layoutButton;
        private Button _fitButton;
        private Button _exportButton;
        private Label _hintLabel;
        private Label _legend;
        private VisualElement _positionControls;
        private Button _resetPositions;
        private Label _resultLabel;
        private Label _statusLabel;
        private Label _analyzerSetupLabel;
        private Button _retryAnalyzerButton;
        private double _lastScanMilliseconds;
        private double _lastGraphMilliseconds;

        [MenuItem("Tools/Architecture Visualizer/Open Window")]
        public static void OpenWindow()
        {
            var window = GetWindow<ArchitectureVisualizerWindow>();
            window.titleContent = new GUIContent(WindowTitle);
            window.minSize = new Vector2(850, 420);
            window.Show();
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            root.AddToClassList("av-root");
            var styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(StyleSheetPath);
            if (styleSheet != null && !root.styleSheets.Contains(styleSheet))
                root.styleSheets.Add(styleSheet);

            _canvas = new DependencyCanvas();
            _queryPanel = new GraphQueryPanel(_query, RefreshProjection, GoBack, node => _canvas.Select(node, null));
            _inspector = new DependencyInspector(edge => _canvas.Select(null, edge), OpenSource, Drill, Focus);
            _diagnostics = new DiagnosticsPanel(RefreshDiagnostics, ReloadRules, OpenSource);
            _canvas.SelectionChanged += (node, edge) =>
            {
                _queryPanel.Select(node);
                if (_canvas.SelectedNodeCount > 1)
                    _inspector.ShowSelection(_canvas.SelectedNodeCount);
                else
                    _inspector.Show(_projection, node, edge, _snapshot, _query.View, CanDrillGroup(node));
            };
            _canvas.NodeActivated += node =>
            {
                if (CanDrillGroup(node))
                    Drill(node, _query.View);
                else if (_query.View == GraphViewKind.Assembly && node.Files.Count > 0)
                    Drill(node, GraphViewKind.Script);
                else if (node.Locations.Count > 0)
                    OpenSource(node.Locations[0]);
            };
            _canvas.PositionsChanged += positions =>
            {
                if (!_rememberPositions)
                    return;
                GraphWindowPreferences.instance.SavePositions(_query.View, _layout, positions);
                _resetPositions.SetEnabled(true);
            };
            var content = new VisualElement();
            content.AddToClassList("av-content");
            content.Add(_queryPanel);
            var graphPanel = new VisualElement();
            graphPanel.AddToClassList("av-graph-panel");
            graphPanel.Add(_canvas);
            graphPanel.Add(BuildPositionControls());
            content.Add(graphPanel);
            content.Add(_inspector);
            content.Add(_diagnostics);
            _hintLabel = new Label("Scan Assets to build the dependency graph.") { pickingMode = PickingMode.Ignore };
            _hintLabel.AddToClassList("av-hint");
            graphPanel.Add(_hintLabel);
            _legend = new Label("Solid · observed    Dashed · declared or inferred") { pickingMode = PickingMode.Ignore };
            _legend.AddToClassList("av-legend");
            _legend.style.display = DisplayStyle.None;
            graphPanel.Add(_legend);
            _statusLabel = new Label("Ready");
            _statusLabel.name = "av-status";
            var status = new VisualElement();
            status.AddToClassList("av-status-bar");
            status.Add(_statusLabel);
            _analyzerSetupLabel = new Label { name = "av-analyzer-setup" };
            status.Add(_analyzerSetupLabel);
            _retryAnalyzerButton = new Button(AnalyzerProvisioning.Retry) { text = "Retry Analyzer Setup" };
            _retryAnalyzerButton.style.alignSelf = Align.FlexStart;
            status.Add(_retryAnalyzerButton);
            root.Add(CreateToolbar());
            root.Add(content);
            root.Add(status);
            _inspector.Show(null, null, null, null, _query.View, false);
            SetInspectorMode();
            RefreshProjection();
            UpdateAnalyzerSetup();
        }

        private VisualElement CreateToolbar()
        {
            var toolbar = new VisualElement();
            toolbar.AddToClassList("av-toolbar");
            _scanButton = new Button(Scan) { name = "av-scan", text = "Scan Assets" };
            toolbar.Add(_scanButton);
            _cancelScanButton = new Button(CancelScan) { name = "av-cancel-scan", text = "Cancel" };
            toolbar.Add(_cancelScanButton);
            UpdateScanButtons();
            _viewMenu = new EnumField(_query.View) { name = "av-view", tooltip = "Graph view" };
            _viewMenu.RegisterValueChangedCallback(evt =>
            {
                _query.View = (GraphViewKind)evt.newValue;
                _query.FileScope = _query.TypeScope = null;
                _query.FocusNodeId = null;
                _navigation.Clear();
                RefreshProjection();
            });
            toolbar.Add(_viewMenu);
            var search = new TextField
            {
                name = "av-search", label = "Search", isDelayed = true, value = _query.Search ?? string.Empty,
                tooltip = "Search names and project paths."
            };
            search.AddToClassList("av-search");
            search.RegisterValueChangedCallback(evt =>
            {
                _query.Search = evt.newValue;
                RefreshProjection();
            });
            toolbar.Add(search);
            _fitButton = new Button(_canvas.Fit) { name = "av-fit", text = "Fit" };
            _fitButton.SetEnabled(false);
            toolbar.Add(_fitButton);
            _layoutButton = new Button(ChangeLayout) { name = "av-layout", text = LayoutLabel() };
            _layoutButton.SetEnabled(false);
            toolbar.Add(_layoutButton);
            _exportButton = new Button(ShowExportMenu) { name = "av-export", text = "Export" };
            _exportButton.SetEnabled(false);
            toolbar.Add(_exportButton);
            _diagnosticsButton = new Button(() =>
            {
                _showDiagnostics = !_showDiagnostics;
                SetInspectorMode();
                RefreshDiagnostics();
            }) { name = "av-show-diagnostics" };
            toolbar.Add(_diagnosticsButton);
            var smoke = new Button(RunSmokeTest) { text = "Core smoke test" };
            smoke.AddToClassList("av-button");
            toolbar.Add(smoke);
            _resultLabel = new Label();
            _resultLabel.AddToClassList("av-result");
            toolbar.Add(_resultLabel);
            return toolbar;
        }

        private async void Scan()
        {
            if (_scans.IsRunning)
                return;

            if (!AnalyzerProvisioning.EnsureReadyForScan())
            {
                if (AnalyzerProvisioning.IsPending)
                {
                    _refresh.Queue(EditorApplication.timeSinceStartup);
                    UpdateScanButtons();
                }
                return;
            }

            _refresh.Clear();
            using var cancellation = _scans.Begin();
            var stopwatch = Stopwatch.StartNew();
            UpdateScanButtons();
            try
            {
                _statusLabel.text = "Capturing Editor compilation context…";
                var request = UnityCompilationContext.Capture();
                var executable = RoslynWorker.ExecutablePath(request.ProjectRoot);
                _statusLabel.text = "Analyzing Assets…";
                var snapshot = await Task.Run(() => RoslynWorker.Analyze(request, executable, cancellation.Token),
                    cancellation.Token);
                if (_scans.IsCurrent(cancellation))
                {
                    _lastScanMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
                    _refreshAfterReload = true;
                    _scanError = null;
                    DisplaySnapshot(snapshot);
                }
            }
            catch (Exception exception)
            {
                if (_scans.IsCurrent(cancellation))
                {
                    _scanError = exception.Message;
                    _statusLabel.text = _snapshot == null ? $"Scan failed. {_scanError}" : $"Stale scan. {_scanError}";
                }
            }
            finally
            {
                if (_scans.Finish(cancellation))
                    UpdateScanButtons();
            }
        }

        private void CancelScan()
        {
            var queued = _refresh.IsPending;
            _refresh.Clear();
            if (!_scans.Cancel() && !queued)
                return;
            _scanError = "Scan canceled.";
            _statusLabel.text = _snapshot == null ? _scanError : $"Stale scan. {_scanError}";
            UpdateScanButtons();
        }

        private void UpdateScanButtons()
        {
            _scanButton.SetEnabled(!_scans.IsRunning && AnalyzerProvisioning.IsReady);
            _cancelScanButton.SetEnabled(_scans.IsRunning || _refresh.IsPending);
        }

        private void UpdateAnalyzerSetup()
        {
            if (_analyzerSetupLabel == null)
                return;

            var ready = AnalyzerProvisioning.IsReady;
            _analyzerSetupLabel.text = AnalyzerProvisioning.Status;
            _analyzerSetupLabel.style.display = ready ? DisplayStyle.None : DisplayStyle.Flex;
            _statusLabel.style.display = ready || _snapshot != null ? DisplayStyle.Flex : DisplayStyle.None;
            _retryAnalyzerButton.style.display = !ready && !AnalyzerProvisioning.IsPending
                ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateScanButtons();
        }

        private void OnEnable()
        {
            _layout = GraphWindowPreferences.instance.Layout;
            _rememberPositions = GraphWindowPreferences.instance.RememberPositions;
            _query.GroupDepth = GraphWindowPreferences.instance.GroupDepth;
            AnalyzerProvisioning.Changed += UpdateAnalyzerSetup;
            EditorApplication.projectChanged += QueueRefresh;
            CompilationPipeline.compilationFinished += CompilationFinished;
            EditorApplication.update += RefreshWhenReady;
            if (_refreshAfterReload)
                _refresh.Queue(EditorApplication.timeSinceStartup);
        }

        private void CompilationFinished(object context) => QueueRefresh();

        private void QueueRefresh()
        {
            if (_snapshot == null && !_scans.IsRunning)
                return;
            _refresh.Queue(EditorApplication.timeSinceStartup);
            _scans.Cancel();
            UpdateScanButtons();
            _scanError = "Project inputs changed. Refresh queued.";
            _statusLabel.text = _snapshot == null ? _scanError : $"Stale scan. {_scanError}";
        }

        private void RefreshWhenReady()
        {
            if (_refresh.TryTake(EditorApplication.timeSinceStartup,
                    _scanButton == null || _scans.IsRunning || !AnalyzerProvisioning.IsReady ||
                    EditorApplication.isCompiling || EditorApplication.isUpdating))
                Scan();
        }

        private void OnDisable()
        {
            AnalyzerProvisioning.Changed -= UpdateAnalyzerSetup;
            EditorApplication.projectChanged -= QueueRefresh;
            CompilationPipeline.compilationFinished -= CompilationFinished;
            EditorApplication.update -= RefreshWhenReady;
            _refresh.Clear();
            _scans.Cancel();
            SavePreferences();
        }

        private void DisplaySnapshot(AnalysisSnapshot snapshot)
        {
            var stopwatch = Stopwatch.StartNew();
            var showResultStatus = !_scans.IsRunning || !ReferenceEquals(snapshot, _snapshot);
            var projection = GraphProjection.Create(snapshot, _query);
            if (!ReferenceEquals(snapshot, _snapshot))
                _ruleSettings = null;
            _snapshot = snapshot;
            _projection = projection;
            _queryPanel.Show(projection, _navigation.Count > 0);
            RenderLayout();
            _lastGraphMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
            var hasNodes = projection.Nodes.Count > 0;
            _fitButton.SetEnabled(hasNodes);
            _layoutButton.SetEnabled(hasNodes);
            _exportButton.SetEnabled(true);
            _hintLabel.style.display = hasNodes ? DisplayStyle.None : DisplayStyle.Flex;
            _positionControls.style.display = hasNodes ? DisplayStyle.Flex : DisplayStyle.None;
            _legend.style.display = hasNodes && (_query.View == GraphViewKind.Assembly ||
                projection.Edges.Any(edge => edge.InferredOccurrenceCount > 0)) ? DisplayStyle.Flex : DisplayStyle.None;
            _hintLabel.text = "No nodes match this scope and filters.";
            RefreshDiagnostics();
            if (!showResultStatus)
                return;
            if (_scanError != null)
            {
                _statusLabel.text = $"Stale scan. {_scanError}";
                return;
            }
            var status = snapshot.IsPartial ? $"Partial scan · {snapshot.Diagnostics.Count} diagnostics" : "Scan ready";
            if (snapshot.ReusedAssemblyCount > 0)
                status += $" · {snapshot.ReusedAssemblyCount} assemblies reused";
            _statusLabel.text = $"{status} · {projection.Nodes.Count}/{projection.TotalNodeCount} nodes · " +
                $"{projection.Edges.Count}/{projection.TotalEdgeCount} edges · " +
                $"Scan {_lastScanMilliseconds:0} ms · Graph {_lastGraphMilliseconds:0.#} ms";
        }

        private void SetInspectorMode()
        {
            _diagnosticsButton.text = _showDiagnostics ? "Inspector" : "Diagnostics";
            _inspector.style.display = _showDiagnostics ? DisplayStyle.None : DisplayStyle.Flex;
            _diagnostics.style.display = _showDiagnostics ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void ShowExportMenu()
        {
            var menu = new GenericMenu();
            AddFormats("Visible graph", ExportScope.VisibleGraph);
            AddFormats("Whole snapshot", ExportScope.WholeSnapshot);
            menu.ShowAsContext();

            void AddFormats(string heading, ExportScope scope)
            {
                foreach (ExportFormat format in Enum.GetValues(typeof(ExportFormat)))
                {
                    var selection = format;
                    menu.AddItem(new GUIContent($"{heading}/{format}"), false, () => SaveExport(scope, selection));
                }
            }
        }

        private async void SaveExport(ExportScope scope, ExportFormat format)
        {
            if (_snapshot == null)
                return;
            var path = EditorUtility.SaveFilePanel("Export Architecture Visualizer", Application.dataPath,
                "architecture", GraphExporter.Extension(format));
            if (string.IsNullOrEmpty(path))
                return;

            var snapshot = _snapshot;
            var projection = _projection;
            var view = _query.View;
            try
            {
                await Task.Run(() => GraphExporter.Save(path, snapshot, projection, view, scope, format));
                if (this != null)
                    _statusLabel.text = $"Exported {Path.GetFileName(path)}";
            }
            catch (Exception exception)
            {
                if (this != null)
                    _statusLabel.text = $"Export failed. {exception.Message}";
            }
        }

        private void ReloadRules()
        {
            _ruleSettings = null;
            RefreshDiagnostics();
        }

        private void RefreshDiagnostics()
        {
            if (!_showDiagnostics)
                return;
            if (_snapshot == null)
            {
                _diagnostics.Show(null, null, null, Array.Empty<RuleViolation>());
                return;
            }

            _ruleSettings ??= ProjectRuleSettings.Load(Path.GetDirectoryName(Application.dataPath));
            var report = GraphDiagnostics.Analyze(_snapshot, _projection, _query.View, _diagnostics.Scope,
                _diagnostics.Threshold);
            _diagnostics.Show(_snapshot, report, _ruleSettings, RuleEvaluator.Evaluate(_snapshot, report, _ruleSettings.Rules));
        }

        private void RefreshProjection()
        {
            if (_snapshot == null)
                _queryPanel.Show(null, false);
            else
                DisplaySnapshot(_snapshot);
        }

        private void Focus(GraphNode node)
        {
            _query.FocusNodeId = node.Id;
            RefreshProjection();
        }

        private bool CanDrillGroup(GraphNode node) => node?.GroupPath != null && (_query.View switch
        {
            GraphViewKind.Folder => node.GroupPath != _query.FolderRoot || _query.GroupDepth == 0,
            GraphViewKind.Namespace => node.GroupPath != _query.NamespaceRoot || _query.GroupDepth == 0,
            _ => false
        });

        private void Drill(GraphNode node, GraphViewKind view)
        {
            _navigation.Push((_query.View, _query.FolderRoot, _query.NamespaceRoot, _query.GroupDepth,
                _query.FileScope, _query.TypeScope, _query.FocusNodeId));
            _query.FocusNodeId = null;
            _query.View = view;
            switch (view)
            {
                case GraphViewKind.Folder:
                    _query.FolderRoot = node.GroupPath;
                    _query.GroupDepth = Math.Max(1, _query.GroupDepth);
                    break;
                case GraphViewKind.Namespace:
                    _query.NamespaceRoot = node.GroupPath;
                    _query.GroupDepth = Math.Max(1, _query.GroupDepth);
                    break;
                case GraphViewKind.Script:
                    _query.FileScope = node.Files.Select(file => file.Id).ToArray();
                    _query.TypeScope = null;
                    break;
                case GraphViewKind.Class:
                    _query.TypeScope = node.Types.Select(type => type.Id).ToArray();
                    _query.FileScope = node.Files.Select(file => file.Id).ToArray();
                    break;
            }
            _viewMenu.SetValueWithoutNotify(view);
            RefreshProjection();
        }

        private void GoBack()
        {
            if (_navigation.Count == 0)
                return;
            var state = _navigation.Pop();
            _query.View = state.View;
            _query.FolderRoot = state.Folder;
            _query.NamespaceRoot = state.Namespace;
            _query.GroupDepth = state.Depth;
            _query.FileScope = state.Files;
            _query.TypeScope = state.Types;
            _query.FocusNodeId = state.Focus;
            _viewMenu.SetValueWithoutNotify(state.View);
            RefreshProjection();
        }

        private void ChangeLayout()
        {
            _layout = _layout switch
            {
                GraphLayoutPreset.LeftToRight => GraphLayoutPreset.TopToBottom,
                GraphLayoutPreset.TopToBottom => GraphLayoutPreset.Grid,
                _ => GraphLayoutPreset.LeftToRight
            };
            _layoutButton.text = LayoutLabel();
            SavePreferences();
            RenderLayout();
        }

        private string LayoutLabel() => _layout switch
        {
            GraphLayoutPreset.TopToBottom => "Top to bottom",
            GraphLayoutPreset.Grid => "Grid",
            _ => "Left to right"
        };

        private VisualElement BuildPositionControls()
        {
            _positionControls = new VisualElement();
            _positionControls.AddToClassList("av-position-controls");
            _positionControls.style.display = DisplayStyle.None;
            var remember = new Toggle("Remember positions") { name = "av-remember-positions", value = _rememberPositions };
            remember.RegisterValueChangedCallback(evt =>
            {
                _rememberPositions = evt.newValue;
                SavePreferences();
                RenderLayout();
            });
            _positionControls.Add(remember);
            _resetPositions = new Button(() =>
            {
                GraphWindowPreferences.instance.ResetPositions(_query.View, _layout);
                RenderLayout();
            }) { name = "av-reset-positions", text = "Reset positions" };
            _positionControls.Add(_resetPositions);
            return _positionControls;
        }

        private void SavePreferences() => GraphWindowPreferences.instance.Keep(_layout, _query.GroupDepth, _rememberPositions);

        private void RenderLayout()
        {
            if (_projection == null)
                return;
            var saved = _rememberPositions ? GraphWindowPreferences.instance.ReadPositions(_query.View, _layout) : null;
            _canvas.SetGraph(_projection, _layout, saved);
            _resetPositions.SetEnabled(saved?.Count > 0);
        }

        private void OpenSource(SourceLocation location)
        {
            var asset = AssetDatabase.LoadMainAssetAtPath(location.AssetPath);
            var opened = asset != null && (asset is MonoScript
                ? AssetDatabase.OpenAsset(asset, location.Line, location.Column)
                : AssetDatabase.OpenAsset(asset));
            if (!opened)
                _statusLabel.text = $"Could not open {location}.";
        }

        private void RunSmokeTest()
        {
            var type = typeof(NodeKind);
            var valid = type.IsEnum && type.Assembly.GetName().Name == "ArchitectureVisualizer.Core";
            _resultLabel.text = valid ? "Core assembly reference: PASS" : "Core assembly reference: FAIL";
            _resultLabel.EnableInClassList("av-success", valid);
            _resultLabel.EnableInClassList("av-error", !valid);
        }
    }
}
