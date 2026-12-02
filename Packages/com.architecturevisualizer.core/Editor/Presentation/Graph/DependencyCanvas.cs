using System;
using System.Collections.Generic;
using System.Linq;
using ArchitectureVisualizer.Core.Graph;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace ArchitectureVisualizer.Editor.Graph
{
    internal sealed class DependencyCanvas : VisualElement
    {
        private const float NodeWidth = 188;
        private const float NodeHeight = 44;
        private const float Margin = 22;
        private static readonly Vector2 HalfNode = new(NodeWidth / 2, NodeHeight / 2);

        private readonly VisualElement _nodeLayer = new() { pickingMode = PickingMode.Ignore };
        private readonly Dictionary<string, Vector2> _positions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Label> _labels = new(StringComparer.Ordinal);
        private readonly HashSet<(string, string)> _edges = new();
        private GraphProjection _graph;
        private GraphNode _selectedNode;
        private GraphEdge _selectedEdge;
        private Vector2 _pan;
        private float _zoom = 1;
        private bool _pendingFit;
        private int _pointerId = -1;
        private string _dragNode;
        private Vector2 _previousPointer;

        public event Action<GraphNode, GraphEdge> SelectionChanged;
        public event Action<GraphNode> NodeActivated;
        public double LastEdgePaintMilliseconds { get; private set; } = -1;

        public DependencyCanvas()
        {
            name = "av-graph";
            AddToClassList("av-graph");
            _nodeLayer.style.position = Position.Absolute;
            _nodeLayer.style.left = 0;
            _nodeLayer.style.top = 0;
            _nodeLayer.style.transformOrigin = new TransformOrigin(0, 0, 0);
            Add(_nodeLayer);
            generateVisualContent += DrawEdges;
            RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (_pendingFit)
                    Fit();
            });
            RegisterCallback<WheelEvent>(Zoom);
            RegisterCallback<PointerDownEvent>(PointerDown);
            RegisterCallback<PointerMoveEvent>(PointerMove);
            RegisterCallback<PointerUpEvent>(PointerUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => ClearDrag());
        }

        public void SetGraph(GraphProjection graph, bool topToBottom)
        {
            if (_pointerId != -1)
                this.ReleasePointer(_pointerId);
            ClearDrag();
            var selectedId = _selectedNode?.Id;
            var previousEdge = _selectedEdge;
            _graph = graph;
            _positions.Clear();
            _labels.Clear();
            _edges.Clear();
            _nodeLayer.Clear();
            foreach (var edge in graph.Edges)
                _edges.Add((edge.SourceId, edge.TargetId));
            var layout = GraphLayout.Compute(graph, topToBottom);
            foreach (var node in graph.Nodes)
            {
                var label = new Label(node.Label) { tooltip = node.Detail, pickingMode = PickingMode.Ignore };
                label.AddToClassList("av-node");
                label.EnableInClassList("av-node-boundary", node.IsBoundary);
                label.style.width = NodeWidth;
                label.style.height = NodeHeight;
                _nodeLayer.Add(label);
                _labels.Add(node.Id, label);
                MoveNode(node.Id, new Vector2(layout[node.Id].X, layout[node.Id].Y));
            }

            var nextNode = graph.Nodes.FirstOrDefault(node => node.Id == selectedId);
            var nextEdge = previousEdge == null ? null : graph.Edges.FirstOrDefault(edge =>
                edge.SourceId == previousEdge.SourceId && edge.TargetId == previousEdge.TargetId);
            Select(nextNode, nextEdge);
            Fit();
        }

        public void Select(GraphNode node, GraphEdge edge)
        {
            if (_selectedNode != null && _labels.TryGetValue(_selectedNode.Id, out var previous))
                previous.RemoveFromClassList("av-node-selected");
            _selectedNode = node;
            _selectedEdge = edge;
            if (node != null)
                _labels[node.Id].AddToClassList("av-node-selected");
            MarkDirtyRepaint();
            SelectionChanged?.Invoke(node, edge);
        }

        public void Fit()
        {
            if (_positions.Count == 0)
                return;
            if (contentRect.width <= Margin * 2 || contentRect.height <= Margin * 2)
            {
                _pendingFit = true;
                return;
            }

            _pendingFit = false;
            var min = new Vector2(_positions.Values.Min(point => point.x), _positions.Values.Min(point => point.y));
            var max = new Vector2(_positions.Values.Max(point => point.x) + NodeWidth,
                _positions.Values.Max(point => point.y) + NodeHeight);
            var size = max - min;
            _zoom = Mathf.Min(1, Mathf.Min((contentRect.width - Margin * 2) / size.x,
                (contentRect.height - Margin * 2) / size.y));
            _pan = contentRect.center - (min + size / 2) * _zoom;
            UpdateViewport();
        }

        private void MoveNode(string id, Vector2 position)
        {
            _positions[id] = position;
            var label = _labels[id];
            label.style.left = position.x;
            label.style.top = position.y;
        }

        private void UpdateViewport()
        {
            _nodeLayer.style.translate = new Translate(_pan.x, _pan.y);
            _nodeLayer.style.scale = new Scale(new Vector3(_zoom, _zoom, 1));
            MarkDirtyRepaint();
        }

        private void Zoom(WheelEvent evt)
        {
            if (_positions.Count == 0)
                return;
            var cursor = this.WorldToLocal(evt.mousePosition);
            var anchor = (cursor - _pan) / _zoom;
            _zoom = Mathf.Clamp(_zoom * Mathf.Exp(-evt.delta.y * 0.075f), Mathf.Min(_zoom, 0.04f), 3);
            _pan = cursor - anchor * _zoom;
            UpdateViewport();
            evt.StopPropagation();
        }

        private void PointerDown(PointerDownEvent evt)
        {
            if (_graph == null || _pointerId != -1 || evt.button > 2)
                return;
            _previousPointer = this.WorldToLocal((Vector2)evt.position);
            if (evt.button == 0)
            {
                var world = (_previousPointer - _pan) / _zoom;
                var node = _graph.Nodes.Reverse().FirstOrDefault(item =>
                    new Rect(_positions[item.Id], HalfNode * 2).Contains(world));
                if (node != null)
                {
                    Select(node, null);
                    if (evt.clickCount > 1)
                    {
                        NodeActivated?.Invoke(node);
                        evt.StopPropagation();
                        return;
                    }
                    _dragNode = node.Id;
                }
                else
                {
                    Select(null, FindEdge(_previousPointer));
                }
            }

            _pointerId = evt.pointerId;
            this.CapturePointer(_pointerId);
            evt.StopPropagation();
        }

        private void PointerMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != _pointerId)
                return;
            var local = this.WorldToLocal((Vector2)evt.position);
            var delta = local - _previousPointer;
            _previousPointer = local;
            if (_dragNode == null)
            {
                _pan += delta;
                UpdateViewport();
            }
            else
            {
                MoveNode(_dragNode, _positions[_dragNode] + delta / _zoom);
                MarkDirtyRepaint();
            }
            evt.StopPropagation();
        }

        private void PointerUp(PointerUpEvent evt)
        {
            if (evt.pointerId != _pointerId)
                return;
            this.ReleasePointer(_pointerId);
            ClearDrag();
            evt.StopPropagation();
        }

        private void ClearDrag()
        {
            _pointerId = -1;
            _dragNode = null;
        }

        private GraphEdge FindEdge(Vector2 point)
        {
            GraphEdge closest = null;
            var bestDistance = 7f;
            foreach (var edge in _graph.Edges)
            {
                if (!TryGetRoute(edge, out var route))
                    continue;
                var distance = route.DistanceTo(point);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    closest = edge;
                }
            }
            return closest;
        }

        private bool TryGetRoute(GraphEdge edge, out EdgeRoute route)
        {
            if (edge.IsInternal)
            {
                var corner = _positions[edge.SourceId] + new Vector2(NodeWidth, 0);
                var start = (corner + new Vector2(0, 10)) * _zoom + _pan;
                var end = (corner + new Vector2(0, NodeHeight - 10)) * _zoom + _pan;
                var outset = Vector2.right * Mathf.Max(10, 22 * _zoom);
                route = new EdgeRoute(start, end, start + outset, end + outset, true);
                return true;
            }

            var from = _positions[edge.SourceId] + HalfNode;
            var to = _positions[edge.TargetId] + HalfNode;
            var delta = to - from;
            var direction = delta.normalized;
            var offset = _edges.Contains((edge.TargetId, edge.SourceId))
                ? new Vector2(-direction.y, direction.x) * 8 : Vector2.zero;
            var fromInset = Inset(direction, offset);
            var toInset = Inset(-direction, offset);
            if (delta.magnitude <= fromInset + toInset)
            {
                route = default;
                return false;
            }

            var source = (from + offset + direction * fromInset) * _zoom + _pan;
            var target = (to + offset - direction * toInset) * _zoom + _pan;
            route = new EdgeRoute(source, target, source, target, false);
            return true;
        }

        private static float Inset(Vector2 direction, Vector2 offset) =>
            Mathf.Min((HalfNode.x - Mathf.Sign(direction.x) * offset.x) / Mathf.Abs(direction.x),
                (HalfNode.y - Mathf.Sign(direction.y) * offset.y) / Mathf.Abs(direction.y));

        private void DrawEdges(MeshGenerationContext context)
        {
            if (_graph == null)
                return;
            var started = Stopwatch.GetTimestamp();
            var painter = context.painter2D;
            foreach (var edge in _graph.Edges)
            {
                if (!TryGetRoute(edge, out var route))
                    continue;
                if (!route.Bounds.Overlaps(contentRect))
                    continue;

                var selected = edge == _selectedEdge;
                var outgoing = edge.SourceId == _selectedNode?.Id;
                var incoming = edge.TargetId == _selectedNode?.Id;
                painter.strokeColor = selected || outgoing ? new Color(0.88f, 0.55f, 0.18f)
                    : incoming ? new Color(0.24f, 0.61f, 0.92f)
                    : EditorGUIUtility.isProSkin ? new Color(0.65f, 0.68f, 0.72f) : new Color(0.30f, 0.35f, 0.44f);
                painter.lineWidth = selected || outgoing || incoming ? 2.6f : 1.5f;
                var dashed = edge.DeclaredReferences.Count > 0 && edge.OccurrenceCount == 0;
                painter.BeginPath();
                if (route.IsLoop)
                {
                    DrawSegment(painter, route.Start, route.BendStart, dashed);
                    DrawSegment(painter, route.BendStart, route.BendEnd, dashed);
                }
                var lastStart = route.IsLoop ? route.BendEnd : route.Start;
                DrawSegment(painter, lastStart, route.End, dashed);
                DrawArrow(painter, lastStart, route.End);
                painter.Stroke();
            }
            LastEdgePaintMilliseconds = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
        }

        private static void DrawSegment(Painter2D painter, Vector2 start, Vector2 end, bool dashed)
        {
            if (!dashed)
            {
                painter.MoveTo(start);
                painter.LineTo(end);
                return;
            }

            var length = Vector2.Distance(start, end);
            var direction = (end - start).normalized;
            var dash = Mathf.Max(6, length / 80);
            for (float distance = 0; distance < length; distance += dash * 1.65f)
            {
                painter.MoveTo(start + direction * distance);
                painter.LineTo(start + direction * Mathf.Min(length, distance + dash));
            }
        }

        private static void DrawArrow(Painter2D painter, Vector2 start, Vector2 end)
        {
            var direction = (end - start).normalized;
            var perpendicular = new Vector2(-direction.y, direction.x);
            var length = Mathf.Min(10, (end - start).magnitude * 0.45f);
            var arrowBase = end - direction * length;
            painter.MoveTo(arrowBase + perpendicular * (length * 0.5f));
            painter.LineTo(end);
            painter.LineTo(arrowBase - perpendicular * (length * 0.5f));
        }

        private readonly struct EdgeRoute
        {
            public readonly Vector2 Start;
            public readonly Vector2 End;
            public readonly Vector2 BendStart;
            public readonly Vector2 BendEnd;
            public readonly bool IsLoop;

            public EdgeRoute(Vector2 start, Vector2 end, Vector2 bendStart, Vector2 bendEnd, bool isLoop)
            {
                Start = start;
                End = end;
                BendStart = bendStart;
                BendEnd = bendEnd;
                IsLoop = isLoop;
            }

            public Rect Bounds
            {
                get
                {
                    var min = Vector2.Min(Vector2.Min(Start, End), Vector2.Min(BendStart, BendEnd)) - Vector2.one * 12;
                    var max = Vector2.Max(Vector2.Max(Start, End), Vector2.Max(BendStart, BendEnd)) + Vector2.one * 12;
                    return new Rect(min, max - min);
                }
            }

            public float DistanceTo(Vector2 point)
            {
                if (!IsLoop)
                    return Distance(point, Start, End);
                return Mathf.Min(Distance(point, Start, BendStart),
                    Mathf.Min(Distance(point, BendStart, BendEnd), Distance(point, BendEnd, End)));
            }

            private static float Distance(Vector2 point, Vector2 start, Vector2 end)
            {
                var segment = end - start;
                var distance = segment.sqrMagnitude;
                var t = distance > 0 ? Mathf.Clamp01(Vector2.Dot(point - start, segment) / distance) : 0;
                return Vector2.Distance(point, start + segment * t);
            }
        }
    }
}
