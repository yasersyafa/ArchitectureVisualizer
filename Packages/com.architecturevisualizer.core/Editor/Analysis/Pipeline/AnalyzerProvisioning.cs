using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace ArchitectureVisualizer.Analysis.Pipeline
{
    [InitializeOnLoad]
    public static class AnalyzerProvisioning
    {
        private const string PackageName = "com.architecturevisualizer.core";
        private const string PendingStatus = "Preparing the Architecture Visualizer analyzer…";
        private const string RetryMenu = "Tools/Architecture Visualizer/Retry Analyzer Setup";
        private const string ManualMenu = "Tools/Architecture Visualizer/Use Manually Published Analyzer";
        private static readonly CancellationTokenSource Lifetime = new();
        private static bool _queued = true;
        private static bool _useManualOutput;
        private static string _publishingPackage;
        private static Task<bool> _publish;

        public static bool IsPending => _queued || _publish != null;
        public static bool IsReady { get; private set; }
        public static string Status { get; private set; } = PendingStatus;
        public static event Action Changed;

        static AnalyzerProvisioning()
        {
            Events.registeredPackages += PackagesChanged;
            EditorApplication.update += Update;
            AssemblyReloadEvents.beforeAssemblyReload += Lifetime.Cancel;
            EditorApplication.quitting += Lifetime.Cancel;
        }

        [MenuItem(RetryMenu)]
        public static void Retry()
        {
            if (!IsPending)
                Queue();
        }

        [MenuItem(ManualMenu)]
        private static void UseManualOutput()
        {
            if (!IsPending)
                Queue(useManualOutput: true);
        }

        [MenuItem(RetryMenu, true)]
        [MenuItem(ManualMenu, true)]
        private static bool CanStartSetup() => !IsPending;

        public static bool EnsureReadyForScan()
        {
            if (IsPending || !IsReady)
                return false;

            if (AnalyzerPublisher.HasProvisionedOutput(RoslynWorker.ExecutablePath(ProjectRoot())))
                return true;

            Queue();
            return false;
        }

        private static string ProjectRoot() => Path.GetDirectoryName(Application.dataPath);

        private static void PackagesChanged(PackageRegistrationEventArgs changes)
        {
            var updated = changes.added.Concat(changes.changedTo).FirstOrDefault(package => package.name == PackageName);
            if (updated != null && (_publish == null || _publishingPackage != PackageIdentity(updated)))
                Queue();
        }

        private static string PackageIdentity(PackageInfo package) =>
            $"{package.packageId}\n{package.resolvedPath}\n{package.version}";

        private static void Queue(bool useManualOutput = false)
        {
            _queued = true;
            _useManualOutput = useManualOutput;
            IsReady = false;
            Status = PendingStatus;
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
                _publishingPackage = null;
                if (completed.IsFaulted)
                    Fail(completed.Exception.GetBaseException());
                else if (completed.Status == TaskStatus.RanToCompletion)
                {
                    IsReady = !_queued;
                    Status = _queued ? PendingStatus : "Analyzer ready.";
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
                var package = PackageInfo.FindForAssembly(typeof(AnalyzerProvisioning).Assembly);
                if (string.IsNullOrEmpty(package?.resolvedPath))
                    throw new DirectoryNotFoundException("Package Manager could not locate the installed analyzer source.");
                var projectRoot = ProjectRoot();
                var packageRoot = package.resolvedPath;
                var version = package.version;
                var useManualOutput = _useManualOutput;
                _publishingPackage = PackageIdentity(package);
                _publish = Task.Run(() => AnalyzerPublisher.EnsurePublished(projectRoot, packageRoot, version,
                    useManualOutput, Lifetime.Token), Lifetime.Token);
                Status = PendingStatus;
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
            Status = _queued ? PendingStatus : "Analyzer setup failed. Check the Console for details.";
            Debug.LogWarning($"Architecture Visualizer: analyzer setup failed. {exception.Message}\n" +
                "Automatic setup requires a .NET 8 or later SDK, the .NET 8 runtime, and Roslyn package restore. " +
                $"Use {RetryMenu} after fixing the issue, or follow the manual setup in the package README.");
            Changed?.Invoke();
        }
    }
}
