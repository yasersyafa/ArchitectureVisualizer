using UnityEngine;

namespace ArchitectureVisualizer.Core.Enums
{
    /// <summary>
    /// Represents the kind of a type in the dependency graph.
    /// </summary>
    public enum NodeKind
    {
        Unknown = 0,
        Class = 1,
        Interface = 2,
        Struct = 3,
        Enum = 4,
        Delegate = 5,
    }
}
