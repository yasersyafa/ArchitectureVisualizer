using System.Collections.Generic;
using ArchitectureVisualizer.Core.Enums;
using ArchitectureVisualizer.Core.Models;

namespace ArchitectureVisualizer.Core.Interfaces
{
    public interface IAssemblyDiscoveryService
    {
        IReadOnlyList<AssemblyDescriptor> Discover(
            CompilationContext context
        );
    }
}
