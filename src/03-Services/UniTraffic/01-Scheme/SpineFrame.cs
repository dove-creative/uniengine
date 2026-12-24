using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    // Turns places of an Avenue into positions on the ground, for the shape that its Spine has now. Where lanes go on
    // from another Avenue, the places are those of the other one, and the way there is bent a little when both Spines
    // do not meet exactly.
    internal class SpineFrame
    {
        // Internal --------------------
        private readonly Spine _spine;
        private readonly List<Seam> _seams = new();
        // Where a way can bend, from the start to the end.
        private readonly float[] _marks;

        private class Seam
        {
            public float Along;
            public float Length;
            public List<Link> Links = new();
        }

        // A Node that the other Spine keeps in its place.
        private readonly struct Link
        {
            // Internal
            private readonly Vector2 _position;
            private readonly float _side;
            private readonly Spine _other;
            private readonly SpinePoint _place;
            private readonly float _sign;


            // Content
            public Link(Spine spine, SpineNode node)
            {
                var own = spine.GetPlace(node);
                (_position, _side, _other) = (node.Position, own.Side, node.Spine);
                _place = _other.GetPlace(node);
                _sign = Vector2.Dot(spine.GetDirection(own.Along), _other.GetDirection(_place.Along)) >= 0f ? 1f : -1f;
            }

            public float GetGap(float side) => Math.Abs(side - _side);
            // To a side of the own Spine, but across the other one.
            public Vector2 GetTarget(float side) => _position
                + _other.GetPlainPosition(_place.Along, _place.Side + (side - _side) * _sign)
                - _other.GetPlainPosition(_place.Along, _place.Side);
        }

        // Both Spines meet exactly when they are not farther apart.
        private const float MinGap = 0.001f;
        private const float LengthOfGap = 4f;
        private const int SeamParts = 8;
        // How near a way bends to one of its places, for each unit of the length.
        private const float MarkTolerance = 0.00002f;


        // Content --------------------
        // Construction
        public SpineFrame(Spine spine)
        {
            _spine = spine;
            foreach (var group in spine.Nodes.OfType<SpineNode>()
                .Where(node => node.Spine != null && node.Spine != spine && node.Spine.IsFit && node.Spine.Has(node))
                .GroupBy(node => spine.GetPlace(node).Along)) AddSeam(group.Key, group);

            var marks = spine.Line.Hinges.Select(hinge => hinge.Distance);
            _marks = _seams.Count == 0 ? marks.ToArray() : marks.Concat(_seams.Where(seam => seam.Length > 0f)
                .SelectMany(seam => Enumerable.Range(1, SeamParts)
                    .Select(step => Math.Abs(seam.Along - seam.Length * step / SeamParts))))
                .Distinct().OrderBy(mark => mark).ToArray();
        }

        private void AddSeam(float along, IEnumerable<SpineNode> nodes)
        {
            var seam = new Seam { Along = along, Links = nodes.Select(node => new Link(_spine, node)).ToList() };
            // Lanes that only start here bend, too, and those outside have the longest way.
            var gap = _spine.Nodes.Select(_spine.GetPlace).Where(place => place.Along == along)
                .Select(place => place.Side).SelectMany(side => new[] { side - 1f, side, side + 1f })
                .Max(side => Vector2.Distance(_spine.GetPlainPosition(along, side), GetTarget(seam, side)));
            seam.Length = gap <= MinGap
                ? 0f : Math.Min(Math.Max(gap * LengthOfGap, LaneWay.HingeGap), _spine.Length / 2f);
            _seams.Add(seam);
        }

        private static Vector2 GetTarget(Seam seam, float side) =>
            seam.Links.OrderBy(link => link.GetGap(side)).First().GetTarget(side);

        // Places --------------------
        public Vector2 GetPosition(SpinePoint place)
        {
            var (along, side) = place;
            var position = _spine.GetPlainPosition(along, side);

            foreach (var seam in _seams)
            {
                if (along == seam.Along) return GetTarget(seam, side);
                var way = Math.Abs(along - seam.Along);
                if (way >= seam.Length) continue;

                var rate = way / seam.Length;
                position += (GetTarget(seam, side) - _spine.GetPlainPosition(seam.Along, side))
                    * (1f - rate * rate * (3f - 2f * rate));
            }

            return position;
        }

        // The way through some places, which also bends where the Spine does.
        public Vector2[] GetPositions(IReadOnlyList<SpinePoint> places) =>
            Complete(places).Select(GetPosition).ToArray();

        public List<SpinePoint> Complete(IReadOnlyList<SpinePoint> places)
        {
            var completed = new List<SpinePoint> { places[0] };
            var gap = _spine.Length * MarkTolerance;
            // The first mark that lies behind a place.
            var (low, high) = (0, _marks.Length);
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (_marks[middle] > places[0].Along + gap) high = middle;
                else low = middle + 1;
            }

            for (int i = 1; i < places.Count; i++)
            {
                var (from, to) = (places[i - 1], places[i]);

                for (; low < _marks.Length && _marks[low] < to.Along + gap; low++)
                {
                    if (_marks[low] > to.Along - gap || _marks[low] - completed[completed.Count - 1].Along < gap)
                        continue;
                    var rate = (_marks[low] - from.Along) / (to.Along - from.Along);
                    completed.Add((_marks[low], from.Side + (to.Side - from.Side) * rate));
                }

                completed.Add(to);
            }

            return completed;
        }
    }
}
