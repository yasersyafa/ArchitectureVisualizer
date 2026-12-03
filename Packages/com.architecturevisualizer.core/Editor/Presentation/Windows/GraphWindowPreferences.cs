using System;
using System.Collections.Generic;
using ArchitectureVisualizer.Core.Graph;
using UnityEditor;
using UnityEngine;

namespace ArchitectureVisualizer.Editor.Windows
{
    [FilePath("UserSettings/ArchitectureVisualizerWindow.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class GraphWindowPreferences : ScriptableSingleton<GraphWindowPreferences>
    {
        [SerializeField] private bool _topToBottom;
        [SerializeField] private bool _grid;
        [SerializeField] private int _groupDepth = 1;
        [SerializeField] private bool _rememberPositions;
        [SerializeField] private List<SavedPosition> _positions = new();

        public GraphLayoutPreset Layout => _grid ? GraphLayoutPreset.Grid :
            _topToBottom ? GraphLayoutPreset.TopToBottom : GraphLayoutPreset.LeftToRight;
        public int GroupDepth => Mathf.Clamp(_groupDepth, 0, 32);
        public bool RememberPositions => _rememberPositions;

        public void Keep(GraphLayoutPreset layout, int groupDepth, bool rememberPositions)
        {
            if (Layout == layout && _groupDepth == groupDepth && _rememberPositions == rememberPositions)
                return;
            _topToBottom = layout == GraphLayoutPreset.TopToBottom;
            _grid = layout == GraphLayoutPreset.Grid;
            _groupDepth = groupDepth;
            _rememberPositions = rememberPositions;
            Save(true);
        }

        public IReadOnlyDictionary<string, Vector2> ReadPositions(GraphViewKind view, GraphLayoutPreset layout)
        {
            var positions = new Dictionary<string, Vector2>(StringComparer.Ordinal);
            foreach (var item in _positions)
                if (item.View == view && item.Layout == layout && !string.IsNullOrEmpty(item.NodeId))
                    positions[item.NodeId] = item.Position;
            return positions;
        }

        public void SavePositions(GraphViewKind view, GraphLayoutPreset layout, IReadOnlyDictionary<string, Vector2> positions)
        {
            _positions.RemoveAll(item => item.View == view && item.Layout == layout && positions.ContainsKey(item.NodeId));
            foreach (var item in positions)
                _positions.Add(new SavedPosition { View = view, Layout = layout, NodeId = item.Key, Position = item.Value });
            Save(true);
        }

        public void ResetPositions(GraphViewKind view, GraphLayoutPreset layout)
        {
            if (_positions.RemoveAll(item => item.View == view && item.Layout == layout) != 0)
                Save(true);
        }

        [Serializable]
        private sealed class SavedPosition
        {
            public GraphViewKind View;
            public GraphLayoutPreset Layout;
            public string NodeId;
            public Vector2 Position;
        }
    }
}
