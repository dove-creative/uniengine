using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Foot = BlackThunder.UniTraffic.Outline.Foot;

namespace BlackThunder.UniTraffic
{
    internal enum ContactKind
    {
        None,
        // The lanes on both sides touch.
        Attached,
        // What lies between them belongs to the pavement.
        Hatched,
    }

    // A part of two outlines that belong to different Avenues and face each other.
    internal class Contact
    {
        // Internal
        internal const float AttachedGap = 0.005f;
        private readonly ContactKind _kind;
        private readonly bool _isSameWay;
        private readonly Outline _one;
        private readonly Outline _other;
        // In the order of the first outline.
        private readonly IReadOnlyList<(Foot Foot, Foot Other)> _way;


        // Content --------------------
        public Contact(
            ContactKind kind, bool isSameWay, Outline one, Outline other, IReadOnlyList<(Foot Foot, Foot Other)> way) =>
            (_kind, _isSameWay, _one, _other, _way) = (kind, isSameWay, one, other, way);

        // Places
        public bool IsBetween(AvenueShape[] shapes) => shapes.Contains(_one.Shape) && shapes.Contains(_other.Shape);

        // The last places on both outlines beside an end of one of them, when the contact comes up to an end there.
        public (Foot One, Foot Other)? FindEnd(Outline one, bool isStart, Outline other, bool isOtherStart)
        {
            if ((one, other) != (_one, _other) && (other, one) != (_one, _other)) return null;
            var way = one == _one ? _way : _way.Select(each => (Foot: each.Other, Other: each.Foot)).ToArray();
            var isTurned = way[0].Foot.Way > way[way.Count - 1].Foot.Way;
            var end = way[isStart != isTurned ? 0 : way.Count - 1];

            return one.IsAt(end.Foot.Way, isStart) || other.IsAt(end.Other.Way, isOtherStart) ? end : null;
        }

        // Parts --------------------
        public void Draw(DesignSketch sketch)
        {
            // It lies on both Avenues a little, and hides their outer lines.
            var sides = new[] { _way.Select(each => each.Foot), _way.Select(each => each.Other) }
                .Select(feet => DesignPath.Create(DesignSketch.PushInside(feet).ToArray())).ToArray();
            DesignSketch.Enclose(sketch.Areas, (sides[0], true), (sides[1], false));
            sketch.Pavement.AddRange(sketch.Areas.Skip(sketch.Pavement.Count));

            if (_kind == ContactKind.Attached)
                sketch.AddLine(
                    _isSameWay ? RoadMaterial.WhiteDashed : RoadMaterial.Yellow,
                    DesignPath.Create(_way.Select(each => each.Foot.Stop.Point)));
            else DrawHatching(sketch);
        }

        private void DrawHatching(DesignSketch sketch)
        {
            var hatch = Band.GetHatch(_isSameWay);
            var solid = Band.GetSolid(hatch);
            // The pattern goes on across from the first outline.
            var feet = DesignPath.Create(_way.Select(each => each.Foot.Stop.Point));
            var others = DesignPath.Create(_way.Select(each =>
            {
                var gap = Vector2.Distance(each.Foot.Position, each.Other.Position);
                return new DesignPoint(each.Other.Position,
                    each.Foot.Stop.Point.Pattern + new Vector2(_one.IsLeft ? -gap : gap, 0f));
            }));
            if (_one.IsLeft) sketch.AddHatching(hatch, others, feet);
            else sketch.AddHatching(hatch, feet, others);

            DrawSide(sketch, solid, _one, _way.Select(each => each.Foot.Way));
            DrawSide(sketch, solid, _other, _way.Select(each => each.Other.Way));

            // Where one of the Avenues ends, the hatching is closed. It ends without a line where they split.
            foreach (var isStart in new[] { true, false })
            {
                var (foot, other) = _way[isStart ? 0 : _way.Count - 1];
                if (!_one.IsOpenAt(foot.Way) && !_other.IsOpenAt(other.Way)) continue;
                // The hatching lies to the right of the line.
                var isTurned = isStart == _one.IsLeft;
                sketch.AddLine(
                    solid,
                    DesignPath.Create(isTurned
                        ? new[] { foot.Position, other.Position } : new[] { other.Position, foot.Position }),
                    DesignLine.DefaultWidth / 2f);
            }
        }

        private static void DrawSide(
            DesignSketch sketch, RoadMaterial material, Outline outline, IEnumerable<float> ways) =>
            sketch.AddLine(
                material,
                DesignPath.Create(outline.GetStops(ways.Min(), ways.Max()).Select(stop => stop.Point)),
                outline.PaintMiddle);
    }
}
