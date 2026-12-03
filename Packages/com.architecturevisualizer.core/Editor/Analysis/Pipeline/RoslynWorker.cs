using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using ArchitectureVisualizer.Core.Models;

namespace ArchitectureVisualizer.Analysis.Pipeline
{
    public static class RoslynWorker
    {
        public static string ExecutablePath(string projectRoot)
        {
            var fileName = Path.DirectorySeparatorChar == '\\'
                ? "ArchitectureVisualizer.Analyzer.exe"
                : "ArchitectureVisualizer.Analyzer";
            return Path.Combine(projectRoot, "Library", "ArchitectureVisualizer", "Analyzer", fileName);
        }

        public static AnalysisSnapshot Analyze(ScanRequest request, string executablePath, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!File.Exists(executablePath))
                throw new FileNotFoundException("Publish the Architecture Visualizer analyzer before scanning.", executablePath);

            using var process = Process.Start(new ProcessStartInfo(executablePath)
            {
                WorkingDirectory = request.ProjectRoot,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }) ?? throw new InvalidOperationException("The analyzer process could not be started.");
            using var cancel = token.Register(() => Stop(process));
            using var output = new MemoryStream();
            var readOutput = process.StandardOutput.BaseStream.CopyToAsync(output);
            var readError = process.StandardError.ReadToEndAsync();

            Exception writeError = null;
            try
            {
                using var input = process.StandardInput.BaseStream;
                ScanProtocol.Write(input, request);
            }
            catch (IOException exception)
            {
                writeError = exception;
            }

            process.WaitForExit();
            token.ThrowIfCancellationRequested();
            var error = readError.GetAwaiter().GetResult();
            readOutput.GetAwaiter().GetResult();
            if (process.ExitCode != 0 || writeError != null)
            {
                throw new InvalidOperationException($"The analyzer exited with code {process.ExitCode}. {error.Trim()}",
                    writeError);
            }

            output.Position = 0;
            var snapshot = ScanProtocol.Read<AnalysisSnapshot>(output);
            if (snapshot == null || snapshot.SchemaVersion != ScanRequest.CurrentSchemaVersion ||
                snapshot.ContextId != request.ContextId)
            {
                throw new InvalidDataException("The analyzer returned an incompatible scan response.");
            }

            return snapshot;
        }

        internal static void Stop(Process process)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill();
            }
            catch (InvalidOperationException)
            {
                // The process exited before Kill.
            }
            catch (Win32Exception) when (process.HasExited) { }
        }
    }
}
