using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.Landscaping
{
    public class Landscaper<P>
    {
        // Front
        public IReadOnlyList<IPropFactory> PropFactories { get; }
        public IPropPlacer<P> PropPlacer { get; }
        public ILandscapeGeometry<P> Geometry { get; }
        public ILandscapeSpatial<P> Spatial { get; }

        // Internal
        private readonly Random _random;


        // Content
        public Landscaper(
            IEnumerable<IPropFactory> factories,
            IPropPlacer<P> placer,
            ILandscapeGeometry<P> geometry = null,
            int? seed = null,
            ILandscapeSpatial<P> spatial = null)
        {
            if (factories == null) throw new ArgumentNullException(nameof(factories));
            var copy = new List<IPropFactory>(factories);
            if (copy.Count == 0 || copy.Exists(factory => factory == null))
                throw new ArgumentException("At least one non-null factory is required.", nameof(factories));

            PropFactories = copy.AsReadOnly();
            PropPlacer = placer ?? throw new ArgumentNullException(nameof(placer));
            Geometry = geometry ?? DefaultGeometry();
            Spatial = spatial;
            _random = seed.HasValue ? new Random(seed.Value) : new Random();
        }

        // A random flip turns over about half of the props.
        public PointPlaceMachine<P> Point(bool randomFlip = false) =>
            new(this, _random.Next(), randomFlip);
        public LinearPlaceMachine<P> Linear(
            double gap, double randomize = 0, float minAngle = 0, float maxAngle = 0, bool randomFlip = false) =>
            new(this, _random.Next(), gap, randomize, minAngle, maxAngle, randomFlip);
        public PolyPlaceMachine<P> Poly(
            double density, IEnumerable<string> densityTags = null, bool randomFlip = false) =>
            new(this, _random.Next(), density, densityTags, randomFlip);

        private ILandscapeGeometry<P> DefaultGeometry()
        {
            if (typeof(P) == typeof(Vector2)) return (ILandscapeGeometry<P>)(object)new LandscapeGeometry2D();
            if (typeof(P) == typeof(Vector3)) return (ILandscapeGeometry<P>)(object)new LandscapeGeometry3D();
            throw new ArgumentException("Supply geometry for this position type.", "geometry");
        }
    }
}
