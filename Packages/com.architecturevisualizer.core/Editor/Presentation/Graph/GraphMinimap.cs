using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace ArchitectureVisualizer.Editor.Graph
{
    internal sealed class GraphMinimap : VisualElement
    {
        private const float Padding = 6;
        private const int SampleLimit = 400;
        private readonly Action<Vector2> _recenter;
        private IReadOnlyDictionary<string, Vector2> _positions;
        private Rect _graphBounds;
        private Rect _viewport;
        private Vector2 _nodeSize;

        public GraphMinimap(Action<Vector2> recenter)
        {
            name = "av-minimap";
            tooltip = "Click the minimap to center the graph here.";
            AddToClassList("av-minimap");
            style.display = DisplayStyle.None;
            _recenter = recenter;
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(Click);
        }

        public void UpdateMap(IReadOnlyDictionary<string, Vector2> positions, Rect graphBounds, Rect viewport, Vector2 nodeSize)
        {
            _positions = positions;
            _graphBounds = graphBounds;
            _viewport = viewport;
            _nodeSize = nodeSize;
            style.display = positions.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            MarkDirtyRepaint();
        }

        private void Click(PointerDownEvent evt)
        {
            if (evt.button != 0 || !TryGetTransform(out var origin, out var scale))
                return;
            _recenter((this.WorldToLocal((Vector2)evt.position) - origin) / scale);
            evt.StopPropagation();
        }

        private bool TryGetTransform(out Vector2 origin, out float scale)
        {
            origin = default;
            scale = 0;
            if (_positions == null || _positions.Count == 0 || contentRect.width <= 2 * Padding || contentRect.height <= 2 * Padding)
                return false;

            var min = Vector2.Min(_graphBounds.min, _viewport.min);
            var max = Vector2.Max(_graphBounds.max, _viewport.max);
            var worldSize = max - min;
            scale = Mathf.Min((contentRect.width - 2 * Padding) / worldSize.x,
                (contentRect.height - 2 * Padding) / worldSize.y);
            origin = contentRect.center - (min + worldSize / 2) * scale;
            return scale > 0;
        }

        private void Draw(MeshGenerationContext context)
        {
            if (!TryGetTransform(out var origin, out var scale))
                return;

            var painter = context.painter2D;
            painter.fillColor = new Color(0.58f, 0.62f, 0.69f, 0.90f);
            var stride = Mathf.CeilToInt(_positions.Count / (float)SampleLimit);
            var index = 0;
            foreach (var position in _positions.Values)
            {
                if (index++ % stride != 0)
                    continue;
                MakeRectangle(painter, new Rect(position * scale + origin, Vector2.Max(Vector2.one, _nodeSize * scale)));
                painter.Fill();
            }

            MakeRectangle(painter, new Rect(_viewport.position * scale + origin, _viewport.size * scale));
            painter.fillColor = new Color(0.23f, 0.58f, 0.90f, 0.16f);
            painter.strokeColor = new Color(0.31f, 0.66f, 0.96f);
            painter.lineWidth = 1;
            painter.Fill();
            painter.Stroke();
        }

        private static void MakeRectangle(Painter2D painter, Rect bounds)
        {
            painter.BeginPath();
            painter.MoveTo(bounds.min);
            painter.LineTo(new Vector2(bounds.xMax, bounds.yMin));
            painter.LineTo(bounds.max);
            painter.LineTo(new Vector2(bounds.xMin, bounds.yMax));
            painter.ClosePath();
        }
    }
}
