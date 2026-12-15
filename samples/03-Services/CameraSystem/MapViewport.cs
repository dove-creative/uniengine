using System.Globalization;
using Avalonia;
using Avalonia.Media;
using BlackThunder.UniEngine.CameraSystem;
using Vector2 = System.Numerics.Vector2;

namespace BlackThunder.UniEngine.Samples.CameraSystem
{
    internal class MapViewport : SceneViewport
    {
        // Internal --------------------
        // Scene
        private readonly MapDemoScene _scene;

        // Style
        private static readonly IBrush _outside = new SolidColorBrush(Color.Parse("#0C1522"));
        private static readonly IBrush _ground = new SolidColorBrush(Color.Parse("#1B2A3C"));
        private static readonly IBrush _building = new SolidColorBrush(Color.Parse("#4B6480"));
        private static readonly IBrush _tower = new SolidColorBrush(Color.Parse("#8EA4BF"));
        private static readonly IBrush _park = new SolidColorBrush(Color.Parse("#2F6B57"));
        private static readonly IBrush _edge = new SolidColorBrush(Color.Parse("#64CDE5"));
        private static readonly IBrush _seen = new SolidColorBrush(Color.Parse("#E9F1FA"));
        private static readonly IBrush _label = new SolidColorBrush(Color.Parse("#E9F1FA"));
        private static readonly IBrush _shade = new SolidColorBrush(Color.Parse("#B30C1522"));
        private static readonly Typeface _typeface = new("Segoe UI, Malgun Gothic");


        // Content --------------------
        // Construction
        public MapViewport(MapDemoScene scene) : base(scene) => _scene = scene;

        public override void Refresh() => InvalidateVisual();

        private Rect ToRect(Viewport viewport) => new(
            viewport.Position.X, Bounds.Height - viewport.Position.Y - viewport.Size.Y,
            viewport.Size.X, viewport.Size.Y);

        // Applies a view to the drawing, as a camera of an engine would take it over.
        private Matrix CreateTransform(CameraView2D view)
        {
            var center = ToRect(view.Viewport).Center;
            var scale = view.Viewport.Size.Y / view.Height;
            return Matrix.CreateTranslation(-view.Center.X, -view.Center.Y)
                * Matrix.CreateScale(scale, -scale)
                * Matrix.CreateTranslation(center.X, center.Y);
        }

        // Drawing
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            var map = CreateTransform(_scene.Map.View);
            DrawWorld(context, _scene.Map.View, map);
            foreach (var (name, position) in CityMap.Places) DrawPlace(context, name, ToPoint(position, map));

            if (_scene.Anchor is { } anchor) DrawAnchor(context, ToPoint(anchor, map));

            DrawMinimap(context);
        }

        private void DrawWorld(DrawingContext context, CameraView2D view, Matrix transform)
        {
            var screen = ToRect(view.Viewport);
            context.FillRectangle(_outside, screen);
            context.FillRectangle(_ground, ToRect(_scene.World.Center, _scene.World.Size, transform));
            foreach (var lot in CityMap.Lots)
            {
                var rect = ToRect(lot.Center, lot.Size, transform);
                if (!rect.Intersects(screen)) continue;

                context.FillRectangle(
                    lot.Kind switch { LotKind.Park => _park, LotKind.Tower => _tower, _ => _building }, rect);
            }

            var pen = new Pen(_edge, 2d, _scene.HasBounds ? null : DashStyle.Dash);
            context.DrawRectangle(pen, ToRect(_scene.World.Center, _scene.World.Size, transform));
        }

        private void DrawPlace(DrawingContext context, string name, Point position)
        {
            var text = new FormattedText(
                name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, 13d, _label);
            var rect = new Rect(
                position.X - text.Width / 2d - 7d, position.Y - text.Height / 2d - 3d,
                text.Width + 14d, text.Height + 6d);
            context.DrawRectangle(_shade, null, rect, 5d, 5d);
            context.DrawText(text, rect.Position + new Vector(7d, 3d));
        }

        private void DrawMinimap(DrawingContext context)
        {
            var view = _scene.Minimap.View;
            var screen = ToRect(view.Viewport);
            var transform = CreateTransform(view);
            using (context.PushClip(screen))
            {
                DrawWorld(context, view, transform);
                var map = _scene.Map;
                context.DrawRectangle(new Pen(_seen, 2d), ToRect(map.View.Center, map.VisibleSize, transform));
            }

            context.DrawRectangle(new Pen(_label, 1d), screen);
        }

        private Point ToPoint(Vector2 world, Matrix transform) => new Point(world.X, world.Y).Transform(transform);

        private Rect ToRect(Vector2 center, Vector2 size, Matrix transform) => new Rect(
            center.X - size.X / 2f, center.Y - size.Y / 2f, size.X, size.Y).TransformToAABB(transform);
    }
}
