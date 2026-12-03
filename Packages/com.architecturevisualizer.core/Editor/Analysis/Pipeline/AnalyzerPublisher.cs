using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using ArchitectureVisualizer.Core.Models;

namespace ArchitectureVisualizer.Analysis.Pipeline
{
    internal static class AnalyzerPublisher
    {
        private const string WorkerName = "ArchitectureVisualizer.Analyzer";
        private const string StampName = "provisioned.sha256";
        private const int PublishTimeoutMilliseconds = 300_000;

        internal static bool EnsurePublished(string projectRoot, string packageRoot, string version,
            CancellationToken token)
        {
            var executable = RoslynWorker.ExecutablePath(projectRoot);
            var output = Path.GetDirectoryName(executable);
            var setup = Path.GetDirectoryName(output);
            Directory.CreateDirectory(setup);
            using var publishLock = AcquireLock(setup, token);
            var backup = output + ".previous";
            if (!Directory.Exists(output) && Directory.Exists(backup))
                Directory.Move(backup, output);

            var source = Path.Combine(packageRoot, "Tools~", "Analyzer");
            var project = Path.Combine(source, WorkerName + ".csproj");
            var fingerprint = Fingerprint(packageRoot, version, source, project);
            var stamp = Path.Combine(output, StampName);
            if (HasOutput(output, Path.GetFileName(executable)) &&
                File.Exists(stamp) && File.ReadAllText(stamp) == fingerprint)
                return false;

            var build = Path.Combine(setup, "Build", Guid.NewGuid().ToString("N"));
            var stagedOutput = Path.Combine(build, "publish");
            Directory.CreateDirectory(build);
            try
            {
                Publish(project, build, stagedOutput, token);
                VerifyOutput(projectRoot, stagedOutput, token);
                if (Fingerprint(packageRoot, version, source, project) != fingerprint)
                    throw new InvalidOperationException("Analyzer sources changed during publishing. Retry analyzer setup.");
                File.WriteAllText(Path.Combine(stagedOutput, StampName), fingerprint);
                token.ThrowIfCancellationRequested();
                ReplaceOutput(stagedOutput, output, backup);
                return true;
            }
            finally
            {
                TryDelete(build);
            }
        }

        private static string Fingerprint(string packageRoot, string version, string source, string project)
        {
            var inputs = Directory.EnumerateFiles(source, "*.cs")
                .Append(project)
                .Append(Path.Combine(packageRoot, "Editor", "Core", "Models", "ScanRequest.cs"))
                .Append(Path.Combine(packageRoot, "Editor", "Core", "Models", "AnalysisSnapshot.cs"))
                .Append(Path.Combine(packageRoot, "Editor", "Core", "Enums", "NodeKind.cs"));
            using var sha = SHA256.Create();
            var identity = new StringBuilder()
                .AppendLine("1")
                .AppendLine(version)
                .AppendLine(RuntimeInformation.OSDescription)
                .AppendLine(RuntimeInformation.ProcessArchitecture.ToString());
            foreach (var input in inputs.OrderBy(path => path, StringComparer.Ordinal))
            {
                using var file = File.OpenRead(input);
                identity.Append(Path.GetFileName(input)).Append(' ').AppendLine(Hex(sha.ComputeHash(file)));
            }
            return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(identity.ToString())));
        }

        private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "");

        private static FileStream AcquireLock(string setup, CancellationToken token)
        {
            var path = Path.Combine(setup, "publish.lock");
            var wait = Stopwatch.StartNew();
            while (true)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    return new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
                }
                catch (IOException) when (wait.Elapsed.TotalSeconds < 10)
                {
                    token.WaitHandle.WaitOne(100);
                }
            }
        }

        private static void Publish(string project, string build, string output, CancellationToken token)
        {
            var dotnet = FindDotnet();
            var artifacts = Path.Combine(build, "artifacts");
            var start = new ProcessStartInfo(dotnet,
                $"publish {Quote(project)} -c Release --disable-build-servers --artifacts-path {Quote(artifacts)} -o {Quote(output)}")
            {
                WorkingDirectory = build,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            start.EnvironmentVariables["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
            token.ThrowIfCancellationRequested();
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start dotnet.");
            using var cancel = token.Register(() => RoslynWorker.Stop(process));
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(PublishTimeoutMilliseconds))
            {
                RoslynWorker.Stop(process);
                throw new TimeoutException("dotnet publish timed out after five minutes.");
            }
            token.ThrowIfCancellationRequested();
            var outputText = stdout.GetAwaiter().GetResult();
            var errorText = stderr.GetAwaiter().GetResult();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"dotnet publish exited with code {process.ExitCode}.\n" +
                                                    $"{outputText}\n{errorText}".Trim());
        }

        private static string FindDotnet()
        {
            var windows = Path.DirectorySeparatorChar == '\\';
            var executable = windows ? "dotnet.exe" : "dotnet";
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var defaults = windows
                ? new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet") }
                : new[] { "/usr/local/share/dotnet", "/usr/share/dotnet", "/opt/homebrew/bin", "/usr/local/bin" };
            var directories = path.Split(Path.PathSeparator)
                .Prepend(Environment.GetEnvironmentVariable("DOTNET_ROOT"))
                .Concat(defaults)
                .Append(Path.Combine(home, ".dotnet"));
            foreach (var directory in directories.Where(dir => !string.IsNullOrWhiteSpace(dir)))
            {
                if (!Path.IsPathRooted(directory))
                    continue;
                var candidate = Path.Combine(directory, executable);
                if (File.Exists(candidate))
                    return candidate;
            }
            throw new FileNotFoundException("dotnet was not found. Install the .NET 8 SDK and runtime.");
        }

        private static string Quote(string path) => "\"" + Regex.Replace(path, @"(\\*)""", "$1$1\\\"") + "\"";

        private static bool HasOutput(string directory, string appHost)
        {
            return new[] { appHost, WorkerName + ".dll", WorkerName + ".deps.json", WorkerName + ".runtimeconfig.json",
                    "Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll" }
                .All(file => new FileInfo(Path.Combine(directory, file)) is { Exists: true, Length: > 0 });
        }

        private static void VerifyOutput(string projectRoot, string directory, CancellationToken token)
        {
            var appHost = Path.GetFileName(RoslynWorker.ExecutablePath(projectRoot));
            if (!HasOutput(directory, appHost))
                throw new InvalidDataException("The analyzer publish output is incomplete.");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var request = new ScanRequest { ProjectRoot = projectRoot, ContextId = "analyzer-setup" };
            RoslynWorker.Analyze(request, Path.Combine(directory, appHost), timeout.Token);
        }

        private static void ReplaceOutput(string staged, string output, string backup)
        {
            if (Directory.Exists(output))
            {
                if (Directory.Exists(backup))
                    Directory.Delete(backup, recursive: true);
                Directory.Move(output, backup);
            }

            try
            {
                Directory.Move(staged, output);
            }
            catch
            {
                if (Directory.Exists(backup) && !Directory.Exists(output))
                    Directory.Move(backup, output);
                throw;
            }

            TryDelete(backup);
        }

        private static void TryDelete(string directory)
        {
            try
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, recursive: true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
