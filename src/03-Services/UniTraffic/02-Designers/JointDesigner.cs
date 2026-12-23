using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Foot = BlackThunder.UniTraffic.Outline.Foot;

namespace BlackThunder.UniTraffic
{
    // Designs what lies between two Avenues whose lanes go on into each other, or from the same place of a third one:
    // the line that they have in common, and the hatching up to where they split.
    internal class JointDesigner
    {
        // Front --------------------
        public IReadOnlyList<Contact> Contacts { get; private set; } = Array.Empty<Contact>();
        public Design Design { get; private set; }

        // Internal --------------------
        // How wide a hatching between two Avenues is, in widths of a lane, before they split.
        private const float HatchInLanes = 2f / 3f;
        // The cosine of the widest angle between the outsides of two facing outlines, turned around.
        private const float FacingCosine = 0.7f;
        // How far one of them may reach into the other one, and how far beside its end the other one still counts.
        private const float OverlapTolerance = 0.02f;
        private const float EndTolerance = 0.005f;
        private const float WayTolerance = 0.001f;
        private const float ChangeTolerance = 0.0001f;
        private const float MinLength = 0.01f;
        private AvenueShape _one;
        private AvenueShape _other;
        // Each part of an outline can only face one other outline.
        private readonly List<(Outline Outline, float From, float To)> _taken = new();

        private readonly struct Sight
        {
            public readonly ContactKind Kind;
            public readonly bool IsSameWay;
            public readonly Foot Foot;
            public readonly Foot Other;

            public Sight(ContactKind kind, bool isSameWay, Foot foot, Foot other) =>
                (Kind, IsSameWay, Foot, Other) = (kind, isSameWay, foot, other);

            public bool GoesOn(Sight next) => Kind == next.Kind && IsSameWay == next.IsSameWay
                && (Kind == ContactKind.None || Math.Abs(next.Other.Way - Other.Way)
                    <= LaneWay.HingeGap + 3f * Math.Abs(next.Foot.Way - Foot.Way));
        }


        // Content --------------------
        public void Draw(AvenueShape one, AvenueShape other)
        {
            if (one == _one && other == _other) return;
            (_one, _other) = (one, other);
            _taken.Clear();

            Contacts = one == null || other == null ? Array.Empty<Contact>()
                : one.Outlines.SelectMany(left => other.Outlines.SelectMany(right => Find(left, right))).ToArray();
            Design = new Design(
                Contacts.SelectMany(contact => contact.CreateFaces()),
                Contacts.SelectMany(contact => contact.CreateLines()));
        }

        // Search --------------------
        // Where two outlines face each other, in the order of the first one.
        private List<Contact> Find(Outline one, Outline other)
        {
            var contacts = new List<Contact>();
            var hatch = Math.Min(_one.LaneWidth, _other.LaneWidth) * HatchInLanes;
            var reach = Math.Max(hatch, _one.Avenue.Shoulder + _other.Avenue.Shoulder);
            var (min, max) = (other.Box.Min - new Vector2(reach), other.Box.Max + new Vector2(reach));
            if (one.Box.Max.X < min.X || one.Box.Max.Y < min.Y || one.Box.Min.X > max.X || one.Box.Min.Y > max.Y)
                return contacts;

            var part = new List<Sight>();

            foreach (var way in GetSteps(one, min, max))
            {
                var sight = Look(way);

                while (part.Count > 0 && !part[part.Count - 1].GoesOn(sight))
                {
                    var (before, after) = FindChange(part[part.Count - 1], sight);
                    part.Add(before);
                    Close();
                    part.Add(after);
                    if (after.Foot.Way >= way) break;
                }

                if (part.Count == 0 || part[part.Count - 1].Foot.Way < way) part.Add(sight);
            }

            Close();
            return contacts;

            Sight Look(float way)
            {
                var foot = one.GetFoot(way);
                var found = other.GetNearest(foot.Position);
                var (step, gap) = (
                    found.Position - foot.Position, Vector2.Distance(found.Position, foot.Position));
                var along = new Vector2(-found.Outward.Y, found.Outward.X);
                var isFacing = gap <= reach
                    && Vector2.Dot(foot.Outward, found.Outward) <= -FacingCosine
                    && Vector2.Dot(step, foot.Outward) >= -OverlapTolerance
                    && (found.Way > 0f && found.Way < other.Length
                        || Math.Abs(Vector2.Dot(step, along)) <= EndTolerance);
                var kind = !isFacing ? ContactKind.None
                    : gap <= Contact.AttachedGap ? ContactKind.Attached
                    : gap <= hatch ? ContactKind.Hatched
                    : ContactKind.Near;
                var isSameWay = kind != ContactKind.None && Vector2.Dot(foot.Driving, found.Driving) > 0f;
                return new Sight(kind, isSameWay, foot, found);
            }

            (Sight Before, Sight After) FindChange(Sight from, Sight to)
            {
                while (to.Foot.Way - from.Foot.Way > ChangeTolerance)
                {
                    var way = (from.Foot.Way + to.Foot.Way) / 2f;
                    if (way <= from.Foot.Way || way >= to.Foot.Way) break;
                    var middle = Look(way);
                    if (from.GoesOn(middle)) from = middle;
                    else to = middle;
                }

                return (from, to);
            }

            void Close()
            {
                var rest = new List<Sight>();

                foreach (var sight in part)
                {
                    if (sight.Kind != ContactKind.None && IsFree(one, sight.Foot.Way) && IsFree(other, sight.Other.Way))
                    {
                        rest.Add(sight);
                        continue;
                    }

                    Add();
                }

                Add();
                part.Clear();

                void Add()
                {
                    if (rest.Count > 1 && rest[rest.Count - 1].Foot.Way - rest[0].Foot.Way > MinLength
                        && Math.Abs(rest[rest.Count - 1].Other.Way - rest[0].Other.Way) > MinLength)
                    {
                        _taken.Add((one, rest[0].Foot.Way, rest[rest.Count - 1].Foot.Way));
                        _taken.Add((other, rest.Min(sight => sight.Other.Way), rest.Max(sight => sight.Other.Way)));
                        contacts.Add(new Contact(rest[0].Kind, rest[0].IsSameWay, one, other,
                            rest.Select(sight => (sight.Foot, sight.Other)).ToArray()));
                    }

                    rest.Clear();
                }
            }
        }

        private bool IsFree(Outline outline, float way) => !_taken.Any(each =>
            each.Outline == outline && each.From + WayTolerance < way && way < each.To - WayTolerance);

        // Places along an outline, near enough to each other to see everything in a box.
        private static IEnumerable<float> GetSteps(Outline outline, Vector2 min, Vector2 max)
        {
            var stops = outline.Stops;
            yield return 0f;

            for (int i = 1; i < stops.Count; i++)
            {
                var (from, to) = (stops[i - 1], stops[i]);
                if (to.Way <= from.Way) continue;
                var (low, high) = (Vector2.Min(from.Position, to.Position), Vector2.Max(from.Position, to.Position));
                var isNear = low.X <= max.X && low.Y <= max.Y && high.X >= min.X && high.Y >= min.Y;
                var count = isNear ? Math.Max(1, (int)MathF.Ceiling((to.Way - from.Way) / LaneWay.HingeGap)) : 1;
                for (int step = 1; step < count; step++) yield return from.Way + (to.Way - from.Way) * step / count;
                yield return to.Way;
            }
        }
    }
}
