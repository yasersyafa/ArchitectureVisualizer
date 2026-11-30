using System;
using ArchitectureVisualizer.Core.Enums;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace ArchitectureVisualizer.Editor.Windows
{
    public sealed class ArchitectureVisualizerWindow : EditorWindow
    {
        private const string WindowTitle = "Architecture Visualizer";
        private const string PackageVersion = "1.0.0";
        private const string StyleSheetPath = "Packages/com.architecturevisualizer.core/" + "Editor/Presentation/Styles/ArchitectureVisualizer.uss";

        private Label _resultLabel, _statusLabel;

        [MenuItem("Tools/Architecture Visualizer/Open Window")]
        public static void OpenWindow()
        {
            var window = GetWindow<ArchitectureVisualizerWindow>();
            window.titleContent = new GUIContent(WindowTitle);

            window.minSize = new Vector2(480, 320);

            window.Show();
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;

            root.Clear();
            root.AddToClassList("av-root");

            LoadStyleSheet(root);
            root.Add(CreateHeader());
            root.Add(CreateContent());
            root.Add(CreateStatusBar());
        }

        private void LoadStyleSheet(VisualElement root)
        {
            var styleSheet =
                AssetDatabase.LoadAssetAtPath<StyleSheet>(
                    StyleSheetPath
                );

            if (styleSheet == null)
            {
                Debug.LogWarning(
                    "[Architecture Visualizer] " +
                    "Style sheet could not be loaded."
                );

                return;
            }

            if (!root.styleSheets.Contains(styleSheet))
            {
                root.styleSheets.Add(styleSheet);
            }
        }

        private VisualElement CreateHeader()
        {
            var header = new VisualElement();
            header.AddToClassList("av-header");

            var title = new Label(WindowTitle);
            title.AddToClassList("av-title");

            var version = new Label(
                $"Version {PackageVersion}"
            );

            version.AddToClassList("av-subtitle");

            header.Add(title);
            header.Add(version);

            return header;
        }

        private VisualElement CreateContent()
        {
            var content = new VisualElement();
            content.AddToClassList("av-content");

            var heading = new Label("Project Foundation");
            heading.AddToClassList("av-heading");

            var description = new Label(
                "Validate the editor and core assembly integration."
            );

            description.AddToClassList("av-description");

            var smokeTestButton = new Button(RunSmokeTest)
            {
                text = "Run Smoke Test"
            };

            smokeTestButton.AddToClassList("av-button");

            _resultLabel = new Label(
                "Smoke test has not been executed."
            );

            _resultLabel.AddToClassList("av-result");

            content.Add(heading);
            content.Add(description);
            content.Add(smokeTestButton);
            content.Add(_resultLabel);

            return content;
        }

        private VisualElement CreateStatusBar()
        {
            var statusBar = new VisualElement();
            statusBar.AddToClassList("av-status-bar");

            _statusLabel = new Label("Ready");

            var environmentLabel = new Label("Unity Editor");

            statusBar.Add(_statusLabel);
            statusBar.Add(environmentLabel);

            return statusBar;
        }

        private void RunSmokeTest()
        {
            try
            {
                var nodeKindType = typeof(NodeKind);
                var assemblyName =
                    nodeKindType.Assembly.GetName().Name;

                var isValid =
                    nodeKindType.IsEnum &&
                    assemblyName == "ArchitectureVisualizer.Core";

                if (!isValid)
                {
                    throw new InvalidOperationException(
                        "Unexpected Core assembly or type."
                    );
                }

                _resultLabel.text =
                    "Core assembly reference: PASS\n" +
                    $"Resolved type: {nodeKindType.FullName}";

                _resultLabel.RemoveFromClassList("av-error");
                _resultLabel.AddToClassList("av-success");

                _statusLabel.text = "Smoke test passed";

                Debug.Log(
                    "[Architecture Visualizer] " +
                    $"Smoke test passed. Assembly: {assemblyName}"
                );
            }
            catch (Exception exception)
            {
                _resultLabel.text =
                    $"Smoke test failed: {exception.Message}";

                _resultLabel.RemoveFromClassList("av-success");
                _resultLabel.AddToClassList("av-error");

                _statusLabel.text = "Smoke test failed";

                Debug.LogException(exception);
            }
        }
    }
}
