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
            var ids = graph.Nodes.Select(node => node.Id).ToArray();
            var outgoing = ids.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
            var incoming = ids.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
            foreach (var edge in graph.Edges)
            {
                outgoing[edge.SourceId].Add(edge.TargetId);
                incoming[edge.TargetId].Add(edge.SourceId);
            }

            var visited = new HashSet<string>(StringComparer.Ordinal);
            var finished = new List<string>();
            foreach (var id in ids)
                DepthFirst(id, outgoing, visited, finished);

            visited.Clear();
            var components = new List<List<string>>();
            var componentByNode = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var index = finished.Count - 1; index >= 0; index--)
            {
                var members = new List<string>();
                DepthFirst(finished[index], incoming, visited, members);
                if (members.Count == 0)
                    continue;

                members.Sort(StringComparer.Ordinal);
                foreach (var member in members)
                    componentByNode.Add(member, components.Count);
                components.Add(members);
            }

            var layers = GetLayers(graph, components.Count, componentByNode);
            var rows = new Dictionary<string, int>(StringComparer.Ordinal);
            var positions = new Dictionary<string, GraphPoint>(StringComparer.Ordinal);
            var byLayer = Enumerable.Range(0, components.Count).GroupBy(component => layers[component])
                .OrderBy(group => group.Key);
            foreach (var group in byLayer)
            {
                var row = 0;
                var ordered = group.OrderBy(component => Barycenter(components[component], incoming, rows))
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

        private static void DepthFirst(string start, Dictionary<string, List<string>> adjacency,
            HashSet<string> visited, List<string> finished)
        {
            var pending = new Stack<(string Id, bool Exiting)>();
            pending.Push((start, false));
            while (pending.Count > 0)
            {
                var (id, exiting) = pending.Pop();
                if (exiting)
                {
                    finished.Add(id);
                    continue;
                }

                if (!visited.Add(id))
                    continue;
                pending.Push((id, true));
                foreach (var next in adjacency[id])
                    pending.Push((next, false));
            }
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

        private static double Barycenter(IEnumerable<string> component, Dictionary<string, List<string>> incoming,
            Dictionary<string, int> rows)
        {
            var predecessors = component.SelectMany(id => incoming[id]).Where(rows.ContainsKey).Distinct().ToArray();
            return predecessors.Length == 0 ? double.PositiveInfinity : predecessors.Average(id => rows[id]);
        }
    }
}
