using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;

namespace ArchitectureVisualizer.Metrics.Calculators
{
    public readonly struct Coupling
    {
        public int Ca { get; }
        public int Ce { get; }
        public double? Instability => Ca + Ce == 0 ? null : (double)Ce / (Ca + Ce);
        public bool IsIsolated => Ca == 0 && Ce == 0;

        public Coupling(int incoming, int outgoing)
        {
            Ca = incoming;
            Ce = outgoing;
        }

        public bool ReachesThreshold(int threshold) => threshold > 0 && (Ca >= threshold || Ce >= threshold);
    }

    public static class CouplingMetrics
    {
        public static IReadOnlyDictionary<string, Coupling> Measure(DirectedGraph graph)
        {
            return new ReadOnlyDictionary<string, Coupling>(graph.Nodes.ToDictionary(id => id,
                id => new Coupling(graph.Incoming(id).Count(from => from != id),
                    graph.Outgoing(id).Count(to => to != id)), StringComparer.Ordinal));
        }
    }
}
