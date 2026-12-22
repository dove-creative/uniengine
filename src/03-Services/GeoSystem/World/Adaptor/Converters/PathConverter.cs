using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Converts a Path. It never changes, and goes as soon as its Segments do not lead on to each other any more.
    /// </summary>
    internal class PathConverter : GeoConverter<Path, PathData>
    {
        // Content
        public PathConverter() : base(GeoKinds.Path, GeoEntity.Path) { }

        protected override Path Create(GeoObjectReader reader, ulong id, PathData data)
        {
            var from = reader.Get<INavNode>(data.From);
            var arrows = new List<Arrow>();
            IReadOnlyNavNode current = from;

            foreach (var each in data.Arrows)
            {
                var segment = reader.Get<IReadOnlyNavSegment>(each);
                current = segment.GetCounterNode(current)
                    ?? throw new InvalidOperationException($"The Path {id} leads on into nothing.");
                arrows.Add(new Arrow(segment, current));
            }

            return new Path(from, arrows);
        }

        protected override PathData Write(GeoObjectWriter writer, ulong id, Path path) => new()
        {
            Kind = Kind,
            From = writer.GetId(path.From),
            Arrows = writer.GetIds(path.Arrows.Select(arrow => arrow.Segment)),
        };

        public override bool IsGone(object target)
        {
            var path = (Path)target;
            var current = path.From;
            if (current.IsDisposed) return true;

            foreach (var arrow in path.Arrows)
            {
                var segment = arrow.Segment;
                var isConnected = !segment.IsDisposed
                    && ((ReferenceEquals(segment.From, current) && ReferenceEquals(segment.To, arrow.To))
                        || (ReferenceEquals(segment.To, current) && ReferenceEquals(segment.From, arrow.To)));
                if (!isConnected) return true;
                current = arrow.To;
            }

            return false;
        }
    }
}
