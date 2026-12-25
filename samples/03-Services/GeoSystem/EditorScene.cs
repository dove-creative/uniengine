using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Core;
using Node = BlackThunder.GeoSystem.Geometry.Planar.Node;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Samples.GeoSystem
{
    // A network that is edited with GDL. Drawing, dragging and deleting become sentences like those that are typed, so
    // all of it is in the same list and can be undone in the same way.
    internal class EditorScene : IDisposable
    {
        // Front --------------------
        public GdlEditor<Vector2> Editor { get; } = new(new PlanarGdlSpace());
        public LinearGeometricNetworkCreator<Vector2> Creator { get; }
        // It selects and moves while nothing is drawn.
        public GdlManipulator<Vector2> Hand { get; }
        public IReadOnlyList<INode<Vector2>> Points => _points;
        public IReadOnlyList<Segment> Lines => _lines;
        public bool IsDrawing => Creator.IsCreating;
        // Why the last sentence was not run, or null.
        public string Error { get; private set; }
        public event Action Changed;

        // Control
        public bool SnapsToGrid { get; set; } = true;

        // Internal
        private const float GridSize = 0.5f;
        private readonly List<INode<Vector2>> _points = new();
        private readonly List<Segment> _lines = new();
        private Detection<Vector2> _detection;


        // Content --------------------
        // Construction
        public EditorScene()
        {
            Creator = new LinearGeometricNetworkCreator<Vector2>(() => _detection, Editor);
            Hand = new GdlManipulator<Vector2>(Editor) { Snap = Snap };
            Editor.Selection = () => Hand.Selected;
            Editor.Added += Add;
            Editor.Removed += Remove;
            Editor.Changed += () => Changed?.Invoke();
            Hand.SelectionChanged += () => Changed?.Invoke();
            Creator.Begin();
        }

        private void Add(object thing)
        {
            if (thing is INode<Vector2> point) _points.Add(point);
            else if (thing is Segment line) _lines.Add(line);
        }

        private void Remove(object thing)
        {
            if (thing is INode<Vector2> point) _points.Remove(point);
            else if (thing is Segment line) _lines.Remove(line);
        }

        // Places --------------------
        // The nearest point counts first, and then the nearest line. Everywhere else is a free place.
        public Detection<Vector2> Detect(Vector2 position, float radius)
        {
            var point = _points.Where(each => Vector2.Distance(each.Position, position) <= radius)
                .OrderBy(each => Vector2.Distance(each.Position, position)).FirstOrDefault();
            if (point != null) return new Detection<Vector2>(point.Position, point);

            var places = _lines.Select(line => (Line: line, Place: FindNearest(line, position, radius)));
            var (nearest, place) = places.Where(each => each.Place != null)
                .OrderBy(each => Vector2.Distance(each.Place.Value, position)).FirstOrDefault();
            return nearest != null
                ? new Detection<Vector2>(place.Value, segment: nearest)
                : new Detection<Vector2>(Snap(position));
        }

        private static Vector2? FindNearest(Segment line, Vector2 position, float radius) =>
            line.TryGetLocation(position, out var location, epsilon: Math.Min(radius, line.Length * 0.9f))
                && line.TryGetPosition(location, out var place) ? place : null;

        public Vector2 Snap(Vector2 position) => !SnapsToGrid ? position : new Vector2(
            MathF.Round(position.X / GridSize) * GridSize, MathF.Round(position.Y / GridSize) * GridSize);

        // The handles of the curves are only there for the hand, because nothing can be drawn to them.
        private Detection<Vector2> DetectHandle(Vector2 position, float radius)
        {
            foreach (var line in _lines.Where(line => line.ShaperEntry != null))
            {
                var handle = line.ShaperEntry.Handles
                    .FirstOrDefault(each => Vector2.Distance(each.Position, position) <= radius);
                if (handle != null) return new Detection<Vector2>(handle.Position, segment: line, handle: handle);
            }

            return Detect(position, radius);
        }

        // The name that a point or line is called by in the sentences.
        public string GetName(object thing) =>
            Editor.Names.FirstOrDefault(name => Editor.Find(name) is { Count: 1 } things && things[0] == thing);

        // Drawing --------------------
        public void SetDrawing(bool isDrawing)
        {
            if (isDrawing) Creator.Begin();
            else Creator.Finish();
            Hand.Cancel();
            Hand.Select();
            Changed?.Invoke();
        }

        // Follows the pointer. With the special key a point in the middle of a line only gets attached to it.
        public void Point(Vector2 position, float radius, bool isAttaching)
        {
            _detection = Detect(position, radius);
            Creator.IsAttaching = isAttaching;
            Creator.Update();
            Changed?.Invoke();
        }

        public void Click(Vector2 position, float radius, bool isAttaching)
        {
            Point(position, radius, isAttaching);
            Try(() =>
            {
                if (!Creator.TryConfirm(out _)) Error = "여기에는 그릴 수 없습니다.";
            });

            // What is there now is what was drawn.
            Point(position, radius, isAttaching);
        }

        // Ends the way, so that the next click starts another one.
        public void EndWay()
        {
            if (Creator.AnchorNode != null) Creator.Cancel();
            Changed?.Invoke();
        }

        // Selecting and moving --------------------
        // The radius is how far beside something it can still be taken, and a click may move the pointer a part of it.
        public void Press(Vector2 position, float radius, bool isAdding)
        {
            Error = null;
            (Hand.IsAdding, Hand.DragDistance) = (isAdding, radius * 0.4f);
            Hand.Press(position, DetectHandle(position, radius));
            Changed?.Invoke();
        }

        public void Drag(Vector2 position)
        {
            Hand.Move(position);
            Changed?.Invoke();
        }

        public void Release()
        {
            Hand.Release();
            Error = Hand.Refusal;
            Changed?.Invoke();
        }

        public void CancelDrag()
        {
            if (Hand.Cancel()) Changed?.Invoke();
        }

        public void DropSelected(bool isSingle)
        {
            Hand.DropSelected(isSingle);
            Error = Hand.Refusal;
            Changed?.Invoke();
        }

        // Editing --------------------
        public bool Run(string text) => Try(() => Editor.Run(text));

        public void Undo() => Try(() =>
        {
            if (!Editor.Undo()) Error = "되돌릴 문장이 없습니다.";
        });

        private bool Try(Action action)
        {
            Error = null;
            try
            {
                action();
            }
            catch (Exception exception) when (exception is GdlException or InvalidOperationException)
            {
                Error = exception.Message;
            }

            Changed?.Invoke();
            return Error == null;
        }

        // The points and lines belong to the scene, and the editor only ends what was dropped.
        public void Dispose()
        {
            Creator.Dispose();
            Hand.Dispose();
            Editor.Dispose();
            foreach (ILifecycleSubject line in _lines.ToArray()) line.Dispose();
            foreach (ILifecycleSubject point in _points.ToArray()) point.Dispose();
        }
    }
}
