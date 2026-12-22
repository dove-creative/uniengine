using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.Geometry
{
    /// <summary>
    /// What a segment has in common with a clip of one: both connect nodes and answer for the places between them.
    /// </summary>
    public abstract class SegmentBase<TPosition, TRotation> : NavSegment, IReadOnlySegment<TPosition, TRotation>
    {
        // Front
        public new INode<TPosition> From => (INode<TPosition>)base.From;
        public new INode<TPosition> To => (INode<TPosition>)base.To;
        public new IEnumerable<INode<TPosition>> Nodes => base.Nodes.Cast<INode<TPosition>>();
        IReadOnlyNode<TPosition> IReadOnlySegment<TPosition>.From => From;
        IReadOnlyNode<TPosition> IReadOnlySegment<TPosition>.To => To;
        IEnumerable<IReadOnlyNode<TPosition>> IReadOnlySegment<TPosition>.Nodes => Nodes;
        /// <summary>
        /// The points of the segment. The Distance of the last one is the Length.
        /// </summary>
        public abstract IReadOnlyList<Hinge<TPosition, TRotation>> Hinges { get; }

        // Control
        public float Epsilon
        {
            get => _epsilon;
            set
            {
                ThrowIfNotEditable();
                Location.ValidateEpsilon(value);
                if (_epsilon == value) return;
                _epsilon = value;
                OnToleranceChanged();
            }
        }

        // Internal
        private float _epsilon = UniMath.Epsilon;


        // Content --------------------
        // Construction
        private protected SegmentBase() : base(0f) { }

        protected override void OnNodeConnecting(ConnectionSide side, INavNode node)
        {
            if (node is not INode<TPosition>)
                throw new ArgumentException("The node must use the same position type as the segment.", nameof(node));
            GeoDependency.Validate(this, node);
        }

        private protected virtual void OnToleranceChanged() => OnUpdated((int)GeoEvents.Shape);

        // Places
        public bool TryGetPosition(Location location, out TPosition position, float? epsilon = null) =>
            TryGetTransform(location, out position, out _, epsilon);

        public bool TryGetTransform(
            Location location, out TPosition position, out TRotation rotation, float? epsilon = null)
        {
            var hint = -1;
            return TryGetTransform(location, ref hint, out position, out rotation, epsilon);
        }

        /// <summary>
        /// Looks first at the piece that the hint names, and leaves there the one that has the place.
        /// </summary>
        internal bool TryGetTransform(
            Location location, ref int hint, out TPosition position, out TRotation rotation, float? epsilon)
        {
            ThrowIfDisposed();
            var tolerance = epsilon ?? Epsilon;
            Location.ValidateEpsilon(tolerance);
            return ReadTransform(location, ref hint, out position, out rotation, tolerance);
        }

        private protected abstract bool ReadTransform(
            Location location, ref int hint, out TPosition position, out TRotation rotation, float epsilon);

        // Locations
        public bool TryGetLocation(
            TPosition position,
            out Location location,
            bool isForward = true,
            LocationKind kind = LocationKind.Distance,
            float? epsilon = null) =>
            TryGetLocation(position, 0f, Location.IsFinite(Length) ? Length : 0f,
                out location, out _, isForward, kind, epsilon);

        public bool TryGetLocation(
            TPosition position,
            float startDistance,
            float endDistance,
            out Location location,
            out double errorSquared,
            bool isForward = true,
            LocationKind kind = LocationKind.Distance,
            float? epsilon = null)
        {
            ThrowIfDisposed();
            var tolerance = epsilon ?? Epsilon;
            var query = new LocationQuery(Length, startDistance, endDistance, isForward, kind, tolerance);
            if (query.HasValidLength) FindLocation(ref query, position, tolerance);
            return query.TryGetResult(out location, out errorSquared);
        }

        private protected abstract void FindLocation(ref LocationQuery query, TPosition position, float epsilon);
    }
}
