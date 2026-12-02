using System;
using ArchitectureVisualizer.Core.Models;
using UnityEngine.UIElements;

namespace ArchitectureVisualizer.Editor.Views
{
    internal sealed class SourceLocationButton : Button
    {
        public SourceLocationButton(SourceLocation location, Action<SourceLocation> open) : base(() => open(location))
        {
            name = "av-source";
            text = location.ToString();
            tooltip = text;
            userData = location;
            AddToClassList("av-source");
        }
    }
}
