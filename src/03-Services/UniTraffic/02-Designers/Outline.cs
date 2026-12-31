using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    // One side of the area of an Avenue, where its white line lies. It ends where the side of the area moves over all
    // at once, because a lane has left there.
    internal class Outline
    {
        // Front --------------------
        public bool IsLeft { get; }
        public float Length => _stops[_stops.Count - 1].Way;
        public IReadOnlyList<Stop> Stops => _stops;
        // How far on the right of it the middle of a line lies that is painted inside.
        public float PaintMiddle => (IsLeft ? 1f : -1f) * DesignLine.DefaultWidth / 2f;

        // A bend, with its distance along the outline and its place in the Avenue.
        public readonly struct Stop
        {
            public readonly float Way;
            public readonly Vector2 Position;
            public readonly SpinePoint Place;
            public DesignPoint Point => AvenueShape.CreatePoint(Position, Place);

            public Stop(float way, Vector2 position, SpinePoint place) =>
                (Way, Position, Place) = (way, position, place);
        }

        // Internal
        private readonly List<Stop> _stops = new();


        // Content --------------------
        // Construction
        public Outline(AvenueShape shape, bool isLeft, IReadOnlyList<SpinePoint> way)
        {
            IsLeft = isLeft;
            var length = 0f;

            foreach (var place in shape.Complete(way))
            {
                var position = shape.GetPosition(place);
                if (_stops.Count > 0) length += Vector2.Distance(_stops[_stops.Count - 1].Position, position);
                _stops.Add(new Stop(length, position, place));
            }
        }
    }
}
