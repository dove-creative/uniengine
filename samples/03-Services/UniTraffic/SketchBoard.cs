using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // Draws a TemplateSketch as boxes beside each other, one for each lane and shoulder, and edits it when their sides
    // are dragged or they are clicked. The road leads from the bottom to the top, so what lies to the right of the
    // Spine is also on the right here.
    internal class SketchBoard : Control
    {
        // Front --------------------
        public TemplateSketch Sketch { get; }
        // What the pointer can do where it is now. Null when it does nothing.
        public string Hint => (_part ?? _hovered)?.Kind switch
        {
            PartKind.Edge => "차선의 경계입니다. 끌면 폭이 바뀌고 바깥 차선이 밀려납니다.",
            PartKind.Lane => "차선입니다. 누르면 방향이 뒤집히고, 끌면 빈자리만큼 옮겨집니다.",
            PartKind.Spine => "Spine입니다. 끌면 차선의 중앙과 경계에 붙습니다. Alt를 누르면 조금씩 옮겨집니다.",
            PartKind.Shoulder => "갓길입니다. 끌면 폭이 양쪽 함께 바뀝니다.",
            PartKind.Add => "이쪽에 차선을 하나 더합니다.",
            PartKind.Remove => "이 차선을 뺍니다. 다른 차선은 그 자리에 있습니다.",
            _ => null,
        };
        // Raised after each step of an edit, and when the drawing is put in the middle again.
        public event Action Changed;
        // Raised when an edit is done.
        public event Action Edited;
        public event Action HintChanged;

        // The part of the ground that is shown, from the left to the right. It stays while something is dragged, so
        // that the line stays under the pointer.
        public float Middle { get; private set; }
        public float Range { get; private set; }

        // Internal --------------------
        private enum PartKind
        {
            Edge,
            Lane,
            Spine,
            Shoulder,
            Add,
            Remove,
        }

        // The lane counts for edges and lanes, and the side for edges, shoulders and new lanes.
        private record Part(PartKind Kind, int Lane = -1, bool IsRight = false);

        // Input
        private Part _hovered;
        // The one that is pressed.
        private Part _part;
        private Point _start;
        // From the pointer to the line that it holds.
        private float _grip;
        private bool _isDragging;
        private const double ClickDistance = 3d;
        private const double EdgeReach = 5d;
        private const double SpineReach = 9d;

        // Layout, in pixels
        private const double SideMargin = 28d;
        // Not even a narrow road is drawn larger than this, in pixels for a meter.
        private const double MostScale = 16d;
        // The Spine only sticks out of the boxes, where nothing else is.
        private const double SpineEnd = 22d;
        private const double SpineRadius = 5d;
        private const double ButtonSize = 8d;
        private const double ArrowLength = 22d;
        // Even without a width it can be pulled out again.
        private const double LeastShoulder = 7d;
        private const double HatchGap = 7d;
        private double Scale => Width / Range;
        private double Top => SpineEnd;
        private double Bottom => Height - SpineEnd;

        // Style
        private static readonly Color _laneColor = Color.Parse("#2FA047");
        private static readonly Color _arrowColor = Color.Parse("#6BEE8A");
        private static readonly Color _shoulderColor = Color.Parse("#B03434");
        private static readonly Color _spineColor = Color.Parse("#F02C2C");
        private static readonly Color _hoverColor = Color.Parse("#FFC86B");
        private static readonly Color _yellowColor = Color.Parse("#D09A2A");
        private static readonly Color _whiteColor = Color.Parse("#B8BEC4");
        private static readonly IBrush _board = new SolidColorBrush(Color.Parse("#4A4A4A"));
        private static readonly IBrush _boxBrush = new SolidColorBrush(Color.Parse("#3A3A3A"));
        private static readonly IBrush _hoveredBoxBrush = new SolidColorBrush(Color.Parse("#47503F"));
        private static readonly IBrush _buttonBrush = new SolidColorBrush(Color.Parse("#74797E"));
        private static readonly IBrush _labelBrush = new SolidColorBrush(Color.Parse("#E0101418"));
        private static readonly IBrush _numberBrush = new SolidColorBrush(Color.Parse("#D5DADF"));
        private static readonly Typeface _labelFont = new("Segoe UI, Malgun Gothic");
        private static readonly Cursor _dragCursor = new(StandardCursorType.SizeWestEast);
        private static readonly Cursor _clickCursor = new(StandardCursorType.Hand);


        // Content --------------------
        // Construction
        public SketchBoard(TemplateSketch sketch, double width, double height)
        {
            (Sketch, Width, Height) = (sketch, width, height);
            ClipToBounds = true;
            (Focusable, IsTabStop) = (true, false);
            Fit();
        }

        // Another Template was loaded.
        public void Reset()
        {
            (_hovered, _part, _isDragging) = (null, null, false);
            Update();
        }

        private void Fit()
        {
            var (left, right) = Sketch.Pavement;
            var scale = Math.Min(MostScale, (Width - 2d * SideMargin) / (right - left));
            (Middle, Range) = ((left + right) / 2f, (float)(Width / scale));
        }

        private void Update()
        {
            if (!_isDragging) Fit();
            InvalidateVisual();
            Changed?.Invoke();
        }

        // Places --------------------
        private double ToScreen(float side) => Width / 2d + (side - Middle) * Scale;
        private float ToSide(Point point) => Middle + (float)((point.X - Width / 2d) / Scale);

        private Rect GetBox(float left, float right) =>
            new(new Point(ToScreen(left), Top), new Point(ToScreen(right), Bottom));

        private Rect GetLaneBox(int lane) =>
            GetBox(TemplateSketch.GetLeft(Sketch.Lanes[lane]), TemplateSketch.GetRight(Sketch.Lanes[lane]));

        // Beside the outermost lane, without its line.
        private Rect GetShoulderBox(bool isRight)
        {
            const double gap = 3d;
            var width = Math.Max(Sketch.Template.Shoulder * Scale - gap, LeastShoulder);
            var inner = isRight ? ToScreen(Sketch.Sides.Right) + gap : ToScreen(Sketch.Sides.Left) - gap;
            return new Rect(isRight ? inner : inner - width, Top, width, Bottom - Top);
        }

        private Point GetAddButton(bool isRight)
        {
            var box = GetShoulderBox(isRight);
            return new Point(isRight ? box.Right + ButtonSize + 6d : box.Left - ButtonSize - 6d, Height / 2d);
        }

        // In the corner of the box, because a click in the middle turns the lane.
        private Point GetRemoveButton(int lane)
        {
            var box = GetLaneBox(lane);
            return new Point(
                Math.Max(box.Right - ButtonSize - EdgeReach, box.Center.X), box.Top + ButtonSize + 4d);
        }

        private float GetPlace(Part part) => part.Kind switch
        {
            PartKind.Lane => Sketch.Lanes[part.Lane].DeltaPosition,
            PartKind.Edge when part.IsRight => TemplateSketch.GetRight(Sketch.Lanes[part.Lane]),
            PartKind.Edge => TemplateSketch.GetLeft(Sketch.Lanes[part.Lane]),
            PartKind.Shoulder => part.IsRight ? Sketch.Pavement.Right : Sketch.Pavement.Left,
            _ => 0f,
        };

        private Part Find(Point point)
        {
            foreach (var isRight in new[] { false, true })
                if (Sketch.CanAdd && Point.Distance(GetAddButton(isRight), point) <= ButtonSize + 2d)
                    return new Part(PartKind.Add, IsRight: isRight);

            if (point.Y < Top - 1d || point.Y > Bottom + 1d)
                return Math.Abs(ToScreen(0f) - point.X) <= SpineReach ? new Part(PartKind.Spine) : null;

            // The button of a lane, its side, and then what is between the sides.
            var lane = Enumerable.Range(0, Sketch.Lanes.Count).FirstOrDefault(i => IsIn(GetLaneBox(i)), -1);
            if (lane >= 0 && Sketch.CanRemove && Point.Distance(GetRemoveButton(lane), point) <= ButtonSize + 1d)
                return new Part(PartKind.Remove, lane);
            var edge = Sketch.FindEdges().Select(edge => new Part(PartKind.Edge, edge.Lane, edge.IsRight))
                .Select(part => (Part: part, Distance: Math.Abs(ToScreen(GetPlace(part)) - point.X)))
                .Where(each => each.Distance <= EdgeReach).OrderBy(each => each.Distance).FirstOrDefault().Part;
            if (edge != null) return edge;

            foreach (var isRight in new[] { false, true })
                if (IsIn(GetShoulderBox(isRight).Inflate(new Thickness(EdgeReach, 0d))))
                    return new Part(PartKind.Shoulder, IsRight: isRight);
            return lane < 0 ? null : new Part(PartKind.Lane, lane);

            bool IsIn(Rect box) => box.Left <= point.X && point.X <= box.Right;
        }

        // Drawing --------------------
        public override void Render(DrawingContext context)
        {
            context.FillRectangle(_board, new Rect(Bounds.Size));
            DrawSpine(context);
            foreach (var isRight in new[] { false, true }) DrawShoulder(context, isRight);
            for (int i = 1; i < Sketch.Lanes.Count; i++) DrawGap(context, Sketch.Lanes[i - 1], Sketch.Lanes[i]);
            for (int i = 0; i < Sketch.Lanes.Count; i++) DrawLane(context, i);

            DrawHeld(context);
            if (_part == null && Sketch.CanAdd)
                foreach (var isRight in new[] { false, true })
                    DrawButton(context, GetAddButton(isRight), true,
                        _hovered == new Part(PartKind.Add, IsRight: isRight));
            if (_part is null or { Kind: PartKind.Remove } && Sketch.CanRemove
                && _hovered is { Kind: PartKind.Lane or PartKind.Remove, Lane: var held })
                DrawButton(context, GetRemoveButton(held), false, _hovered.Kind == PartKind.Remove);
        }

        // Its middle part lies under the boxes.
        private void DrawSpine(DrawingContext context)
        {
            var color = (_part ?? _hovered)?.Kind == PartKind.Spine ? _hoverColor : _spineColor;
            var (x, end) = (ToScreen(0f), SpineRadius + 1.5d);
            context.DrawLine(CreatePen(color, 3d), new Point(x, end), new Point(x, Height - end));
            foreach (var y in new[] { end, Height - end })
                context.DrawEllipse(_board, CreatePen(color, 2.4d), new Point(x, y), SpineRadius, SpineRadius);
        }

        private void DrawShoulder(DrawingContext context, bool isRight)
        {
            var isHeld = (_part ?? _hovered)?.Kind == PartKind.Shoulder;
            var box = GetShoulderBox(isRight);
            context.DrawRectangle(
                _boxBrush, CreatePen(isHeld ? _hoverColor : _shoulderColor, 2d), box.Deflate(1d));
            DrawNumber(context, Sketch.Template.Shoulder, box);
        }

        // An empty place between two lanes has the colors of the road.
        private void DrawGap(DrawingContext context, LaneData left, LaneData right)
        {
            var box = GetBox(TemplateSketch.GetRight(left), TemplateSketch.GetLeft(right));
            if (box.Width < 0.5d) return;

            var pen = CreatePen(left.Direction == right.Direction ? _whiteColor : _yellowColor, 1.6d);
            using (context.PushClip(box))
            {
                context.FillRectangle(_boxBrush, box);
                for (var x = box.Left - box.Height; x < box.Right; x += HatchGap)
                    context.DrawLine(pen, new Point(x, box.Bottom), new Point(x + box.Height, box.Top));
            }
            foreach (var y in new[] { box.Top, box.Bottom })
                context.DrawLine(pen, new Point(box.Left, y), new Point(box.Right, y));
        }

        // With an arrow where the vehicles go to.
        private void DrawLane(DrawingContext context, int index)
        {
            var (lane, box) = (Sketch.Lanes[index], GetLaneBox(index));
            var isHeld = (_part ?? _hovered) is { Kind: PartKind.Lane or PartKind.Remove } held && held.Lane == index;
            context.DrawRectangle(isHeld ? _hoveredBoxBrush : _boxBrush, CreatePen(_laneColor, 2.4d), box);

            var middle = new Point(box.Center.X, box.Center.Y - 7d);
            var way = lane.Direction == LaneDirection.Forward ? -1d : 1d;
            var tip = middle.Y + way * ArrowLength / 2d;
            var brush = new SolidColorBrush(isHeld ? _hoverColor : _arrowColor);
            context.DrawLine(new Pen(brush, 2.6d),
                new Point(middle.X, tip - way * ArrowLength), new Point(middle.X, tip - way * 5d));
            var head = new PolylineGeometry(new[]
            {
                new Point(middle.X, tip), new Point(middle.X - 5.5d, tip - way * 9d),
                new Point(middle.X, tip - way * 6d), new Point(middle.X + 5.5d, tip - way * 9d),
            }, true);
            context.DrawGeometry(brush, null, head);
            DrawNumber(context, lane.Width, box);
        }

        // At the bottom of a box, as long as it is wide enough.
        private static void DrawNumber(DrawingContext context, float width, Rect box)
        {
            var text = CreateText(FormattableString.Invariant($"{width}"), 11d, _numberBrush);
            if (text.Width <= box.Width - 5d)
                context.DrawText(text, new Point(box.Center.X - text.Width / 2d, box.Bottom - text.Height - 2d));
        }

        // The side under the pointer, with its measure.
        private void DrawHeld(DrawingContext context)
        {
            if ((_part ?? _hovered) is not { Kind: PartKind.Edge or PartKind.Shoulder } held) return;

            var (width, name) = held.Kind == PartKind.Edge
                ? (Sketch.Lanes[held.Lane].Width, "차선") : (Sketch.Template.Shoulder, "갓길");
            var x = ToScreen(GetPlace(held));
            if (held.Kind == PartKind.Edge)
                context.DrawLine(CreatePen(_hoverColor, 3d), new Point(x, Top - 1d), new Point(x, Bottom + 1d));

            var label = CreateText(FormattableString.Invariant($"{name} {width} m"), 12d, Brushes.White);
            var size = new Size(label.Width + 10d, label.Height + 2d);
            var area = new Rect(new Point(Math.Clamp(x - size.Width / 2d, 0d, Width - size.Width), 1d), size);
            context.DrawRectangle(_labelBrush, null, area, 4d, 4d);
            context.DrawText(label, area.TopLeft + new Point(5d, 1d));
        }

        private static void DrawButton(DrawingContext context, Point middle, bool isPlus, bool isHovered)
        {
            context.DrawEllipse(
                isHovered ? new SolidColorBrush(_hoverColor) : _buttonBrush, null, middle, ButtonSize, ButtonSize);
            var pen = CreatePen(isHovered ? Colors.Black : Colors.White, 1.6d);
            var arms = isPlus ? new[] { new Point(4d, 0d), new Point(0d, 4d) }
                : new[] { new Point(3d, 3d), new Point(3d, -3d) };
            foreach (var arm in arms) context.DrawLine(pen, middle - arm, middle + arm);
        }

        private static FormattedText CreateText(string text, double size, IBrush brush) => new(
            text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _labelFont, size, brush);

        private static IPen CreatePen(Color color, double thickness) => new Pen(new SolidColorBrush(color), thickness);

        // Input --------------------
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            Focus();
            // The ground under it has nothing to do with this.
            e.Handled = true;
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

            _start = e.GetPosition(this);
            Hover(Find(_start));
            (_part, _isDragging) = (_hovered, false);
            if (_part == null) return;
            _grip = GetPlace(_part) - ToSide(_start);
            e.Pointer.Capture(this);
            InvalidateVisual();
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var point = e.GetPosition(this);
            if (_part == null)
            {
                Hover(Find(point));
                return;
            }

            _isDragging |= Point.Distance(_start, point) > ClickDistance;
            if (_isDragging && Drag(_part, ToSide(point) + _grip, e.KeyModifiers.HasFlag(KeyModifiers.Alt))) Update();
        }

        private bool Drag(Part part, float place, bool isFree)
        {
            switch (part.Kind)
            {
                case PartKind.Edge: return Sketch.MoveEdge(part.Lane, part.IsRight, place);
                case PartKind.Lane: return Sketch.MoveLane(part.Lane, place);
                case PartKind.Shoulder:
                    return Sketch.SetShoulder(part.IsRight ? place - Sketch.Sides.Right : Sketch.Sides.Left - place);
                case PartKind.Spine:
                    // The lanes stay on the screen, although they are measured from another place now.
                    var shift = Sketch.MoveSpine(place, isFree);
                    Middle -= shift;
                    return shift != 0f;
                default: return false;
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (_part == null) return;

            var (part, wasDragged) = (_part, _isDragging);
            (_part, _isDragging) = (null, false);
            e.Pointer.Capture(null);
            var point = e.GetPosition(this);
            // A button only counts when the pointer is still on it.
            if (!wasDragged && Find(point) == part) Press(part);
            Update();
            Edited?.Invoke();
            Hover(new Rect(Bounds.Size).Contains(point) ? Find(point) : null);
        }

        private void Press(Part part)
        {
            if (part.Kind == PartKind.Lane) Sketch.Turn(part.Lane);
            else if (part.Kind == PartKind.Add) Sketch.AddLane(part.IsRight);
            else if (part.Kind == PartKind.Remove) Sketch.RemoveLane(part.Lane);
            _hovered = null;
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            if (_part == null) Hover(null);
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            if (_part == null) return;
            (_part, _isDragging) = (null, false);
            Update();
            Edited?.Invoke();
        }

        private void Hover(Part part)
        {
            if (_hovered == part) return;
            _hovered = part;
            Cursor = part?.Kind switch
            {
                null => Cursor.Default,
                PartKind.Lane or PartKind.Add or PartKind.Remove => _clickCursor,
                _ => _dragCursor,
            };
            InvalidateVisual();
            HintChanged?.Invoke();
        }
    }
}
