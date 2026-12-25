using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using Location = BlackThunder.GeoSystem.Geometry.Location;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;
using Vector2 = System.Numerics.Vector2;

namespace BlackThunder.UniEngine.Samples.GeoSystem
{
    // Shows the network of an EditorScene with the names of everything, and turns the mouse into its actions.
    internal class EditorViewport : Control
    {
        // Control
        // Held down, a click on a line only attaches a point to it.
        public KeyModifiers AttachingKey { get; set; } = KeyModifiers.Alt;

        // Internal --------------------
        private const double PointerRadius = 11d;
        private static readonly IBrush _background = Brush.Parse("#101B2B");
        private static readonly IBrush _text = Brush.Parse("#E9F1FA");
        private static readonly IBrush _muted = Brush.Parse("#8499B1");
        private static readonly IBrush _lineBrush = Brush.Parse("#64CDE5");
        private static readonly IBrush _attached = Brush.Parse("#F5B866");
        private static readonly IBrush _handle = Brush.Parse("#BFA3FF");
        private static readonly IBrush _chosen = Brush.Parse("#93F0BC");
        private static readonly IBrush _wrong = Brush.Parse("#FF8A80");
        private static readonly IPen _grid = new Pen(Brush.Parse("#1A2A3D"));
        private static readonly IPen _axis = new Pen(Brush.Parse("#30455C"));
        private static readonly Typeface _typeface = new("Consolas, Malgun Gothic");

        private readonly EditorScene _scene;
        private Point _origin;
        private double _scale = 45d;
        private bool _isReady;
        private Point _pointer;
        private Point _pressed;
        private bool _isPanning;
        // What is dragged, as it is called in a sentence. Null for everything that is selected.
        private string _draggedName;
        private Vector2? _dragStart;


        // Content --------------------
        public EditorViewport(EditorScene scene)
        {
            _scene = scene;
            Focusable = true;
            ClipToBounds = true;
            MinWidth = 420;
            MinHeight = 340;
            SizeChanged += (_, _) =>
            {
                if (!_isReady) _origin = new Point(90d, Bounds.Height - 90d);
                _isReady = true;
            };
        }

        // Drawing --------------------
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            context.FillRectangle(_background, new Rect(Bounds.Size));
            DrawGrid(context);

            foreach (var line in _scene.Lines) DrawLine(context, line);
            foreach (var point in _scene.Points) DrawPoint(context, point);
            if (_scene.IsDrawing) DrawNext(context);
            if (IsDragging) DrawDrag(context);
        }

        private void DrawGrid(DrawingContext context)
        {
            for (var x = _origin.X % _scale; x < Bounds.Width; x += _scale)
                context.DrawLine(_grid, new Point(x, 0), new Point(x, Bounds.Height));
            for (var y = _origin.Y % _scale; y < Bounds.Height; y += _scale)
                context.DrawLine(_grid, new Point(0, y), new Point(Bounds.Width, y));
            context.DrawLine(_axis, new Point(0, _origin.Y), new Point(Bounds.Width, _origin.Y));
            context.DrawLine(_axis, new Point(_origin.X, 0), new Point(_origin.X, Bounds.Height));
        }

        private void DrawLine(DrawingContext context, Segment line)
        {
            // A line with an open end has no shape.
            if (line.Hinges.Count < 2) return;
            var brush = _scene.Selected.Contains(line) ? _chosen : _lineBrush;
            var pen = new Pen(brush, 3d, lineCap: PenLineCap.Round);
            for (int i = 1; i < line.Hinges.Count; i++)
                context.DrawLine(pen, ToScreen(line.Hinges[i - 1].Position), ToScreen(line.Hinges[i].Position));

            line.TryGetPosition(new Location(0.5f, LocationKind.Rate), out var middle);
            Write(context, _scene.GetName(line), ToScreen(middle) + new Vector(8d, 6d), brush, 12d);
            if (line.ShaperEntry == null) return;

            var dashes = new Pen(_handle, 1d, DashStyle.Dash);
            var handles = line.ShaperEntry.Handles.Select(handle => ToScreen(handle.Position)).ToArray();
            context.DrawLine(dashes, ToScreen(line.From.Position), handles[0]);
            context.DrawLine(dashes, handles[^1], ToScreen(line.To.Position));
            foreach (var handle in handles)
                context.DrawRectangle(
                    _background, new Pen(_handle, 2d), new Rect(handle.X - 5d, handle.Y - 5d, 10d, 10d));
        }

        private void DrawPoint(DrawingContext context, INode<Vector2> point)
        {
            var place = ToScreen(point.Position);
            var brush = _scene.Selected.Contains(point) ? _chosen : point is ISegmentPin ? _attached : _text;
            if (point == _scene.Creator.AnchorNode) context.DrawEllipse(null, new Pen(_chosen, 2d), place, 13d, 13d);
            context.DrawEllipse(_background, new Pen(brush, 2.5d), place, 7d, 7d);
            Write(context, _scene.GetName(point), place + new Vector(9d, -24d), brush, 13d);
        }

        // What the next click makes.
        private void DrawNext(DrawingContext context)
        {
            var (anchor, detection) = (_scene.Creator.AnchorNode, _scene.Creator.CurrentDetection);
            var place = ToScreen(detection.Position);
            if (anchor != null)
                context.DrawLine(new Pen(_chosen, 2d, DashStyle.Dash), ToScreen(anchor.Position), place);
            context.DrawEllipse(null, new Pen(_chosen, 2d), place, 10d, 10d);
            if (detection.Node == null && detection.Segment != null)
                Write(context, _scene.Creator.IsAttaching ? "붙이기" : "나누기", place + new Vector(14d, 8d), _chosen, 12d);
        }

