using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace ArchitectureVisualizer.Analysis.Pipeline
{
    [InitializeOnLoad]
    public static class AnalyzerProvisioning
    {
        private const string PackageName = "com.architecturevisualizer.core";
        private static readonly CancellationTokenSource Lifetime = new();
        private static bool _queued = true;
        private static Task<bool> _publish;

        public static bool IsPending => _queued || _publish != null;
        public static bool IsReady { get; private set; }
        public static string Status { get; private set; } = "Preparing the Architecture Visualizer analyzer…";
        public static event Action Changed;

        static AnalyzerProvisioning()
        {
            Events.registeredPackages += PackagesChanged;
            EditorApplication.update += Update;
            AssemblyReloadEvents.beforeAssemblyReload += Lifetime.Cancel;
            EditorApplication.quitting += Lifetime.Cancel;
        }

        private static void PackagesChanged(PackageRegistrationEventArgs changes)
        {
            if (changes.added.Concat(changes.changedTo).Any(package => package.name == PackageName))
                Queue();
        }

        private static void Queue()
        {
            _queued = true;
            Status = "Preparing the Architecture Visualizer analyzer…";
            Changed?.Invoke();
        }

        private static void Update()
        {
            if (_publish != null)
            {
                if (!_publish.IsCompleted)
                    return;

                var completed = _publish;
                _publish = null;
                if (completed.IsFaulted)
                    Fail(completed.Exception.GetBaseException());
                else if (completed.Status == TaskStatus.RanToCompletion)
                {
                    IsReady = true;
                    Status = "Analyzer ready.";
                    if (completed.Result)
                        Debug.Log("Architecture Visualizer: analyzer publish completed.");
                    Changed?.Invoke();
                }
            }

            if (!_queued || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            _queued = false;
            try
            {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(AnalyzerProvisioning).Assembly);
                if (string.IsNullOrEmpty(package?.resolvedPath))
                    throw new DirectoryNotFoundException("Package Manager could not locate the installed analyzer source.");
                var projectRoot = Path.GetDirectoryName(Application.dataPath);
                var packageRoot = package.resolvedPath;
                var version = package.version;
                _publish = Task.Run(() => AnalyzerPublisher.EnsurePublished(projectRoot, packageRoot, version,
                    Lifetime.Token), Lifetime.Token);
                Status = "Preparing the Architecture Visualizer analyzer…";
                Changed?.Invoke();
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        private static void Fail(Exception exception)
        {
            IsReady = false;
            Status = "Analyzer setup failed. Check the Console for details.";
            Debug.LogWarning($"Architecture Visualizer: analyzer setup failed. {exception.Message}");
            Changed?.Invoke();
        }
    }
}
