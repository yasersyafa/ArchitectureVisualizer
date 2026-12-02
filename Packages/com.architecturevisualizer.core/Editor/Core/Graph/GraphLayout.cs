using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ArchitectureVisualizer.Core.Graph
{
    public readonly struct GraphPoint
    {
        public int X { get; }
        public int Y { get; }

        public GraphPoint(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    public static class GraphLayout
    {
        public static IReadOnlyDictionary<string, GraphPoint> Compute(GraphProjection graph, bool topToBottom = false)
        {
            var directed = new DirectedGraph(graph.Nodes.Select(node => node.Id),
                graph.Edges.Select(edge => (edge.SourceId, edge.TargetId)));
            var components = directed.StronglyConnectedComponents();
            var componentByNode = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var index = 0; index < components.Count; index++)
            {
                foreach (var member in components[index])
                    componentByNode.Add(member, index);
            }

            var layers = GetLayers(graph, components.Count, componentByNode);
            var rows = new Dictionary<string, int>(StringComparer.Ordinal);
            var positions = new Dictionary<string, GraphPoint>(StringComparer.Ordinal);
            var byLayer = Enumerable.Range(0, components.Count).GroupBy(component => layers[component])
                .OrderBy(group => group.Key);
            foreach (var group in byLayer)
            {
                var row = 0;
                var ordered = group.OrderBy(component => Barycenter(components[component], directed, rows))
                    .ThenBy(component => components[component][0], StringComparer.Ordinal);
                foreach (var component in ordered)
                {
                    foreach (var id in components[component])
                    {
                        rows.Add(id, row);
                        positions.Add(id, topToBottom
                            ? new GraphPoint(row * 254, group.Key * 96)
                            : new GraphPoint(group.Key * 254, row * 96));
                        row++;
                    }
                }
            }

            return new ReadOnlyDictionary<string, GraphPoint>(positions);
        }

        private static int[] GetLayers(GraphProjection graph, int count, Dictionary<string, int> componentByNode)
        {
            var links = Enumerable.Range(0, count).Select(_ => new HashSet<int>()).ToArray();
            var incomingCounts = new int[count];
            foreach (var edge in graph.Edges)
            {
                var from = componentByNode[edge.SourceId];
                var to = componentByNode[edge.TargetId];
                if (from != to && links[from].Add(to))
                    incomingCounts[to]++;
            }

            var ready = new SortedSet<int>(Enumerable.Range(0, count).Where(index => incomingCounts[index] == 0));
            var layers = new int[count];
            while (ready.Count > 0)
            {
                var current = ready.Min;
                ready.Remove(current);
                foreach (var next in links[current])
                {
                    layers[next] = Math.Max(layers[next], layers[current] + 1);
                    if (--incomingCounts[next] == 0)
                        ready.Add(next);
                }
            }

            return layers;
        }

        private static double Barycenter(IEnumerable<string> component, DirectedGraph directed,
            Dictionary<string, int> rows)
        {
            var predecessors = component.SelectMany(directed.Incoming).Where(rows.ContainsKey).Distinct().ToArray();
            return predecessors.Length == 0 ? double.PositiveInfinity : predecessors.Average(id => rows[id]);
        }
    }
}
