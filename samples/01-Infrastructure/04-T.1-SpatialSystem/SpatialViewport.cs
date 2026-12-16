using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BlackThunder.UniEngine.SpatialSystem;
using Vector2 = System.Numerics.Vector2;

namespace BlackThunder.UniEngine.Samples.SpatialSystem
{
    internal class SpatialViewport : Control
    {
        // Internal --------------------
        // View
        private readonly SpatialDemoScene _scene;
        private Point _origin;
        private double _scale = 1d;

        // Input
        private DemoShape _dragging;
        private Vector2 _dragOffset;

        // Style
        private static readonly IBrush _background = new SolidColorBrush(Color.Parse("#101B2B"));
        private static readonly IBrush _grid = new SolidColorBrush(Color.Parse("#1A2A3D"));
        private static readonly IBrush _text = new SolidColorBrush(Color.Parse("#E9F1FA"));
        private static readonly IBrush _muted = new SolidColorBrush(Color.Parse("#8499B1"));
        private static readonly IBrush _probe = new SolidColorBrush(Color.Parse("#64CDE5"));
        private static readonly IBrush _obstacle = new SolidColorBrush(Color.Parse("#8EA4BF"));
        private static readonly IBrush _zone = new SolidColorBrush(Color.Parse("#BFA3FF"));
        private static readonly IBrush _sight = new SolidColorBrush(Color.Parse("#F5B866"));
        private static readonly IBrush _sense = new SolidColorBrush(Color.Parse("#93F0BC"));
        private static readonly IBrush _contact = new SolidColorBrush(Color.Parse("#FF7A85"));
        private static readonly Typeface _typeface = new("Segoe UI, Malgun Gothic");
        private const double AreaMargin = 1.2d; // World units around the area


        // Content --------------------
        // Construction
        public SpatialViewport(SpatialDemoScene scene)
        {
            _scene = scene;
            ClipToBounds = true;
            MinWidth = 440;
            MinHeight = 320;
            SizeChanged += (_, _) => Fit();
        }

        private void Fit()
        {
            if (Bounds.Width < 1d || Bounds.Height < 1d) return;

            var center = _scene.Area.Center;
            var size = _scene.Area.Size;
            _scale = Math.Min(
                Bounds.Width / (size.X + AreaMargin * 2d), Bounds.Height / (size.Y + AreaMargin * 2d));
            _origin = new Point(Bounds.Width / 2d - center.X * _scale, Bounds.Height / 2d + center.Y * _scale);
            InvalidateVisual();
        }

        private Point ToScreen(Vector2 world) => new(_origin.X + world.X * _scale, _origin.Y - world.Y * _scale);
        private Vector2 ToWorld(Point screen) =>
            new((float)((screen.X - _origin.X) / _scale), (float)((_origin.Y - screen.Y) / _scale));

        // Drawing
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            context.FillRectangle(_background, new Rect(Bounds.Size));
            if (_scene.IsDisposed) return;

            DrawGrid(context);
            DrawArea(context);
            DrawSense(context);

            // Earlier shapes are found first at a point, so they are drawn last.
            foreach (var shape in _scene.Shapes.Reverse()) DrawShape(context, shape);

            DrawSight(context);
            DrawContacts(context);
        }

        private void DrawGrid(DrawingContext context)
        {
            var pen = new Pen(_grid, 1d);
            for (var x = _origin.X % _scale; x < Bounds.Width; x += _scale)
                context.DrawLine(pen, new Point(x, 0d), new Point(x, Bounds.Height));

            for (var y = _origin.Y % _scale; y < Bounds.Height; y += _scale)
                context.DrawLine(pen, new Point(0d, y), new Point(Bounds.Width, y));
        }

        private void DrawArea(DrawingContext context)
        {
            if (_scene.BoundsMode == SpatialBoundsMode.None) return;

            var area = _scene.Area;
            var rect = new Rect(
                ToScreen(new Vector2(area.Min.X, area.Max.Y)), ToScreen(new Vector2(area.Max.X, area.Min.Y)));
            var pen = _scene.BoundsMode == SpatialBoundsMode.Physical
                ? new Pen(_text, 4d) : new Pen(_muted, 1.5d, DashStyle.Dash);
            context.DrawRectangle(pen, rect);
        }

