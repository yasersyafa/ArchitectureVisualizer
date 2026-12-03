using System;
using System.Collections.Generic;
using System.Linq;

namespace ArchitectureVisualizer.Core.Graph
{
    public sealed class DirectedGraph
    {
        private readonly Dictionary<string, HashSet<string>> _incoming;
        private readonly Dictionary<string, HashSet<string>> _outgoing;

        public IReadOnlyList<string> Nodes { get; }

        public DirectedGraph(IEnumerable<string> nodes, IEnumerable<(string Source, string Target)> links)
        {
            Nodes = Array.AsReadOnly(nodes.Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToArray());
            _incoming = Nodes.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
            _outgoing = Nodes.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
            foreach (var (source, target) in links)
            {
                if (_outgoing.TryGetValue(source, out var successors) && _incoming.TryGetValue(target, out var predecessors))
                {
                    successors.Add(target);
                    predecessors.Add(source);
                }
            }
        }

        public IEnumerable<string> Incoming(string node) => _incoming[node];
        public IEnumerable<string> Outgoing(string node) => _outgoing[node];

        public IReadOnlyList<IReadOnlyList<string>> StronglyConnectedComponents()
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var finished = new List<string>();
            foreach (var id in Nodes)
                Visit(id, _outgoing, visited, finished);

            visited.Clear();
            var components = new List<IReadOnlyList<string>>();
            for (var index = finished.Count - 1; index >= 0; index--)
            {
                var members = new List<string>();
                Visit(finished[index], _incoming, visited, members);
                if (members.Count == 0)
                    continue;
                members.Sort(StringComparer.Ordinal);
                components.Add(members.AsReadOnly());
            }
            return components.AsReadOnly();
        }

        private static void Visit(string start, Dictionary<string, HashSet<string>> adjacent,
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
                foreach (var next in adjacent[id])
                    pending.Push((next, false));
            }
        }
    }
}
