using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// What an Avenue, a Junction or the joint between two Avenues has on the ground: outlines and lines in absolute
    /// positions, made with GeoSystem. Neighbors lie on each other a little, and whoever draws them joins them. It
    /// never changes: after an edit there is another one, and the one before is disposed.
    /// </summary>
    public class Design
    {
        // Front --------------------
        /// <summary>
        /// From outer line to outer line. Inside of it the outer lines of its neighbors are not painted.
        /// </summary>
        public IReadOnlyList<Area> Areas { get; }
        /// <summary>
        /// The same with the shoulders.
        /// </summary>
        public IReadOnlyList<Area> Pavement { get; }
        public IReadOnlyList<DesignLine> Lines { get; }
        public IReadOnlyList<DesignHatching> Hatchings { get; }

        // Property
        /// <summary>
        /// The smallest coordinates of everything.
        /// </summary>
        public Vector2 Min { get; }
        /// <summary>
        /// The largest coordinates of everything.
        /// </summary>
        public Vector2 Max { get; }
        public bool IsEmpty => Pavement.Count == 0;


        // Content --------------------
        internal Design(DesignSketch sketch)
        {
            (Areas, Pavement) = (sketch.Areas.ToArray(), sketch.Pavement.ToArray());
            (Lines, Hatchings) = (sketch.Lines.ToArray(), sketch.Hatchings.ToArray());
            // Everything that is painted lies on the pavement.
            if (!IsEmpty) (Min, Max) = (
                Pavement.Select(area => area.Min).Aggregate(Vector2.Min),
                Pavement.Select(area => area.Max).Aggregate(Vector2.Max));
        }

        internal void Dispose()
        {
            foreach (var segment in Areas.Concat(Pavement).SelectMany(area => area.Outline)
                .Concat(Lines.Select(line => line.Path.Segment))
                .Concat(Hatchings.SelectMany(hatching => new[] { hatching.Left.Segment, hatching.Right.Segment }))
                .Distinct().Cast<Segment>())
            {
                var nodes = new[] { segment.From, segment.To };
                segment.Dispose();
                foreach (var node in nodes.Cast<IDisposable>()) node.Dispose();
            }
        }
    }
}
