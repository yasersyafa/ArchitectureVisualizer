using System;
using System.Collections.Generic;
using ArchitectureVisualizer.Core.Models;

namespace ArchitectureVisualizer.Core.Graph
{
    public enum GraphViewKind { Script, Class, Folder, Namespace, Assembly }
    public enum AssemblyVisibility { All, Editor, Runtime }
    public enum DependencyConfidence { All, Confirmed, Unresolved, Inferred }
    public enum TraversalDirection { Both, Incoming, Outgoing }

    public sealed class GraphQuery
    {
        public GraphViewKind View { get; set; }
        public string FolderRoot { get; set; } = "Assets";
        public int GroupDepth { get; set; } = 1;
        public string NamespaceRoot { get; set; }
        public string Search { get; set; }
        public IReadOnlyCollection<string> ExcludedPaths { get; set; } = Array.Empty<string>();
        public IReadOnlyCollection<string> FileScope { get; set; }
        public IReadOnlyCollection<string> TypeScope { get; set; }
        public DependencyKind? Kind { get; set; }
        public AssemblyVisibility AssemblyVisibility { get; set; }
        public DependencyConfidence Confidence { get; set; }
        public bool ShowBoundary { get; set; }
        public bool ShowInternal { get; set; }
        public string FocusNodeId { get; set; }
        public TraversalDirection Direction { get; set; }
        public int TraversalDepth { get; set; } = 1;
    }
}
