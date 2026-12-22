using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.RouteSystem
{
    public class Route<TPosition, TRotation> : Route, ISegment<TPosition, TRotation>
    {
        // Front
        public new INode<TPosition> From => (INode<TPosition>)base.From;
        public new INode<TPosition> To => (INode<TPosition>)base.To;
        public new IEnumerable<INode<TPosition>> Nodes => base.Nodes.Cast<INode<TPosition>>();
        IReadOnlyNode<TPosition> IReadOnlySegment<TPosition>.From => From;
        IReadOnlyNode<TPosition> IReadOnlySegment<TPosition>.To => To;
        IEnumerable<IReadOnlyNode<TPosition>> IReadOnlySegment<TPosition>.Nodes => Nodes;
        /// <summary>
        /// The hinges of all views in the direction of the route. A change of the route leaves the list as it is and
        /// makes a new one.
        /// </summary>
        public IReadOnlyList<Hinge<TPosition, TRotation>> Hinges => _hinges ??= JoinHinges();
        public IDictionary<string, float> Values => EmptySegmentInputs<TPosition>.Values;
        public IList<ControlHandle<TPosition>> Handles => EmptySegmentInputs<TPosition>.Handles;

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
                Notify((int)GeoEvents.Shape);
            }
        }

        // Internal
        private float _epsilon = UniMath.Epsilon;
        private IReadOnlyList<Hinge<TPosition, TRotation>> _hinges;
        internal override float TerminalEpsilon => Epsilon;


        // Content
        public Route() : this(new PathfinderAdapter<TPosition>(new DijkstraPathfinder())) { }
        public Route(IPathfinder<TPosition> pathfinder) : base(Bind(pathfinder)) { }

        private static FindPath Bind(IPathfinder<TPosition> pathfinder)
        {
            if (pathfinder == null) throw new ArgumentNullException(nameof(pathfinder));
            return (INode from, INode to, out Navigation.Path path) =>
            {
                var success = pathfinder.TryPathfind(
                    (IReadOnlyNode<TPosition>)from, new[] { (IReadOnlyNode<TPosition>)to }, out var typed);
                path = typed;
                return success;
            };
        }

        protected override void ValidateNode(INode node)
        {
            if (node is not INode<TPosition>)
                throw new ArgumentException("The node must use the route's position type.", nameof(node));
            base.ValidateNode(node);
        }

        protected override void ValidateSource(ISegment source)
        {
            if (source is not ISegment<TPosition, TRotation>)
                throw new ArgumentException(
                    "The segment must use the route's position and rotation types.", nameof(source));
            base.ValidateSource(source);
        }

        // Shape
        private protected override void OnShapeChanged()
        {
            base.OnShapeChanged();
            _hinges = null;
        }

        private IReadOnlyList<Hinge<TPosition, TRotation>> JoinHinges()
        {
            var hinges = new List<Hinge<TPosition, TRotation>>();
            var start = 0f;
            foreach (var view in Views)
            {
                Add((IReadOnlySegment<TPosition, TRotation>)view.Source, view.IsForward);
                start += view.Source.Length;
            }

            return hinges.AsReadOnly();

            void Add(IReadOnlySegment<TPosition, TRotation> source, bool isForward)
            {
                var isFirst = true;
                foreach (var each in isForward ? source.Hinges : source.Hinges.Reverse())
                {
                    var along = isForward ? each.Distance : source.Length - each.Distance;
                    var hinge = each;
                    if (!isForward && !HingeReader.TryRead(source, along, false, along, out hinge)) continue;

                    // Where two views meet, the way to the next hinge counts.
                    if (isFirst && hinges.Count > 0) hinges.RemoveAt(hinges.Count - 1);
                    isFirst = false;
                    hinges.Add(new Hinge<TPosition, TRotation>(hinge.Position, hinge.Rotation, start + along));
                }
            }
        }

        // Queries
        public bool TryGetPosition(Location location, out TPosition position, float? epsilon = null)
        {
            position = default;
            var tolerance = epsilon ?? Epsilon;
            return TryGetTerminalSegment(location, out var segment, out var local, tolerance)
                && ((IReadOnlySegment<TPosition>)segment).TryGetPosition(local, out position, tolerance);
        }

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
            float? epsilon = null) =>
            TerminalPath.For(this).TryGetLocation(position, startDistance, endDistance,
                out location, out errorSquared, isForward, kind, epsilon);

        public bool TryGetTransform(
            Location location, out TPosition position, out TRotation rotation, float? epsilon = null)
        {
            position = default;
            rotation = default;
            var tolerance = epsilon ?? Epsilon;
            return TryGetTerminalSegment(location, out var segment, out var local, tolerance)
                && ((IReadOnlySegment<TPosition, TRotation>)segment)
                    .TryGetTransform(local, out position, out rotation, tolerance);
        }
    }
}
