using System;
using System.Threading;
using System.Threading.Tasks;
using ArchitectureVisualizer.Analysis.Discovery;
using ArchitectureVisualizer.Analysis.Pipeline;
using ArchitectureVisualizer.Core.Enums;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Core.Models;
using ArchitectureVisualizer.Editor.Graph;
using ArchitectureVisualizer.Editor.Views;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace ArchitectureVisualizer.Editor.Windows
{
    public sealed class ArchitectureVisualizerWindow : EditorWindow
    {
        private const string WindowTitle = "Architecture Visualizer";
        private const string StyleSheetPath =
            "Packages/com.architecturevisualizer.core/Editor/Presentation/Styles/ArchitectureVisualizer.uss";

        private AnalysisSnapshot _snapshot;
        private GraphProjection _projection;
        private GraphViewKind _view;
        private bool _topToBottom;
        private string _scanError;
        private CancellationTokenSource _scanCancellation;
        private DependencyCanvas _canvas;
        private DependencyInspector _inspector;
        private Button _scanButton;
        private Button _layoutButton;
        private Button _fitButton;
        private Label _hintLabel;
        private Label _resultLabel;
        private Label _statusLabel;

        [MenuItem("Tools/Architecture Visualizer/Open Window")]
        public static void OpenWindow()
        {
            var window = GetWindow<ArchitectureVisualizerWindow>();
            window.titleContent = new GUIContent(WindowTitle);
            window.minSize = new Vector2(620, 340);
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
            _inspector = new DependencyInspector(edge => _canvas.Select(null, edge), OpenSource);
            _canvas.SelectionChanged += (node, edge) => _inspector.Show(_projection, node, edge, _snapshot);
            _canvas.NodeActivated += node =>
            {
                if (node.Locations.Count > 0)
                    OpenSource(node.Locations[0]);
            };
            var content = new VisualElement();
            content.AddToClassList("av-content");
            content.Add(_canvas);
            content.Add(_inspector);
            _hintLabel = new Label("Scan Assets to build the dependency graph.") { pickingMode = PickingMode.Ignore };
            _hintLabel.AddToClassList("av-hint");
            content.Add(_hintLabel);
            _statusLabel = new Label("Ready");
            _statusLabel.name = "av-status";
            var status = new VisualElement();
            status.AddToClassList("av-status-bar");
            status.Add(_statusLabel);
            root.Add(CreateToolbar());
            root.Add(content);
            root.Add(status);
            _inspector.Show(null, null, null, null);
            if (_snapshot != null)
                DisplaySnapshot(_snapshot);
        }

        private VisualElement CreateToolbar()
        {
            var toolbar = new VisualElement();
            toolbar.AddToClassList("av-toolbar");
            _scanButton = new Button(Scan) { name = "av-scan", text = "Scan Assets" };
            _scanButton.SetEnabled(_scanCancellation == null);
            toolbar.Add(_scanButton);
            var view = new EnumField(_view) { name = "av-view", tooltip = "Graph view" };
            view.RegisterValueChangedCallback(evt =>
            {
                _view = (GraphViewKind)evt.newValue;
                if (_snapshot != null)
                    DisplaySnapshot(_snapshot);
            });
            toolbar.Add(view);
            _fitButton = new Button(_canvas.Fit) { name = "av-fit", text = "Fit" };
            _fitButton.SetEnabled(false);
            toolbar.Add(_fitButton);
            _layoutButton = new Button(ChangeLayout) { name = "av-layout", text = LayoutLabel() };
            _layoutButton.SetEnabled(false);
            toolbar.Add(_layoutButton);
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
            if (_scanCancellation != null)
                return;

            var cancellation = new CancellationTokenSource();
            _scanCancellation = cancellation;
            _scanButton.SetEnabled(false);
            try
            {
                _statusLabel.text = "Capturing Editor compilation context…";
                var request = UnityCompilationContext.Capture();
                var executable = RoslynWorker.ExecutablePath(request.ProjectRoot);
                _statusLabel.text = "Analyzing Assets…";
                var snapshot = await Task.Run(() => RoslynWorker.Analyze(request, executable, cancellation.Token),
                    cancellation.Token);
                if (_scanCancellation == cancellation)
                {
                    _scanError = null;
                    DisplaySnapshot(snapshot);
                }
            }
            catch (Exception exception)
            {
                if (_scanCancellation == cancellation && !cancellation.IsCancellationRequested)
                {
                    _scanError = exception.Message;
                    _statusLabel.text = _snapshot == null ? $"Scan failed. {_scanError}" : $"Stale scan. {_scanError}";
                }
            }
            finally
            {
                if (_scanCancellation == cancellation)
                {
                    _scanCancellation = null;
                    _scanButton.SetEnabled(true);
                }
                cancellation.Dispose();
            }
        }

        private void OnDisable()
        {
            _scanCancellation?.Cancel();
            _scanCancellation = null;
        }

        private void DisplaySnapshot(AnalysisSnapshot snapshot)
        {
            var showResultStatus = _scanCancellation == null || !ReferenceEquals(snapshot, _snapshot);
            var projection = GraphProjection.Create(snapshot, _view);
            _snapshot = snapshot;
            _projection = projection;
            _canvas.SetGraph(projection, _topToBottom);
            var hasNodes = projection.Nodes.Count > 0;
            _fitButton.SetEnabled(hasNodes);
            _layoutButton.SetEnabled(hasNodes);
            _hintLabel.style.display = hasNodes ? DisplayStyle.None : DisplayStyle.Flex;
            _hintLabel.text = _view == GraphViewKind.Script ? "No scripts found under Assets." : "No types found under Assets.";
            if (!showResultStatus)
                return;
            if (_scanError != null)
            {
                _statusLabel.text = $"Stale scan. {_scanError}";
                return;
            }
            var status = snapshot.IsPartial ? $"Partial scan · {snapshot.Diagnostics.Count} diagnostics" : "Scan ready";
            _statusLabel.text = $"{status} · {projection.Nodes.Count} nodes · {projection.Edges.Count} edges";
        }

        private void ChangeLayout()
        {
            _topToBottom = !_topToBottom;
            _layoutButton.text = LayoutLabel();
            _canvas.SetGraph(_projection, _topToBottom);
        }

        private string LayoutLabel() => _topToBottom ? "Top to bottom" : "Left to right";

        private void OpenSource(SourceLocation location)
        {
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(location.AssetPath);
            if (script == null || !AssetDatabase.OpenAsset(script, location.Line, location.Column))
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
