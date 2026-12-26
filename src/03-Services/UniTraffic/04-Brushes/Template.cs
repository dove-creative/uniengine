using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A kind of road: the lanes that lie beside the Spine from one end to the other, and the shoulder outside of
    /// them. It does not change, so a road can always be drawn with it.
    /// </summary>
    public class Template
    {
        // Front
        public IReadOnlyList<LaneData> Lanes { get; }
        /// <summary>
        /// The Shoulder of the Avenues.
        /// </summary>
        public float Shoulder { get; }


        // Content --------------------
        // Construction
        public Template(float shoulder, params LaneData[] lanes)
        {
            if (!(shoulder >= 0f) || float.IsInfinity(shoulder))
                throw new ArgumentOutOfRangeException(nameof(shoulder));
            if (lanes == null) throw new ArgumentNullException(nameof(lanes));
            if (lanes.Length == 0) throw new ArgumentException("A road has a lane.", nameof(lanes));
            if (lanes.Any(lane => !(MathF.Abs(lane.DeltaPosition) < float.PositiveInfinity)
                || !(lane.Width > 0f) || float.IsInfinity(lane.Width)))
                throw new ArgumentException("A lane has a place and a width.", nameof(lanes));

            var ways = lanes.Select(lane => new LaneWay((0f, lane.DeltaPosition), (1f, lane.DeltaPosition), lane.Width))
                .ToArray();
            if (ways.Where((way, i) => ways.Skip(i + 1).Any(way.Overlaps)).Any())
                throw new ArgumentException("Two lanes would overlap.", nameof(lanes));

            (Shoulder, Lanes) = (shoulder, Array.AsReadOnly((LaneData[])lanes.Clone()));
        }

        // Others --------------------
        internal bool IsLike(Template other) => Shoulder == other.Shoulder && Lanes.SequenceEqual(other.Lanes);

        internal Template WithShoulder(float shoulder) => new(shoulder, Lanes.ToArray());

        // With another one like the outermost lane, right beside it.
        internal Template WithLane(bool isRight)
        {
            var order = Lanes.OrderBy(lane => lane.DeltaPosition).ToArray();
            var next = isRight ? order[^1] : order[0];
            var lane = new LaneData(
                next.DeltaPosition + (isRight ? next.Width : -next.Width), next.Direction, next.Width);
            return new Template(Shoulder, (isRight ? Lanes.Append(lane) : Lanes.Prepend(lane)).ToArray());
        }

        // Either the others stay where they are, or those outside of it close up to the Spine. A lane that lies on the
        // Spine makes room on both sides of it.
        internal Template WithoutLane(int index, bool isClosed = false)
        {
            var gone = Lanes[index];
            var (left, right) = (gone.DeltaPosition - gone.Width / 2f, gone.DeltaPosition + gone.Width / 2f);
            var (toRight, toLeft) = isClosed
                ? (MathF.Min(right, 0f) - MathF.Min(left, 0f), MathF.Max(right, 0f) - MathF.Max(left, 0f)) : (0f, 0f);

            return new Template(Shoulder, Lanes.Where((_, i) => i != index).Select(lane => new LaneData(
                lane.DeltaPosition + (lane.DeltaPosition < gone.DeltaPosition ? toRight : -toLeft),
                lane.Direction, lane.Width)).ToArray());
        }

        /// <summary>
        /// Writes it as it stands in TDL, such as (-1.5b, 1.5f) WIDTH 3 SHOULDER 1.
        /// </summary>
        public override string ToString() => TemplateKind.Write(this);
    }
}
