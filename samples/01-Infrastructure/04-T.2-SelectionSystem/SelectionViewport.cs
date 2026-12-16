using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using Vector2 = System.Numerics.Vector2;

namespace BlackThunder.UniEngine.Samples.SelectionSystem
{
    // Draws the scene and turns mouse input into scene calls.
    internal sealed class SelectionViewport : Control
    {
        // Internal --------------------
        // Scene
        private SceneView View => _scene.View;
        private readonly SelectionDemoScene _scene;
        private bool _initialized;

        // Input
        private const float DragThreshold = 4f;
        private const float ZoomStep = 1.12f;
        private bool _pressed;
        private Vector2 _pressPosition;
        private bool _panning;
        private Vector2 _panPosition;

        // Style
        private static readonly IBrush _background = new SolidColorBrush(Color.Parse("#101B2B"));
        private static readonly IBrush _grid = new SolidColorBrush(Color.Parse("#1A2A3D"));
        private static readonly IBrush _axis = new SolidColorBrush(Color.Parse("#30455C"));
        private static readonly IBrush _text = new SolidColorBrush(Color.Parse("#E9F1FA"));
        private static readonly IBrush _muted = new SolidColorBrush(Color.Parse("#8499B1"));
        private static readonly IBrush _unit = new SolidColorBrush(Color.Parse("#2F5D78"));
        private static readonly IBrush _structure = new SolidColorBrush(Color.Parse("#34404F"));
        private static readonly IBrush _marquee = new SolidColorBrush(Color.Parse("#F5B866"), 0.12d);
        private static readonly IPen _outlinePen = new Pen(_background, 1.5d);
        private static readonly IPen _focusPen = new Pen(_text, 2d);
        private static readonly IPen _selectedPen = new Pen(new SolidColorBrush(Color.Parse("#64CDE5")), 3d);
        private static readonly IPen _candidatePen =
            new Pen(new SolidColorBrush(Color.Parse("#F5B866")), 2d, new DashStyle(new[] { 3d, 2d }, 0d));
        private static readonly Typeface _typeface = new("Segoe UI, Malgun Gothic");


        // Content --------------------
        // Construction
        public SelectionViewport(SelectionDemoScene scene)
        {
            _scene = scene;
            Focusable = true;
            ClipToBounds = true;
            MinWidth = 440;
            MinHeight = 360;

            SizeChanged += (_, e) =>
            {
                View.Resize(new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height));
                if (!_initialized) FitToScene();
            };
        }

        // View
        public void FitToScene()
        {
            if (View.Size.X < 1f || View.Size.Y < 1f) return;

            View.Fit(SelectionDemoScene.AreaMin, SelectionDemoScene.AreaMax);
            _initialized = true;
            InvalidateVisual();
        }

        // Rendering
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            context.FillRectangle(_background, new Rect(Bounds.Size));
            if (!_initialized || _scene.IsDisposed) return;

            DrawGrid(context);

            // Overlapping targets prefer the handle created first, so the first one is drawn last.
            for (int i = _scene.Items.Count - 1; i >= 0; i--)
            {
                var item = _scene.Items[i];
                DrawShape(context, item.Handle, item.Owner.IsStructure ? _structure : _unit, _outlinePen);
                DrawName(context, item);
            }

            foreach (var handle in _scene.Selection.Selections) DrawShape(context, handle, null, _selectedPen);
            foreach (var handle in _scene.Candidates) DrawShape(context, handle, null, _candidatePen, 4d);

            if (_scene.IsDragging)
            {
                var area = new Rect(ToPoint(_scene.DragStart), ToPoint(_scene.DragEnd));
                context.DrawRectangle(_marquee, _candidatePen, area);
            }
            else if (_scene.Hovered != null) DrawShape(context, _scene.Hovered, null, _focusPen, 4d);

