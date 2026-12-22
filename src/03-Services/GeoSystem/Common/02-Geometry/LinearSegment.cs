using System;
using System.Collections.Generic;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.GeoSystem.Geometry
{
    /// <summary>
    /// A straight segment, whose hinges are both ends.
    /// </summary>
    public abstract class LinearSegment<TPosition, TRotation> : Segment<TPosition, TRotation>
    {
        // Front
        /// <summary>
        /// Both ends, which stay the same list for the life of the segment.
        /// </summary>
        public override IReadOnlyList<Hinge<TPosition, TRotation>> Hinges => _readOnlyHinges;

        // Internal
        private readonly List<Hinge<TPosition, TRotation>> _hinges = new(2);
        private readonly IReadOnlyList<Hinge<TPosition, TRotation>> _readOnlyHinges;


        // Content
        protected LinearSegment(ISegmentSpace<TPosition, TRotation> space) : base(space) =>
            _readOnlyHinges = _hinges.AsReadOnly();

        protected override int OnNodeConnected(INavNode node)
        {
            node.EventHub.Connect(this)
                .OnUpdatedWhere(events => (events & (int)GeoEvents.Shape) != 0, () =>
                {
                    UpdateShape();
                    OnUpdated((int)GeoEvents.Shape);
                });
            UpdateShape();
            return (int)GeoEvents.Shape;
        }

        protected override int OnNodeDisconnected(INavNode node)
        {
            node.EventHub.Disconnect(this);
            UpdateShape();
            return (int)GeoEvents.Shape;
        }

        protected void UpdateShape() => Length = BuildHinges(
            From == null || To == null ? Array.Empty<TPosition>() : new[] { From.Position, To.Position }, _hinges);
    }
}
