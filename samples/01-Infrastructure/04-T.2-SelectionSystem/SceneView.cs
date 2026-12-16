using System;
using System.Numerics;

namespace BlackThunder.UniEngine.Samples.SelectionSystem
{
    // Converts between screen positions, with +Y down, and world positions, with +Y up.
    public sealed class SceneView
    {
        // Front
        public Vector2 Size { get; private set; }
        public Vector2 Origin { get; private set; } // Screen position of the world origin
        public float Scale { get; private set; } = 45f; // Pixels per world unit
        public object Identity => (Scale, Origin);

        // Internal
        private const float MinScale = 18f;
        private const float MaxScale = 160f;
        private const float Margin = 24f;


        // Content
        public Vector2 ToScreen(Vector2 world) => new(Origin.X + world.X * Scale, Origin.Y - world.Y * Scale);
        public Vector2 ToWorld(Vector2 screen) => new((screen.X - Origin.X) / Scale, (Origin.Y - screen.Y) / Scale);

        public bool Contains(Vector2 screen) =>
            screen.X >= 0f && screen.Y >= 0f && screen.X < Size.X && screen.Y < Size.Y;

        public void Resize(Vector2 size) => Size = size;

        public void Fit(Vector2 min, Vector2 max)
        {
            var area = max - min;
            var scale = Math.Min((Size.X - Margin * 2f) / area.X, (Size.Y - Margin * 2f) / area.Y);
            Scale = Math.Clamp(scale, MinScale, MaxScale);
            var center = (min + max) / 2f;
            Origin = new Vector2(Size.X / 2f - center.X * Scale, Size.Y / 2f + center.Y * Scale);
        }

        public void Pan(Vector2 delta) => Origin += delta;

        // Keeps the world position under the anchor in place.
        public void Zoom(Vector2 anchor, float factor)
        {
            var world = ToWorld(anchor);
            Scale = Math.Clamp(Scale * factor, MinScale, MaxScale);
            Origin = new Vector2(anchor.X - world.X * Scale, anchor.Y + world.Y * Scale);
        }
    }
}
