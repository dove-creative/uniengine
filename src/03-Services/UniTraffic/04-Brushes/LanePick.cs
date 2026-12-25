using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Some lanes that lie beside each other at a place of a road, from which another road can branch off. That one has
    /// the same lanes, and the first road keeps them as well.
    /// </summary>
    public class LanePick
    {
        // Front
        public Avenue Avenue { get; }
        /// <summary>
        /// How far along the Spine the place lies. At 0 and at its Length it is an end of the road.
        /// </summary>
        public float Along { get; }
        /// <summary>
        /// From the left of the Spine to its right.
        /// </summary>
        public IReadOnlyList<Lane> Lanes { get; }
        /// <summary>
        /// The middle between the outer edges of the lanes.
        /// </summary>
        public Vector2 Position => Avenue.Spine.GetPosition((Along, _middle));

        // Internal
        // The end of the road where the place lies, if it lies at one.
        internal SpineSide? Side =>
            Along == 0f ? SpineSide.Start : Along == Avenue.Spine.Length ? SpineSide.End : (SpineSide?)null;
        private readonly float _middle;


        // Content
        public LanePick(Avenue avenue, float along, params Lane[] lanes)
        {
            Avenue = avenue ?? throw new ArgumentNullException(nameof(avenue));
            if (lanes == null) throw new ArgumentNullException(nameof(lanes));
            if (avenue.IsDisposed) throw new ArgumentException("The Avenue is disposed.", nameof(avenue));
            Along = avenue.Spine.Tidy((along, 0f)).Along;

            var there = FindLanes(avenue, Along);
            var first = there.FindIndex(lanes.Contains);
            var picked = first < 0 ? Array.Empty<Lane>() : there.Skip(first).Take(lanes.Length).ToArray();
            if (picked.Length == 0 || !lanes.All(picked.Contains))
                throw new ArgumentException("The lanes lie beside each other at the place.", nameof(lanes));

            Lanes = picked;
            var (left, right) = (avenue.GetWay(picked[0]), avenue.GetWay(picked[^1]));
            _middle = (left.GetSide(Along) - left.Width / 2f + right.GetSide(Along) + right.Width / 2f) / 2f;
        }

        // All that reach a place of the road, from the left to the right.
        internal static List<Lane> FindLanes(Avenue avenue, float along) => avenue.Lanes
            .Select(lane => (Lane: lane, Way: avenue.GetWay(lane)))
            .Where(each => each.Way.From.Along <= along && along <= each.Way.To.Along)
            .OrderBy(each => each.Way.GetSide(along)).Select(each => each.Lane).ToList();
    }
}