        private void DrawShape(DrawingContext context, DemoShape shape)
        {
            var brush = shape.Handle.Layers switch
            {
                SpatialDemoScene.ProbeLayer => _probe,
                SpatialDemoScene.ZoneLayer => _zone,
                _ => _obstacle,
            };
            var sensed = _scene.Sensed.Contains(shape.Handle);
            var pen = new Pen(sensed ? _sense : brush, sensed ? 3d : 1.5d);
            var pose = shape.Handle.Pose;
            var center = ToScreen(pose.Position);

            using (context.PushTransform(
                Matrix.CreateRotation(-pose.Rotation * Math.PI / 180d) * Matrix.CreateTranslation(center.X, center.Y)))
            {
                using (context.PushOpacity(shape.Handle.IsTrigger ? 0.14d : 0.28d)) DrawOutline(brush, null);
                DrawOutline(null, pen);
            }

            // The sight starts at the center of the probe, so names are kept below the center.
            Label(context, shape.Name, center + new Vector(0d, 13d), sensed ? _sense : _text, 12d, true);

            void DrawOutline(IBrush fill, IPen outline)
            {
                var size = shape.Handle switch
                {
                    BoxCollider2D box => box.Size,
                    CircleCollider2D circle => new Vector2(circle.Radius * 2f),
                    CapsuleCollider2D capsule => capsule.Size,
                    _ => Vector2.Zero,
                };
                var width = size.X * _scale;
                var height = size.Y * _scale;

                // A circle and a capsule are boxes whose corners are rounded all the way.
                var corner = shape.Handle is BoxCollider2D ? 0d : Math.Min(width, height) / 2d;
                context.DrawRectangle(
                    fill, outline, new Rect(-width / 2d, -height / 2d, width, height), corner, corner);
            }
        }

        private void DrawSense(DrawingContext context)
        {
            var radius = _scene.SenseRadius * _scale;
            var center = ToScreen(_scene.Probe.Handle.Pose.Position);
            context.DrawEllipse(null, new Pen(_sense, 1d, DashStyle.Dash), center, radius, radius);
        }

        private void DrawSight(DrawingContext context)
        {
            var sight = _scene.Sight;
            var start = ToScreen(sight.Origin);
            var end = ToScreen(sight.Origin + sight.Direction * sight.MaxDistance);
            context.DrawLine(new Pen(_sight, 1d, DashStyle.Dash), start, end);
            if (sight.Hits.Count == 0) return;

            context.DrawLine(new Pen(_sight, 2.5d), start, ToScreen(sight.Hits[0].Point));
            for (int i = 0; i < sight.Hits.Count; i++)
            {
                var point = ToScreen(sight.Hits[i].Point);
                context.DrawEllipse(i == 0 ? _sight : _background, new Pen(_sight, 2d), point, 5d, 5d);
                Label(context, $"{i + 1}", point + new Vector(8d, -20d), _sight, 11d);
            }
        }

        private void DrawContacts(DrawingContext context)
        {
            foreach (var collision in _scene.Collisions)
            {
                foreach (var point in collision.ContactPoints)
                {
                    var start = ToScreen(point.Position);
                    var end = start + new Vector(point.Normal.X, -point.Normal.Y) * 34d;
                    context.DrawLine(new Pen(_contact, 2.5d), start, end);
                    context.DrawEllipse(_contact, null, start, 5d, 5d);
                }
            }
        }

        private void Label(
            DrawingContext context, string text, Point position, IBrush brush, double size, bool centered = false)
        {
            var formatted = new FormattedText(
                text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, size, brush);
            if (centered) position -= new Vector(formatted.Width / 2d, formatted.Height / 2d);
            context.DrawText(formatted, position);
        }

        // Input
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            var point = e.GetCurrentPoint(this);
            if (!point.Properties.IsLeftButtonPressed) return;

            var world = ToWorld(point.Position);
            _dragging = _scene.FindShape(world);
            if (_dragging == null) return;

            _dragOffset = _dragging.Handle.Pose.Position - world;
            Cursor = new Cursor(StandardCursorType.Hand);
            e.Pointer.Capture(this);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (_dragging != null) _scene.MoveShape(_dragging, ToWorld(e.GetPosition(this)) + _dragOffset);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            CancelDrag();
            e.Pointer.Capture(null);
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            CancelDrag();
        }

        // Also called when the scene replaces its shapes during a drag.
        public void CancelDrag()
        {
            _dragging = null;
            Cursor = Cursor.Default;
        }
    }
}
