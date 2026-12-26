using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // The kind of road that is edited now. A Template does not change, so each edit makes a new one. All places are
    // measured from the Spine to the right, and lanes get wider and move in steps. The lanes keep their order.
    internal class TemplateSketch
    {
        // Front --------------------
        public Template Template { get; private set; }
        // From the left to the right.
        public IReadOnlyList<LaneData> Lanes => Template.Lanes;
        // The edges of the outermost lanes, and of the pavement.
        public (float Left, float Right) Sides => (GetLeft(Lanes[0]), GetRight(Lanes[^1]));
        public (float Left, float Right) Pavement => (Sides.Left - Template.Shoulder, Sides.Right + Template.Shoulder);

        // Limits
        public const int MostLanes = 10;
        public const float LeastWidth = 2f;
        public const float MostWidth = 5f;
        public const float MostShoulder = 5f;
        // Between two lanes, or between the Spine and the only one.
        public const float MostGap = 10f;
        public const float Step = 0.25f;
        public bool CanAdd => Lanes.Count < MostLanes;
        public bool CanRemove => Lanes.Count > 1;


        // Content --------------------
        // Construction
        public TemplateSketch(Template template) => Load(template);

        public void Load(Template template) =>
            Set(template.Shoulder, template.Lanes.OrderBy(lane => lane.DeltaPosition));

        private void Set(float shoulder, IEnumerable<LaneData> lanes) =>
            Template = new Template(shoulder, lanes.ToArray());

        // Lanes --------------------
        // The edges that can be moved, which are those away from the Spine. A lane that lies on the Spine has two.
        public IEnumerable<(int Lane, bool IsRight)> FindEdges()
        {
            for (int i = 0; i < Lanes.Count; i++)
            {
                if (GetLeft(Lanes[i]) < 0f) yield return (i, false);
                if (GetRight(Lanes[i]) > 0f) yield return (i, true);
            }
        }

        // The lane gets wider or narrower, and all others on that side of it move along.
        public bool MoveEdge(int index, bool isRight, float place)
        {
            var lane = Lanes[index];
            var width = Math.Clamp(
                Snap(isRight ? place - GetLeft(lane) : GetRight(lane) - place), LeastWidth, MostWidth);
            if (width == lane.Width) return false;

            var shift = (width - lane.Width) * (isRight ? 1f : -1f);
            Set(Template.Shoulder, Lanes.Select((each, i) =>
                i == index ? new LaneData(lane.DeltaPosition + shift / 2f, lane.Direction, width)
                : i > index == isRight ? Shift(each, shift) : each));
            return true;
        }

        // Only as far as nothing else lies there. What it leaves behind is hatched.
        public bool MoveLane(int index, float place)
        {
            var lane = Lanes[index];
            var half = lane.Width / 2f;
            var (least, most) = (
                index > 0 ? GetRight(Lanes[index - 1]) + half : float.NegativeInfinity,
                index < Lanes.Count - 1 ? GetLeft(Lanes[index + 1]) - half : float.PositiveInfinity);
            // The outermost ones do not go too far away from the others.
            if (index == 0) least = float.IsInfinity(most) ? -MostGap : most - MostGap;
            if (index == Lanes.Count - 1) most = index == 0 ? MostGap : least + MostGap;

            var shift = Math.Clamp(Snap(place - half) + half, least, most) - lane.DeltaPosition;
            if (shift == 0f) return false;
            Set(Template.Shoulder, Lanes.Select((each, i) => i == index ? Shift(each, shift) : each));
            return true;
        }

        // The vehicles drive the other way.
        public void Turn(int index) => Set(Template.Shoulder, Lanes.Select((each, i) => i != index ? each
            : new LaneData(each.DeltaPosition,
                each.Direction == LaneDirection.Forward ? LaneDirection.Backward : LaneDirection.Forward,
                each.Width)));

        // Another one like the outermost lane, right beside it.
        public bool AddLane(bool isRight)
        {
            if (!CanAdd) return false;

            var next = isRight ? Lanes[^1] : Lanes[0];
            Set(Template.Shoulder, isRight
                ? Lanes.Append(Shift(next, next.Width)) : Lanes.Prepend(Shift(next, -next.Width)));
            return true;
        }

        // The others stay where they are.
        public bool RemoveLane(int index)
        {
            if (!CanRemove) return false;

            Set(Template.Shoulder, Lanes.Where((_, i) => i != index));
            return true;
        }

        // Around the lanes --------------------
        // Both shoulders are equally wide.
        public bool SetShoulder(float width)
        {
            width = Math.Clamp(Snap(width), 0f, MostShoulder);
            if (width == Template.Shoulder) return false;

            Set(width, Lanes);
            return true;
        }

        // The lanes stay where they are, so they are measured from another place afterwards. The Spine goes to the
        // nearest edge or middle of a lane, or in steps when it is free, and stays between the outermost edges. Returns
        // how far it went to the right.
        public float MoveSpine(float place, bool isFree = false)
        {
            var (left, right) = Sides;
            var shift = isFree ? Math.Clamp(Snap(place), Math.Min(left, 0f), Math.Max(right, 0f))
                : Lanes.SelectMany(lane => new[] { GetLeft(lane), lane.DeltaPosition, GetRight(lane) })
                    .OrderBy(each => MathF.Abs(each - place)).First();
            if (shift != 0f) Set(Template.Shoulder, Lanes.Select(lane => Shift(lane, -shift)));

            return shift;
        }

        // Measures --------------------
        public static float GetLeft(LaneData lane) => lane.DeltaPosition - lane.Width / 2f;
        public static float GetRight(LaneData lane) => lane.DeltaPosition + lane.Width / 2f;
        private static float Snap(float value) => MathF.Round(value / Step) * Step;

        private static LaneData Shift(LaneData lane, float shift) =>
            new(lane.DeltaPosition + shift, lane.Direction, lane.Width);

        public static bool IsSame(Template one, Template other) =>
            one.Shoulder == other.Shoulder && one.Lanes.OrderBy(lane => lane.DeltaPosition)
                .SequenceEqual(other.Lanes.OrderBy(lane => lane.DeltaPosition));

        public static string Describe(Template template)
        {
            var sketch = new TemplateSketch(template);
            var (left, right) = sketch.Pavement;
            var isOneWay = template.Lanes.Select(lane => lane.Direction).Distinct().Count() == 1;
            return FormattableString.Invariant(
                $"{(isOneWay ? "일방통행" : "왕복")} {template.Lanes.Count}차선, 폭 {right - left} m");
        }
    }
}
