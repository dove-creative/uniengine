using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Landscaping
{
    public class PolyPlaceMachine<P> : PlaceMachine<P>
    {
        // Front
        public double Density { get; }
        public float DensityRadius { get; }
        public IReadOnlyList<string> DensityTags { get; }
        public int CandidateCount { get; private set; }
        public int RejectedCount { get; private set; }
        public IReadOnlyList<P> Points { get; }
        public bool HasPreview { get; private set; }
        public P PreviewPoint { get; private set; }

        // Internal
        protected override bool CanCommit => Geometry.TryCreatePolygon(_points, out _);
        private readonly List<P> _points = new();
        private readonly Dictionary<int, IReadOnlyList<string>> _createdTags = new();
        private readonly ILandscapeSpatial<P> _spatial;


        // Content --------------------
        // Construction
        internal PolyPlaceMachine(
            Landscaper<P> landscaper,
            int seed,
            double density,
            IEnumerable<string> densityTags,
            bool randomFlip) : base(landscaper, seed, randomFlip)
        {
            if (double.IsNaN(density) || double.IsInfinity(density) || density < 0)
                throw new ArgumentOutOfRangeException(nameof(density));
            Density = density;
            DensityRadius = density == 0 ? 0 : (float)(1 / Math.Sqrt(density));
            if (!float.IsFinite(DensityRadius)) throw new ArgumentOutOfRangeException(nameof(density));
            _spatial = landscaper.Spatial;
            if (density > 0 && _spatial == null)
                throw new ArgumentException("Poly placement requires a spatial service.", nameof(landscaper));

            if (densityTags != null)
            {
                var tags = new List<string>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var tag in densityTags)
                {
                    if (tag == null) throw new ArgumentException("Tags cannot contain null.", nameof(densityTags));
                    if (seen.Add(tag)) tags.Add(tag);
                }

                DensityTags = tags.AsReadOnly();
            }

            Points = _points.AsReadOnly();
        }

        // Outline
        public void AddPreview(P point)
        {
            RequireEditing();
            Geometry.Validate(point);
            PreviewPoint = point;
            HasPreview = true;
            Refresh();
        }

        public void Decide()
        {
            RequireEditing();
            if (!HasPreview) return;
            AddPoint(PreviewPoint);
            HasPreview = false;
            Refresh();
        }

        public void RemoveLastPoint()
        {
            RequireEditing();
            if (_points.Count != 0) _points.RemoveAt(_points.Count - 1);
            Refresh();
        }

        // Starts and places a whole outline, looking for room only once instead of at every corner.
        // The props are the same as after deciding the corners one by one, and so is a task that could not be placed.
        public bool Place(IReadOnlyList<P> outline)
        {
            if (outline == null) throw new ArgumentNullException(nameof(outline));
            foreach (var point in outline) Geometry.Validate(point);

            StartWithoutPreview();
            foreach (var point in outline) AddPoint(point);
            return Place();
        }

        private void AddPoint(P point)
        {
            if (_points.Count == 0 || Geometry.Distance(_points[_points.Count - 1], point) > 0) _points.Add(point);
        }

        // Preview
        protected override void OnStart(P point) => _points.Add(point);

        protected override IReadOnlyList<P> GetPositions(bool committing)
        {
            var outline = new List<P>(_points);
            if (!committing && HasPreview
                && (outline.Count == 0 || Geometry.Distance(outline[outline.Count - 1], PreviewPoint) > 0))
                outline.Add(PreviewPoint);
            if (!Geometry.TryCreatePolygon(outline, out var polygon)) return Array.Empty<P>();

            var expected = polygon.Area * Density;
            if (double.IsNaN(expected) || expected >= int.MaxValue)
                throw new InvalidOperationException("The polygon contains too many props.");
            var count = (int)Math.Floor(expected);
            if (SlotRandom(0, 3).NextDouble() < expected - count) count++;
            var result = new List<P>(count);
            for (var index = 0; index < count; index++)
            {
                var random = SlotRandom(index, 4);
                result.Add(polygon.Sample(random.NextDouble(), random.NextDouble(), random.NextDouble()));
            }

            return result;
        }

        protected override void FillSlots(IReadOnlyList<P> points)
        {
            CandidateCount = points.Count;
            RejectedCount = 0;
            if (points.Count == 0) return;
            if (!_spatial.Space.IsValid) throw new ObjectDisposedException("Spatial space");

            // The space can still hold these props at their previous points, so they are compared as points instead.
            var own = new HashSet<object>(SpatialSubjectComparer.Instance);
            for (var index = 0; index < points.Count; index++)
                if (GetProp(index) != null) own.Add(GetCollider(index).Subject);

            // Candidates near each other are also at a similar distance from the first one, so each is compared
            // only with those in its own ring around that point and in the rings next to it.
            var rings = new Dictionary<long, List<(P Point, IReadOnlyList<string> Tags)>>();
            for (var index = 0; index < points.Count; index++)
            {
                var tags = GetTags(index);
                if (IsCrowded(points[index], DensityTags ?? tags))
                {
                    ReleaseProp(index);
                    RejectedCount++;
                    continue;
                }

                if (GetProp(index) == null) tags = Create(index);
                MoveProp(index, points[index]);

                var key = GetRing(points[index]);
                if (!rings.TryGetValue(key, out var ring))
                    rings.Add(key, ring = new List<(P Point, IReadOnlyList<string> Tags)>());
                ring.Add((points[index], tags));
            }

            // A ring is a little wider than the radius, so rounding cannot put close candidates two rings apart.
            long GetRing(P point) => (long)(Geometry.Distance(points[0], point) / (DensityRadius * 1.1));

            // The tags of a rejected candidate stay known, so its prop is not made again until it fits.
            IReadOnlyList<string> GetTags(int index)
            {
                if (GetProp(index) != null) return GetCollider(index).Tags;
                if (DensityTags != null) return null;
                return _createdTags.TryGetValue(index, out var tags) ? tags : Create(index);
            }

            IReadOnlyList<string> Create(int index)
            {
                CreateProp(index);
                var collider = GetCollider(index);
                own.Add(collider.Subject);
                return _createdTags[index] = collider.Tags;
            }

            bool IsCrowded(P point, IReadOnlyList<string> required)
            {
                var key = GetRing(point);
                for (var near = key - 1; near <= key + 1; near++)
                {
                    if (!rings.TryGetValue(near, out var ring)) continue;
                    foreach (var (other, tags) in ring)
                        if (Geometry.Distance(other, point) <= DensityRadius && HasTags(tags, required)) return true;
                }

                var nearby = _spatial.FindNearby(point, DensityRadius)
                    ?? throw new InvalidOperationException("The spatial service returned no collection.");
                foreach (var other in nearby)
                    if (other != null && other.IsValid && !own.Contains(other.Subject) && HasTags(other.Tags, required))
                        return true;

                return false;
            }
        }

        private ColliderHandle<P> GetCollider(int index)
        {
            var collider = (GetProp(index) as ISpatialProp<P>)?.Collider;
            if (collider == null || !collider.IsValid || !ReferenceEquals(collider.Space, _spatial.Space))
                throw new InvalidOperationException("Each Poly prop needs a live collider in the supplied space.");
            return collider;
        }

        private bool HasTags(IReadOnlyList<string> actual, IReadOnlyList<string> required)
        {
            foreach (var tag in required)
                if (!actual.Contains(tag)) return false;

            return true;
        }
    }
}
