using System;
using System.Collections.Generic;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.UniEngine.Tests
{
    /// <summary>
    /// A segment that has a length for searches, but no hinges and so no place.
    /// </summary>
    internal class ShapelessSegment<TPosition, TRotation> : Segment<TPosition, TRotation>
    {
        private class NoSpace : ISegmentSpace<TPosition, TRotation>
        {
            public bool IsFinite(TPosition position) => false;
            public double GetDistanceSquared(TPosition from, TPosition to) => throw new NotSupportedException();
            public TRotation GetRotation(TPosition from, TPosition to) => throw new NotSupportedException();
            public TRotation Reverse(TRotation rotation) => throw new NotSupportedException();
            public TPosition Lerp(TPosition from, TPosition to, double rate) => throw new NotSupportedException();
            public double GetNearestRate(TPosition from, TPosition to, TPosition position) =>
                throw new NotSupportedException();
        }

        public override IReadOnlyList<Hinge<TPosition, TRotation>> Hinges =>
            Array.Empty<Hinge<TPosition, TRotation>>();


        public ShapelessSegment(float length = 1f) : base(new NoSpace()) => Length = length;
        public void SetLength(float length) => Length = length;

        // Its length does not come from the nodes.
        protected override int OnNodeConnected(INavNode node) => 0;
        protected override int OnNodeDisconnected(INavNode node) => 0;
    }
}
