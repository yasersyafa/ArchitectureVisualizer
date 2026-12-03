using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using ArchitectureVisualizer.Analysis.Discovery;
using ArchitectureVisualizer.Analysis.Pipeline;
using ArchitectureVisualizer.Core.Graph;
using ArchitectureVisualizer.Editor.Graph;
using UnityEngine;
using Debug = UnityEngine.Debug;

// Copy into the scratch package's Editor/Presentation/Graph folder for this probe.
internal static class PerformanceProbe
{
    public static void Run()
    {
        var clock = Stopwatch.StartNew();
        var request = UnityCompilationContext.Capture();
        var captureMs = clock.Elapsed.TotalMilliseconds;
        var executable = RoslynWorker.ExecutablePath(request.ProjectRoot);
        clock.Restart();
        var cold = RoslynWorker.Analyze(request, executable, CancellationToken.None);
        var coldMs = clock.Elapsed.TotalMilliseconds;
        clock.Restart();
        var warm = RoslynWorker.Analyze(request, executable, CancellationToken.None);
        var warmMs = clock.Elapsed.TotalMilliseconds;
        if (cold.Files.Count != 2 || cold.ReusedAssemblyCount != 0 || warm.ReusedAssemblyCount != request.Assemblies.Length ||
            warm.InputFingerprint != cold.InputFingerprint)
        {
            throw new InvalidOperationException("Expected the two original Assets scripts, a cold scan and full warm reuse.");
        }

        var canvas = new DependencyCanvas();
        clock.Restart();
        var graph = GraphProjection.Create(cold, GraphViewKind.Script);
        canvas.SetGraph(graph, GraphLayoutPreset.LeftToRight);
        var firstGraphMs = clock.Elapsed.TotalMilliseconds;
        clock.Restart();
        for (var index = 0; index < 10; index++)
            canvas.SetGraph(GraphProjection.Create(warm, GraphViewKind.Script), GraphLayoutPreset.LeftToRight);
        var meanGraphMs = clock.Elapsed.TotalMilliseconds / 10;
        Debug.Log(string.Format(CultureInfo.InvariantCulture,
            "AV PERF: {0} scripts, {1} assemblies, {2} nodes, {3} edges; " +
            "capture {4:0.00} ms, cold worker {5:0.00} ms, warm worker {6:0.00} ms, " +
            "first graph {7:0.00} ms, subsequent graph mean {8:0.00} ms (10 runs)",
            cold.Files.Count, request.Assemblies.Length, graph.Nodes.Count, graph.Edges.Count,
            captureMs, coldMs, warmMs, firstGraphMs, meanGraphMs));
    }
}
