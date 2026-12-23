using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Divides the ground into square regions, each with a Road Builder of its own. After an edit only the regions are
    /// built again where something has changed.
    /// </summary>
    public class BuilderManager : IDisposable
    {
        // Front
        public DesignManager Designs { get; }
        public Model Model { get; }
        /// <summary>
        /// How long and wide a region is.
        /// </summary>
        public float Size { get; }
        /// <summary>
        /// Those of the regions where something lies.
        /// </summary>
        public IReadOnlyCollection<RoadBuilder> Builders => _builders.Values;

        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        private readonly Dictionary<(int X, int Y), RoadBuilder> _builders = new();
        // What the meshes were made of.
        private Dictionary<Design, RoadSheet> _sheets = new();


        // Content --------------------
        /// <summary>
        /// Puts the meshes into a Model at each Update.
        /// </summary>
        public BuilderManager(Model model, DesignManager designs, float size)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            if (model.IsDisposed) throw new ObjectDisposedException(nameof(Model));
            Designs = designs ?? throw new ArgumentNullException(nameof(designs));
            if (!(size > 0f) || float.IsInfinity(size)) throw new ArgumentOutOfRangeException(nameof(size));
            Size = size;
        }

        /// <summary>
        /// Updates the Designs and builds the regions again where they differ from the last time. Returns the Builders
        /// of these regions, also those that have nothing left.
        /// </summary>
        public IReadOnlyList<RoadBuilder> Update()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(BuilderManager));
            Designs.Update();

            var (before, changed) = (_sheets, new List<Design>());
            var stayed = Designs.Designs.Where(before.ContainsKey).ToHashSet();
            _sheets = Designs.Designs.ToDictionary(design => design, design =>
            {
                var neighbors = Designs.GetNeighbors(design);
                if (!before.TryGetValue(design, out var sheet))
                {
                    changed.Add(design);
                    return new RoadSheet(design, neighbors);
                }

                if (sheet.Place(neighbors, stayed)) changed.Add(design);
                return sheet;
            });
            changed.AddRange(before.Keys.Where(design => !stayed.Contains(design)));
            if (changed.Count == 0) return Array.Empty<RoadBuilder>();

            using (Model.Edit()) return changed.SelectMany(FindRegions).Distinct().ToArray().Select(Build).ToArray();
        }

        private IEnumerable<(int X, int Y)> FindRegions(Design design)
        {
            var (left, bottom) = (GetNumber(design.Min.X), GetNumber(design.Min.Y));
            var (right, top) = (GetNumber(design.Max.X), GetNumber(design.Max.Y));
            for (int x = left; x <= right; x++)
                for (int y = bottom; y <= top; y++) yield return (x, y);

            int GetNumber(float place) => (int)MathF.Floor(place / Size);
        }

        private RoadBuilder Build((int X, int Y) region)
        {
            if (!_builders.TryGetValue(region, out var builder))
                _builders.Add(region, builder = new RoadBuilder(
                    Model,
                    new Vector2(region.X * Size, region.Y * Size),
                    new Vector2((region.X + 1) * Size, (region.Y + 1) * Size)));

            builder.Draw(Designs.Designs.Select(design => _sheets[design]));
            if (builder.Element == null) _builders.Remove(region);

            return builder;
        }

        /// <summary>
        /// Takes all meshes out of the Model. The Designs stay.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            if (!Model.IsDisposed)
                foreach (var builder in _builders.Values) builder.Clear();
            _builders.Clear();
            _sheets.Clear();
        }
    }
}
