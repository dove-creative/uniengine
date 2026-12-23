using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// What an Avenue, a Junction or the joint between two Avenues looks like on the ground, in absolute positions. It
    /// never changes: after an edit there is another one.
    /// </summary>
    public class Design
    {
        // Front
        /// <summary>
        /// The pavement and the hatchings on it.
        /// </summary>
        public IReadOnlyList<DesignFace> Faces { get; }
        /// <summary>
        /// What is painted: the lines beside the lanes, along the outlines and across the lanes.
        /// </summary>
        public IReadOnlyList<DesignLine> Lines { get; }
        /// <summary>
        /// The smallest coordinates of everything.
        /// </summary>
        public Vector2 Min { get; }
        /// <summary>
        /// The largest coordinates of everything.
        /// </summary>
        public Vector2 Max { get; }
        public bool IsEmpty => Parts.Count == 0;

        // Internal
        // Everything that can be drawn, with the lines as faces.
        internal IReadOnlyList<DesignFace> Parts { get; }


        // Content
        internal Design(IEnumerable<DesignFace> faces, IEnumerable<DesignLine> lines)
        {
            Faces = faces.Where(face => face != null).ToArray();
            Lines = lines.Where(line => line.Points.Count > 1).ToArray();
            Parts = Faces.Concat(Lines.Select(line => line.CreateFace())).ToArray();
            if (IsEmpty) return;

            var positions = Parts.SelectMany(part => part.Points).Select(point => point.Position).ToArray();
            (Min, Max) = (positions.Aggregate(Vector2.Min), positions.Aggregate(Vector2.Max));
        }
    }
}