        private void DrawDrag(DrawingContext context)
        {
            var (start, end) = (ToScreen(_dragStart.Value), ToScreen(GetDragEnd()));
            context.DrawLine(new Pen(_chosen, 2d, DashStyle.Dash), start, end);
            context.DrawEllipse(null, new Pen(_chosen, 2d), end, 9d, 9d);
        }

        private void Write(DrawingContext context, string text, Point place, IBrush brush, double size)
        {
            if (text == null) return;
            context.DrawText(new FormattedText(
                text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _typeface, size, brush), place);
        }

        // Places --------------------
        private Point ToScreen(Vector2 world) => new(_origin.X + world.X * _scale, _origin.Y - world.Y * _scale);
        private Vector2 ToWorld(Point screen) =>
            new((float)((screen.X - _origin.X) / _scale), (float)((_origin.Y - screen.Y) / _scale));
        private float GetRadius() => (float)(PointerRadius / _scale);

        // A click moves the hand a little, too.
        private bool IsDragging => _dragStart != null && Point.Distance(_pressed, _pointer) > 4d;
        // One thing goes to the place itself. Several ones keep their places to each other.
        private Vector2 GetDragEnd()
        {
            var place = _scene.Snap(ToWorld(_pointer));
            return _draggedName != null ? place : _dragStart.Value + place - _scene.Snap(_dragStart.Value);
        }

        // Input --------------------
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            Focus();
            _pointer = _pressed = e.GetPosition(this);
            var button = e.GetCurrentPoint(this).Properties;
            e.Pointer.Capture(this);
            e.Handled = true;

            if (button.IsMiddleButtonPressed) _isPanning = true;
            else if (button.IsRightButtonPressed) _scene.EndWay();
            else if (!button.IsLeftButtonPressed) return;
            else if (_scene.IsDrawing) _scene.Click(ToWorld(_pointer), GetRadius(), IsAttaching(e.KeyModifiers));
            else StartDrag(e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        }

        private void StartDrag(bool adds)
        {
            var place = ToWorld(_pointer);
            foreach (var line in _scene.Lines.Where(line => line.ShaperEntry != null))
            {
                var handles = line.ShaperEntry.Handles;
                var index = handles.ToList().FindIndex(each => Vector2.Distance(each.Position, place) <= GetRadius());
                if (index < 0) continue;
                (_draggedName, _dragStart) = ($"{_scene.GetName(line)}.handles[{index}]", handles[index].Position);
                return;
            }

            var detection = _scene.Detect(place, GetRadius());
            var thing = detection.Node ?? (object)detection.Segment;
            if (adds || thing == null || !_scene.Selected.Contains(thing)) _scene.Select(thing, adds);
            if (!_scene.Selected.Contains(thing)) return;

            // A single point goes to the place, and everything else goes the same way.
            var isPoint = _scene.Selected.Count == 1 && thing == detection.Node;
            (_draggedName, _dragStart) = (isPoint ? _scene.GetName(thing) : null, detection.Position);
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var before = _pointer;
            _pointer = e.GetPosition(this);
            if (_isPanning) _origin += _pointer - before;
            else if (_scene.IsDrawing) _scene.Point(ToWorld(_pointer), GetRadius(), IsAttaching(e.KeyModifiers));
            InvalidateVisual();
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            var (isDragging, start) = (IsDragging, _dragStart);
            var end = isDragging ? GetDragEnd() : default;
            // This ends the drag, as if the pointer had been taken away.
            e.Pointer.Capture(null);
            if (!isDragging || end == start) InvalidateVisual();
            else if (_draggedName != null) _scene.Move(_draggedName, end);
            else _scene.MoveSelected(end - start.Value);
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            (_isPanning, _dragStart) = (false, null);
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            var (place, world) = (e.GetPosition(this), ToWorld(e.GetPosition(this)));
            _scale = Math.Clamp(_scale * Math.Pow(1.12d, e.Delta.Y), 12d, 240d);
            _origin = new Point(place.X - world.X * _scale, place.Y + world.Y * _scale);
            InvalidateVisual();
            e.Handled = true;
        }

        // The key can be pressed or let go without moving the mouse.
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Key == Key.Escape) _scene.EndWay();
            else if (e.Key == Key.Delete && _scene.Selected.Count > 0)
                _scene.DropSelected(e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            else if (_scene.IsDrawing) UpdateKey(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (_scene.IsDrawing) UpdateKey(e);
        }

        private void UpdateKey(KeyEventArgs e)
        {
            var isKey = AttachingKey switch
            {
                KeyModifiers.Alt => e.Key is Key.LeftAlt or Key.RightAlt,
                KeyModifiers.Control => e.Key is Key.LeftCtrl or Key.RightCtrl,
                _ => e.Key is Key.LeftShift or Key.RightShift,
            };
            if (!isKey) return;

            _scene.Point(ToWorld(_pointer), GetRadius(), e.RoutedEvent == KeyDownEvent);
            // Otherwise Alt would go on to the menu of the window.
            e.Handled = true;
        }

        private bool IsAttaching(KeyModifiers modifiers) => modifiers.HasFlag(AttachingKey);
    }
}
