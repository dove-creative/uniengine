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
        // Each Avenue has its own shoulder, and there is no ground between them yet.
        Near,
    }

    // A part of two outlines that belong to different Avenues and face each other.
    internal class Contact
    {
        // Front
        public ContactKind Kind { get; }
        public bool IsSameWay { get; }
        public bool HasShoulders => Kind == ContactKind.Near;
        // The line along each side. Attached Avenues have one together.
        public RoadMaterial? SideMaterial =>
            Kind == ContactKind.Attached ? null
            : Kind == ContactKind.Hatched ? Band.GetSolid(Band.GetHatch(IsSameWay))
            : RoadMaterial.White;

        // Internal
        internal const float AttachedGap = 0.005f;
        private readonly Outline _one;
        private readonly Outline _other;
        // In the order of the first outline.
        private readonly IReadOnlyList<(Foot Foot, Foot Other)> _way;


        // Content --------------------
        public Contact(
            ContactKind kind, bool isSameWay, Outline one, Outline other, IReadOnlyList<(Foot Foot, Foot Other)> way) =>
            (Kind, IsSameWay, _one, _other, _way) = (kind, isSameWay, one, other, way);

        // Places
        public bool Has(Outline outline) => outline == _one || outline == _other;
        public Outline GetOther(Outline outline) => outline == _one ? _other : _one;

        // In the order of one of both outlines, which comes first.
        public IReadOnlyList<(Foot Foot, Foot Other)> GetWay(Outline outline)
        {
            if (outline == _one) return _way;
            var way = _way.Select(each => (each.Other, each.Foot));
            return (_way[0].Other.Way > _way[_way.Count - 1].Other.Way ? way.Reverse() : way).ToArray();
        }

        // Parts --------------------
        // What lies between both Avenues. It ends without a line where they split.
        public IEnumerable<DesignFace> CreateFaces()
        {
            if (Kind != ContactKind.Hatched) yield break;
            var feet = _way.Select(each => each.Foot.Stop.Point).ToArray();
            // The hatching goes on across from the first outline.
            var others = _way.Select(each =>
            {
                var gap = Vector2.Distance(each.Foot.Position, each.Other.Position);
                return new DesignPoint(each.Other.Position,
                    each.Foot.Stop.Point.Pattern + new Vector2(_one.IsLeft ? -gap : gap, 0f));
            }).ToArray();

            var (left, right) = _one.IsLeft ? (others, feet) : (feet, others);
            yield return DesignFace.CreatePavement(
                left.Select(point => point.Position), right.Select(point => point.Position));
            yield return DesignFace.CreateBetween(Band.GetHatch(IsSameWay), left, right);
        }

        public IEnumerable<DesignLine> CreateLines()
        {
            if (Kind == ContactKind.Attached)
                yield return new DesignLine(
                    IsSameWay ? RoadMaterial.WhiteDashed : RoadMaterial.Yellow,
                    _way.Select(each => each.Foot.Stop.Point));
            if (Kind != ContactKind.Hatched) yield break;

            // Where one of the Avenues ends, the hatching is closed.
            foreach (var isStart in new[] { true, false })
            {
                var (foot, other) = _way[isStart ? 0 : _way.Count - 1];
                if (!_one.IsAtEnd(foot.Way) && !_other.IsAtEnd(other.Way)) continue;
                // The hatching lies to the right of the line.
                var isTurned = isStart == _one.IsLeft;
                yield return DesignLine.Create(
                    Band.GetSolid(Band.GetHatch(IsSameWay)),
                    isTurned ? new[] { foot.Position, other.Position } : new[] { other.Position, foot.Position },
                    DesignLine.DefaultWidth / 2f);
            }
        }
    }
}
