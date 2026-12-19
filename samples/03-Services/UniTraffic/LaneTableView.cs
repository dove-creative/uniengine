using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // Draws the lane table of a road: green arrows for lanes, orange lines for zones, and a square where a piece starts
    // or ends. The cyan line is the baseline.
    internal class LaneTableView : Control
    {
        // Front
        public Road Road
        {
            get => _road;
            set
            {
                _road = value;
                InvalidateVisual();
            }
        }

        // Internal --------------------
        private Road _road;

        // Layout
        private const double RowHeight = 34d;
        private const int MostRows = 5;
        private const double NumberWidth = 24d;
        private const double ArrowGap = 16d;
        private const double ShortArrow = 11d;

        // Style
        private static readonly IBrush _laneBrush = new SolidColorBrush(Color.Parse("#6BEE8A"));
        private static readonly IBrush _zoneBrush = new SolidColorBrush(Color.Parse("#EDA61C"));
        private static readonly IBrush _numberBrush = new SolidColorBrush(Color.Parse("#A9B2BC"));
        private static readonly IPen _cellPen = new Pen(new SolidColorBrush(Color.Parse("#E8E8E6")), 1.6d);
        private static readonly IPen _baselinePen = new Pen(new SolidColorBrush(Color.Parse("#2ED3E6")), 2.4d);


        // Content --------------------
        public LaneTableView() => Height = RowHeight * MostRows + 4d;

        public override void Render(DrawingContext context)
        {
            if (Road == null) return;

            var scale = (Bounds.Width - NumberWidth - 2d) / Road.Length;
            foreach (var row in Road.Rows)
            {
                DrawNumber(context, row);
                foreach (var cell in row.Cells) DrawCell(context, cell, GetArea(cell, scale));
            }

            var y = 2d + (Road.Pivot.Row + Road.Pivot.Ratio) * RowHeight;
            context.DrawLine(_baselinePen, new Point(NumberWidth, y), new Point(Bounds.Width - 2d, y));
        }

        private static Rect GetArea(Cell cell, double scale) => new(
            NumberWidth + cell.From * scale, 2d + cell.Row.Index * RowHeight, (cell.To - cell.From) * scale, RowHeight);

        private static void DrawNumber(DrawingContext context, Row row)
        {
            var text = new FormattedText(
                row.Index.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 13d,
                _numberBrush);
            context.DrawText(text, new Point(4d, 2d + row.Index * RowHeight + (RowHeight - text.Height) / 2d));
        }

        // Cells --------------------
        private static void DrawCell(DrawingContext context, Cell cell, Rect area)
        {
            context.DrawRectangle(_cellPen, area);

            if (cell.Slant is not { } slant)
            {
                DrawWhole(context, cell.Left, area);
                return;
            }

            // The left piece lies above the diagonal, and the corner between its two sides is where it is widest.
            var isDown = slant == Slant.Right;
            var (from, to) = isDown ? (area.TopLeft, area.BottomRight) : (area.BottomLeft, area.TopRight);
            context.DrawLine(_cellPen, from, to);
            DrawPart(context, cell.Left, GetMiddle(from, to, isDown ? area.TopRight : area.TopLeft), isDown);
            DrawPart(context, cell.Right, GetMiddle(from, to, isDown ? area.BottomLeft : area.BottomRight), isDown);
        }

        private static Point GetMiddle(Point a, Point b, Point c) =>
            new((a.X + b.X + c.X) / 3d, (a.Y + b.Y + c.Y) / 3d);

        private static void DrawWhole(DrawingContext context, Piece piece, Rect area)
        {
            var gap = new Vector(Math.Min(ArrowGap, area.Width / 4d), 0d);
            var (from, to) = (area.Center.WithX(area.Left) + gap, area.Center.WithX(area.Right) - gap);
            if (piece.Kind == PieceKind.Zone) context.DrawLine(GetPen(piece), from, to);
            else if (piece.Kind == PieceKind.Lane) DrawArrow(context, piece, from, to);
        }

        private static void DrawPart(DrawingContext context, Piece piece, Point middle, bool isDown)
        {
            if (piece.Kind == PieceKind.Empty) return;

            // A lane that moves over to the next row lies in both of them.
            if (piece.Cells.Count > 1)
            {
                var way = new Vector(ShortArrow, isDown ? ShortArrow : -ShortArrow) * 0.6d;
                DrawArrow(context, piece, middle - way, middle + way);
                return;
            }

            var half = new Vector(ShortArrow, 0d);
            context.DrawLine(GetPen(piece), middle - half, middle + half);
            var end = piece.Next == null ? middle + half : middle - half;
            context.FillRectangle(GetPen(piece).Brush, new Rect(end - new Vector(4d, 4d), new Size(8d, 8d)));
        }

        // The pieces go along the baseline, and the arrows the way that the vehicles drive.
        private static void DrawArrow(DrawingContext context, Piece piece, Point from, Point to)
        {
            if (piece.Direction == LaneDirection.Backward) (from, to) = (to, from);
            context.DrawLine(GetPen(piece), from, to);

            var way = (to - from) / Point.Distance(from, to);
            var side = new Vector(-way.Y, way.X);
            var head = new StreamGeometry();
            using (var drawing = head.Open())
            {
                drawing.BeginFigure(to + way * 3d, true);
                drawing.LineTo(to - way * 6d + side * 4.5d);
                drawing.LineTo(to - way * 6d - side * 4.5d);
                drawing.EndFigure(true);
            }

            context.DrawGeometry(_laneBrush, null, head);
        }

        private static Pen GetPen(Piece piece) =>
            new(piece.Kind == PieceKind.Zone ? _zoneBrush : _laneBrush, 2.2d);
    }
}
