using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Makes the mesh of one square region of the ground. Whatever goes over its border is cut there, and goes on in
    /// the next region without a gap.
    /// </summary>
    public class RoadBuilder
    {
        // Front --------------------
        // Region
        public float Left { get; }
        public float Bottom { get; }
        public float Width { get; }
        public float Height { get; }

        /// <summary>
        /// The mesh, whose materials are those of RoadMaterial. The ground is the plane of X and Z. After each change
        /// in the region there is another Element, and none when nothing lies there.
        /// </summary>
        public Element Element { get; private set; }

        // Internal
        // What lies above something else has to be a little higher to be seen.
        private const float HatchHeight = 0.005f;
        private const float WhiteHeight = 0.01f;
        private const float YellowHeight = 0.012f;
        private readonly Model _model;
        private readonly Vector2 _min;
        private readonly Vector2 _max;


        // Content --------------------
        internal RoadBuilder(Model model, Vector2 min, Vector2 max)
        {
            (_model, _min, _max) = (model, min, max);
            (Left, Bottom, Width, Height) = (min.X, min.Y, max.X - min.X, max.Y - min.Y);
        }

        internal void Draw(IEnumerable<Design> designs)
        {
            var cutter = new RegionCutter(_min, _max);
            foreach (var design in designs)
                if (Touches(design))
                    foreach (var part in design.Parts) cutter.Add(part, GetHeight(part.Material));

            Clear();
            if (cutter.Complete() is { } data) Element = _model.CreateElement(data);
        }

        internal bool Touches(Design design) => design.Min.X < _max.X && design.Min.Y < _max.Y
            && design.Max.X > _min.X && design.Max.Y > _min.Y;

        private static float GetHeight(RoadMaterial material) => material switch
        {
            RoadMaterial.Pavement => 0f,
            RoadMaterial.WhiteHatch or RoadMaterial.YellowHatch => HatchHeight,
            RoadMaterial.Yellow => YellowHeight,
            _ => WhiteHeight,
        };

        internal void Clear()
        {
            Element?.Dispose();
            Element = null;
        }
    }
}