            context.DrawText(Format("WORLD SPACE  /  +Y UP", _muted), new Point(22d, 18d));
            context.DrawText(Format($"1 unit = {View.Scale:F0} px", _muted), new Point(22d, Bounds.Height - 32d));
        }

        private void DrawGrid(DrawingContext context)
        {
            var gridPen = new Pen(_grid, 1d);
            var axisPen = new Pen(_axis, 1d);

            for (var x = View.Origin.X % View.Scale; x < Bounds.Width; x += View.Scale)
                context.DrawLine(gridPen, new Point(x, 0d), new Point(x, Bounds.Height));

            for (var y = View.Origin.Y % View.Scale; y < Bounds.Height; y += View.Scale)
                context.DrawLine(gridPen, new Point(0d, y), new Point(Bounds.Width, y));

            context.DrawLine(axisPen, new Point(0d, View.Origin.Y), new Point(Bounds.Width, View.Origin.Y));
            context.DrawLine(axisPen, new Point(View.Origin.X, 0d), new Point(View.Origin.X, Bounds.Height));
        }

        // Every shape of the scene is a rounded rectangle around its pose, grown by a margin in pixels.
        private void DrawShape(
            DrawingContext context,
            ColliderHandle handle,
            IBrush brush,
            IPen pen,
            double margin = 0d)
        {
            var (size, radius) = handle switch
            {
                CircleCollider2D circle => (new Vector2(circle.Radius * 2f), circle.Radius),
                CapsuleCollider2D capsule => (capsule.Size, Math.Min(capsule.Size.X, capsule.Size.Y) / 2f),
                BoxCollider2D box => (box.Size, 0f),
                _ => throw new ArgumentException("The scene cannot draw this shape.", nameof(handle)),
            };
            var pose = ((ColliderHandle2D)handle).Pose;
            var center = View.ToScreen(pose.Position);
            var width = size.X * View.Scale + margin * 2d;
            var height = size.Y * View.Scale + margin * 2d;
            var corner = radius == 0f ? 0d : radius * View.Scale + margin;

            // Positive world rotations turn counterclockwise, while the screen has +Y down.
            var transform = Matrix.CreateRotation(-pose.Rotation * Math.PI / 180d)
                * Matrix.CreateTranslation(center.X, center.Y);

            using (context.PushTransform(transform))
                context.DrawRectangle(brush, pen, new Rect(-width / 2d, -height / 2d, width, height), corner, corner);
        }

        private void DrawName(DrawingContext context, SceneItem item)
        {
            var text = Format(item.Name, _text);
            var center = ToPoint(View.ToScreen(item.Handle.Pose.Position));

            // Other shapes lie on the boxes, so the name of a box stays near its lower edge.
            var offset = item.Handle is BoxCollider2D box ? box.Size.Y * View.Scale / 2d - text.Height : 0d;
            context.DrawText(text, center + new Vector(-text.Width / 2d, offset - text.Height / 2d));
        }

        private FormattedText Format(string text, IBrush brush) =>
            new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, 11d, brush);

        private Point ToPoint(Vector2 screen) => new(screen.X, screen.Y);

        private Vector2 PositionOf(PointerEventArgs e)
        {
            var point = e.GetPosition(this);
            return new Vector2((float)point.X, (float)point.Y);
        }

        // Input
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            Focus();
            e.Handled = true;

            // One gesture runs at a time, so the other buttons do nothing until it ends.
            if (_pressed || _panning) return;

            var position = PositionOf(e);

            switch (e.GetCurrentPoint(this).Properties.PointerUpdateKind)
            {
                case PointerUpdateKind.LeftButtonPressed:
                    _pressed = true;
                    _pressPosition = position;
                    e.Pointer.Capture(this);
                    break;
                case PointerUpdateKind.RightButtonPressed:
                    _scene.Cycle(position);
                    break;
                case PointerUpdateKind.MiddleButtonPressed:
                    _panning = true;
                    _panPosition = position;
                    Cursor = new Cursor(StandardCursorType.SizeAll);
                    e.Pointer.Capture(this);
                    break;
            }
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var position = PositionOf(e);
            _scene.MovePointer(position);

            if (_panning)
            {
                View.Pan(position - _panPosition);
                _panPosition = position;
            }
            else if (_pressed)
            {
                if (!_scene.IsDragging && Vector2.Distance(position, _pressPosition) > DragThreshold)
                    _scene.BeginDrag(_pressPosition);

                _scene.Drag(position);
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            var selecting = _pressed && e.InitialPressMouseButton == MouseButton.Left;
            var panned = _panning && e.InitialPressMouseButton == MouseButton.Middle;
            if (!selecting && !panned) return;

            if (selecting)
            {
                var position = PositionOf(e);
                var type = SelectTypeOf(e.KeyModifiers);
                if (_scene.IsDragging) _scene.EndDrag(position, type);
                else if (View.Contains(position)) _scene.Click(position, type);
            }

            EndGesture();
            e.Pointer.Capture(null);
        }

        private SelectType SelectTypeOf(KeyModifiers modifiers)
        {
            if (modifiers.HasFlag(KeyModifiers.Shift)) return SelectType.Additional;
            return modifiers.HasFlag(KeyModifiers.Control) ? SelectType.Subtractive : SelectType.Clean;
        }

        // Ends the gesture without applying it, so the release after a cancellation does not become a click.
        public void CancelGesture()
        {
            if (_scene.IsDragging) _scene.CancelDrag();
            EndGesture();
        }

        private void EndGesture()
        {
            _pressed = false;
            _panning = false;
            Cursor = Cursor.Default;
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            if (!_scene.IsDisposed) CancelGesture();
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            if (!_scene.IsDisposed) _scene.LeavePointer();
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            View.Zoom(PositionOf(e), MathF.Pow(ZoomStep, (float)e.Delta.Y));
            e.Handled = true;
        }
    }
}
