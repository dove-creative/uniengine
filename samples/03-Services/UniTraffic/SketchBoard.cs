using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // Draws a TemplateSketch as lines, and edits it when they are dragged or clicked. The road leads from the bottom to
    // the top, so what lies to the right of the Spine is also on the right here.
    internal class SketchBoard : Control
    {
        // Front --------------------
        public TemplateSketch Sketch { get; }
        // What the pointer can do where it is now. Null when it does nothing.
        public string Hint => (_part ?? _hovered)?.Kind switch
        {
            PartKind.Edge => "차선의 경계입니다. 끌면 폭이 바뀌고 바깥 차선이 밀려납니다.",
            PartKind.Lane => "차선입니다. 누르면 방향이 뒤집히고, 끌면 빈자리만큼 옮겨집니다.",
            PartKind.Spine => "Spine입니다. 끌면 차선은 그대로 있고 기준선만 옮겨집니다.",
            PartKind.Shoulder => "포장의 가장자리입니다. 끌면 갓길의 폭이 양쪽 함께 바뀝니다.",
            PartKind.Add => "이쪽에 차선을 하나 더합니다.",
            PartKind.Remove => "이 차선을 뺍니다. 다른 차선은 그 자리에 있습니다.",
            _ => null,
        };
        // Raised after each step of an edit, and when the drawing is put in the middle again.
        public event Action Changed;
        // Raised when an edit is done.
        public event Action Edited;
        public event Action HintChanged;

        // The part of the ground that is shown. It stays while something is dragged, so that the line stays under the
        // pointer.
        public float Middle { get; private set; }
        public Vector2 Area { get; private set; }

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
        private const double ReachDistance = 7d;
        // Lines that are nearer to each other lie on each other.
        private const double SameDistance = 2d;

        // Layout, in pixels
        private const double SideMargin = 26d;
        private const double EndMargin = 9d;
        // The Spine sticks out at both ends, where it can be held when a lane lies on it.
        private const double SpineEnd = 10d;
        private const double ButtonSize = 8d;
        // Not even a narrow road is drawn larger than this, in pixels for a meter.
        private const double MostScale = 12d;
        private double Scale => Width / Area.X;
        private double Top => EndMargin + SpineEnd;
        private double Bottom => Height - EndMargin - SpineEnd;

        // Style
        private static readonly Color _laneColor = Color.Parse("#6BEE8A");
        private static readonly Color _edgeColor = Color.Parse("#2F9E4F");
        private static readonly Color _sideColor = Color.Parse("#F2774B");
        private static readonly Color _shoulderColor = Color.Parse("#B03434");
        private static readonly Color _spineColor = Color.Parse("#FF4B4B");
        private static readonly Color _hoverColor = Color.Parse("#FFC86B");
        private static readonly IBrush _pavement = new SolidColorBrush(Color.Parse("#333333"));
        private static readonly IBrush _board = new SolidColorBrush(Color.Parse("#4A4A4A"));
        private static readonly IBrush _buttonBrush = new SolidColorBrush(Color.Parse("#74797E"));
        private static readonly IBrush _labelBrush = new SolidColorBrush(Color.Parse("#E0101418"));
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
            (Middle, Area) = ((left + right) / 2f, new Vector2((float)(Width / scale), (float)(Height / scale)));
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

        private Point GetAddButton(bool isRight)
        {
            var (left, right) = Sketch.Pavement;
            return new Point(ToScreen(isRight ? right : left) + (isRight ? 1d : -1d) * SideMargin / 2d, Height / 2d);
        }

        // Not in the middle of the lane, where a click turns it.
        private Point GetRemoveButton(int lane) =>
            new(ToScreen(Sketch.Lanes[lane].DeltaPosition), Bottom - 3d * ButtonSize);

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
            // The button of the lane that has been pointed at comes before the lines beside it.
            if (_hovered is { Kind: PartKind.Lane or PartKind.Remove } held && IsOnRemoveButton(held.Lane))
                return new Part(PartKind.Remove, held.Lane);

            // At its ends the Spine comes before a lane that lies on it, and the lane between them. A shoulder without
            // a width still has to be found beside the edge there.
            var isAtEnd = point.Y < Top || point.Y > Bottom;
            var parts = Sketch.FindEdges().Select(edge => new Part(PartKind.Edge, edge.Lane, edge.IsRight))
                .Concat(Enumerable.Range(0, Sketch.Lanes.Count).Select(lane => new Part(PartKind.Lane, lane)))
                .Append(new Part(PartKind.Spine))
                .Append(new Part(PartKind.Shoulder)).Append(new Part(PartKind.Shoulder, IsRight: true))
                .Select(part => (Part: part, Distance: Math.Abs(ToScreen(GetPlace(part)) - point.X)))
                .Where(each => each.Distance <= ReachDistance).ToArray();
            if (parts.Length == 0) return null;

            var least = parts.Min(each => each.Distance);
            var found = parts.Where(each => each.Distance <= least + SameDistance)
                .OrderByDescending(each => isAtEnd && each.Part.Kind is PartKind.Spine or PartKind.Shoulder)
                .ThenBy(each => each.Part.Kind == PartKind.Lane ? 0 : each.Part.Kind == PartKind.Edge ? 1 : 2)
                .ThenBy(each => each.Distance).First().Part;
            return found.Kind == PartKind.Lane && IsOnRemoveButton(found.Lane)
                ? new Part(PartKind.Remove, found.Lane) : found;

            bool IsOnRemoveButton(int lane) => Sketch.CanRemove && lane < Sketch.Lanes.Count
                && Point.Distance(GetRemoveButton(lane), point) <= ButtonSize + 1d;
        }

        // Drawing --------------------
        public override void Render(DrawingContext context)
        {
            context.FillRectangle(_board, new Rect(Bounds.Size));
            var (left, right) = Sketch.Pavement;
            context.FillRectangle(
                _pavement, new Rect(new Point(ToScreen(left), Top), new Point(ToScreen(right), Bottom)));

            DrawBox(context, (left, right), _shoulderColor, PartKind.Shoulder);
            DrawBox(context, Sketch.Sides, _sideColor, null);
            foreach (var lane in Sketch.Lanes)
                foreach (var side in new[] { TemplateSketch.GetLeft(lane), TemplateSketch.GetRight(lane) })
                    if (side != Sketch.Sides.Left && side != Sketch.Sides.Right)
                        DrawLine(context, side, Top, Bottom, _edgeColor);
            DrawSpine(context);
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

        private void DrawBox(DrawingContext context, (float Left, float Right) sides, Color color, PartKind? kind)
        {
            var isHeld = kind != null && (_part ?? _hovered)?.Kind == kind;
            context.DrawRectangle(
                null, CreatePen(isHeld ? _hoverColor : color, isHeld ? 2d : 1.4d),
                new Rect(new Point(ToScreen(sides.Left), Top), new Point(ToScreen(sides.Right), Bottom)));
        }

        private void DrawSpine(DrawingContext context)
        {
            var color = (_part ?? _hovered)?.Kind == PartKind.Spine ? _hoverColor : _spineColor;
            DrawLine(context, 0f, EndMargin, Height - EndMargin, color, 2d);
            foreach (var y in new[] { EndMargin, Height - EndMargin })
                context.DrawEllipse(_board, CreatePen(color, 1.6d), new Point(ToScreen(0f), y), 4d, 4d);
        }

        // With an arrow where the vehicles go to.
        private void DrawLane(DrawingContext context, int index)
        {
            var lane = Sketch.Lanes[index];
            var isHeld = (_part ?? _hovered) is { Kind: PartKind.Lane or PartKind.Remove } held && held.Lane == index;
            var color = isHeld ? _hoverColor : _laneColor;
            var x = ToScreen(lane.DeltaPosition);
            var (tip, way) = lane.Direction == LaneDirection.Forward ? (Top + 4d, 1d) : (Bottom - 4d, -1d);
            DrawLine(context, lane.DeltaPosition, Top, Bottom, color, isHeld ? 2.4d : 1.8d);

            var head = new StreamGeometry();
            using (var drawing = head.Open())
            {
                drawing.BeginFigure(new Point(x, tip), true);
                drawing.LineTo(new Point(x - 4d, tip + way * 9d));
                drawing.LineTo(new Point(x + 4d, tip + way * 9d));
                drawing.EndFigure(true);
            }

            context.DrawGeometry(new SolidColorBrush(color), null, head);
            foreach (var y in new[] { Top, Bottom })
                context.DrawEllipse(_board, CreatePen(color, 1.4d), new Point(x, y), 3d, 3d);
        }

        // The line under the pointer, with its measure.
        private void DrawHeld(DrawingContext context)
        {
            if ((_part ?? _hovered) is not { Kind: PartKind.Edge or PartKind.Shoulder } held) return;

            var (width, name) = held.Kind == PartKind.Edge
                ? (Sketch.Lanes[held.Lane].Width, "차선") : (Sketch.Template.Shoulder, "갓길");
            var place = GetPlace(held);
            if (held.Kind == PartKind.Edge) DrawLine(context, place, Top, Bottom, _hoverColor, 2.4d);

            var label = new FormattedText(
                FormattableString.Invariant($"{name} {width} m"), CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, _labelFont, 12d, Brushes.White);
            var size = new Size(label.Width + 10d, label.Height + 2d);
            var x = Math.Clamp(ToScreen(place) - size.Width / 2d, 0d, Width - size.Width);
            var area = new Rect(new Point(x, Height / 2d - size.Height * 1.8d), size);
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

        private void DrawLine(
            DrawingContext context, float side, double from, double to, Color color, double thickness = 1.4d) =>
            context.DrawLine(
                CreatePen(color, thickness), new Point(ToScreen(side), from), new Point(ToScreen(side), to));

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
            if (_isDragging && Drag(_part, ToSide(point) + _grip)) Update();
        }

        private bool Drag(Part part, float place)
        {
            switch (part.Kind)
            {
                case PartKind.Edge: return Sketch.MoveEdge(part.Lane, part.IsRight, place);
                case PartKind.Lane: return Sketch.MoveLane(part.Lane, place);
                case PartKind.Shoulder:
                    return Sketch.SetShoulder(part.IsRight ? place - Sketch.Sides.Right : Sketch.Sides.Left - place);
                case PartKind.Spine:
                    // The lanes stay on the screen, although they are measured from another place now.
                    var shift = Sketch.MoveSpine(place);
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
