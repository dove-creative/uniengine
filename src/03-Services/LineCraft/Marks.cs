using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// Decides where the marks of an axis lie between its two ends, and what becomes of them when its length changes.
    /// </summary>
    public abstract class Marks
    {
        // Front
        public static Marks None { get; } = At();


        // Content --------------------
        // Construction
        /// <summary>
        /// Divides the axis into equal cells. A longer axis has wider cells.
        /// </summary>
        public static Marks Cells(int count) =>
            count >= 1 ? new CellMarks(count) : throw new ArgumentOutOfRangeException(nameof(count));
        /// <summary>
        /// Divides the axis into equal cells that are as near to the given width as possible. A longer axis has more
        /// cells.
        /// </summary>
        public static Marks Spacing(float width) =>
            width > 0f && !float.IsInfinity(width)
                ? new SpacingMarks(width)
                : throw new ArgumentOutOfRangeException(nameof(width));
        /// <summary>
        /// Puts a mark at each location. What lies outside a short axis comes back when the axis is long enough.
        /// </summary>
        public static Marks At(params Location[] locations)
        {
            if (locations == null) throw new ArgumentNullException(nameof(locations));
            if (locations.Any(each => float.IsNaN(each.Distance) || float.IsInfinity(each.Distance)))
                throw new ArgumentOutOfRangeException(nameof(locations));

            return new FixedMarks(locations.ToArray());
        }

        // Query
        // Distances from the start of the axis, in any order. The axis leaves out what is not between its ends.
        protected internal abstract IEnumerable<float> GetDistances(float length);

        private class CellMarks : Marks
        {
            private readonly int _count;

            public CellMarks(int count) => _count = count;

            protected internal override IEnumerable<float> GetDistances(float length) =>
                Enumerable.Range(1, _count - 1).Select(i => length * i / _count);
        }

        private class SpacingMarks : Marks
        {
            private readonly float _width;

            public SpacingMarks(float width) => _width = width;

            protected internal override IEnumerable<float> GetDistances(float length) =>
                Cells(Math.Max(1, (int)Math.Round(length / _width))).GetDistances(length);
        }

        private class FixedMarks : Marks
        {
            private readonly Location[] _locations;

            public FixedMarks(Location[] locations) => _locations = locations;

            protected internal override IEnumerable<float> GetDistances(float length) =>
                _locations.Select(location => location.ToDistance(length));
        }
    }
}
