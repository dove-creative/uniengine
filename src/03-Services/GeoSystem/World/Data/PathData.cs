using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.GeoSystem.World
{
    public record PathData : GeoData
    {
        // Front
        public override GeoEntity Entity => GeoEntity.Path;
        public ulong From { get; init; }
        /// <summary>
        /// The Segments along the way. Each one leads to its other end.
        /// </summary>
        public GeoList<ulong> Arrows { get; init; }
        internal override IEnumerable<ulong> Sources => Arrows.Prepend(From);


        // Content
        /// <summary>
        /// Whether each Segment leads on from where the one before it ends.
        /// </summary>
        internal bool IsContinuous(Func<ulong, GeoData> find)
        {
            var current = From;
            if (find(current) is not NodeData) return false;

            foreach (var id in Arrows)
            {
                if (find(id) is not SegmentData segment || segment.From == 0 || segment.To == 0) return false;
                if (segment.From != current && segment.To != current) return false;
                current = segment.From == current ? segment.To : segment.From;
            }

            return true;
        }
    }
}
