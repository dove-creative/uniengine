using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniTraffic
{
    // One Avenue on the ground, from white line to white line, and what is painted on it. It knows nothing about other
    // Avenues.
    internal class AvenueShape
    {
        // Front --------------------
        public Avenue Avenue { get; }
        // Both sides of the area. One ends where a lane leaves the Avenue, and another one goes on.
        public IReadOnlyList<Outline> Outlines { get; }
        public float LaneWidth => _profile.LaneWidth;

        // Internal --------------------
        // Where several narrow bands end together, what lies beside them moves over by as much.
        private const float StepTolerance = 0.02f;
        private readonly AvenueProfile _profile;
        private readonly SpineFrame _frame;
        private readonly List<Stretch> _stretches;

        // Ways that go on into each other from one run of the Avenue to the next.
        private class Chain
        {
            public object Key;
            public List<SpinePoint>[] Ways;
        }

        // A part of the Avenue without a gap along it, with all outlines on both sides.
        private class Stretch
        {
            public List<Outline> Lefts = new();
            public List<Outline> Rights = new();
        }


        // Content --------------------
        // Construction
        public AvenueShape(Avenue avenue)
        {
            Avenue = avenue;
            (_profile, _frame) = (new AvenueProfile(avenue), new SpineFrame(avenue.Spine));
            _stretches = FindStretches();
            Outlines = _stretches.SelectMany(stretch => stretch.Lefts.Concat(stretch.Rights)).ToArray();
        }

        private List<Stretch> FindStretches()
        {
            var stretches = new List<Stretch>();
            Stretch stretch = null;
            var (lefts, rights) = (new List<Chain>(), new List<Chain>());
            var last = (Left: 0f, Right: 0f);

            foreach (var run in _profile.Runs)
            {
                if (run.Bands.Count == 0)
                {
                    Close();
                    continue;
                }

                var (first, end) = (run.Places[0].Sides, run.Places[run.Places.Count - 1].Sides);
                stretch ??= new Stretch();
                Add(lefts, run, 0, first[0] - last.Left);
                Add(rights, run, run.Bands.Count, first[run.Bands.Count] - last.Right);
                last = (end[0], end[run.Bands.Count]);
            }

            Close();
            return stretches;

            // A side that moves over all at once goes on as another outline.
            void Add(List<Chain> chains, AvenueProfile.Run run, int side, float step)
            {
                if (chains.Count == 0 || Math.Abs(step) > StepTolerance) chains.Add(CreateChain(null, 1));
                Append(chains[chains.Count - 1], run, new[] { side });
            }

            void Close()
            {
                if (stretch == null) return;
                stretch.Lefts = Complete(lefts, true);
                stretch.Rights = Complete(rights, false);
                stretches.Add(stretch);
                stretch = null;
                lefts.Clear();
                rights.Clear();
            }

            List<Outline> Complete(List<Chain> chains, bool isLeft) => chains
                .Select(chain => new Outline(this, isLeft, chain.Ways[0]))
                .Where(outline => outline.Length > 0f).ToList();
        }

        // Design --------------------
        public Design CreateDesign()
        {
            var sketch = new DesignSketch();

            foreach (var stretch in _stretches)
            {
                DrawArea(sketch.Areas, stretch, outline => sketch.AddLine(
                    RoadMaterial.White, DesignPath.Create(outline.Stops.Select(stop => stop.Point)),
                    outline.PaintMiddle, isOuter: true));
                if (Avenue.Shoulder == 0f) continue;
                DrawArea(sketch.Pavement, stretch, outline => DesignPath.Create(
                    outline.Stops.Select(stop => GetEdge(outline, stop)).ToArray()));
            }

            if (Avenue.Shoulder == 0f) sketch.Pavement.AddRange(sketch.Areas);
            foreach (var side in new[] { SpineSide.Start, SpineSide.End }) DrawEnd(sketch, side);
            foreach (var chain in Follow(FindHatches))
                sketch.AddHatching(
                    (RoadMaterial)chain.Key, CreatePath(chain.Ways[0]), CreatePath(chain.Ways[1]));
            foreach (var chain in Follow(FindLines))
                sketch.AddLine((RoadMaterial)chain.Key, CreatePath(chain.Ways[0]));

            return new Design(sketch);
        }

        private static void DrawArea(List<Area> areas, Stretch stretch, Func<Outline, DesignPath> draw) =>
            DesignSketch.Enclose(areas, stretch.Lefts.Select(outline => (draw(outline), true)).Concat(
                stretch.Rights.Select(outline => (draw(outline), false)).ToArray().Reverse()).ToArray());

        // Where the shoulder ends beside a place of an outline.
        public Vector2 GetEdge(Outline outline, Outline.Stop stop) => GetPosition(
            (stop.Place.Along, stop.Place.Side + (outline.IsLeft ? -Avenue.Shoulder : Avenue.Shoulder)));

        private DesignPath CreatePath(IReadOnlyList<SpinePoint> places) =>
            DesignPath.Create(_frame.Complete(places).Select(place => CreatePoint(GetPosition(place), place)));

        // Parts --------------------
        private static IEnumerable<(object Key, int[] Sides)> FindHatches(AvenueProfile.Run run) =>
            Enumerable.Range(0, run.Bands.Count).Where(i => run.Bands[i].Kind == BandKind.Hatch)
                .Select(i => ((object)Band.GetHatch(run.Bands, i), new[] { i, i + 1 }));

        private static IEnumerable<(object Key, int[] Sides)> FindLines(AvenueProfile.Run run) =>
            Enumerable.Range(1, run.Bands.Count - 1).Select(i => (Line: Band.GetLine(run.Bands, i), Side: i))
                .Where(each => each.Line != null).Select(each => ((object)each.Line, new[] { each.Side }));

        private List<Chain> Follow(Func<AvenueProfile.Run, IEnumerable<(object Key, int[] Sides)>> find)
        {
            var chains = new List<Chain>();
            var open = new List<Chain>();

            foreach (var run in _profile.Runs)
            {
                var next = new List<Chain>();

                if (run.Bands.Count > 0)
                    foreach (var (key, sides) in find(run))
                    {
                        var chain = open.Where(chain => Equals(chain.Key, key))
                            .Select(chain => (Chain: chain, Step: GetStep(chain, run, sides)))
                            .Where(each => each.Step <= StepTolerance)
                            .OrderBy(each => each.Step).FirstOrDefault().Chain;
                        if (chain == null) chains.Add(chain = CreateChain(key, sides.Length));
                        else open.Remove(chain);
                        next.Add(chain);
                        Append(chain, run, sides);
                    }

                open = next;
            }

            return chains;

            static float GetStep(Chain chain, AvenueProfile.Run run, int[] sides) => sides.Select((side, i) =>
                Math.Abs(run.Places[0].Sides[side] - chain.Ways[i][chain.Ways[i].Count - 1].Side)).Max();
        }

        private static Chain CreateChain(object key, int count) => new()
        {
            Key = key,
            Ways = Enumerable.Range(0, count).Select(_ => new List<SpinePoint>()).ToArray(),
        };

        private static void Append(Chain chain, AvenueProfile.Run run, int[] sides)
        {
            foreach (var (along, offsets) in run.Places)
            {
                var way = chain.Ways[0];
                if (way.Count > 0 && way[way.Count - 1].Along == along) continue;
                for (int i = 0; i < sides.Length; i++) chain.Ways[i].Add((along, offsets[sides[i]]));
            }
        }

        // Ends --------------------
        private void DrawEnd(DesignSketch sketch, SpineSide side)
        {
            var along = side == SpineSide.Start ? 0f : _profile.Length;
            var (bands, sides) = GetEnd(side);

            // Where lanes go on in another Avenue, the pavement does as well.
            var strands = _profile.Strands
                .Where(strand => strand.GoesOn(side) && strand.GetPlace(side) == along).ToArray();
            if (strands.Length > 0)
            {
                var left = strands.Min(strand => strand.GetOffset(along) - strand.Width / 2f);
                var right = strands.Max(strand => strand.GetOffset(along) + strand.Width / 2f);
                sketch.AddSeam(
                    GetPosition((along, left - Avenue.Shoulder)), GetPosition((along, right + Avenue.Shoulder)),
                    Avenue.Spine.GetDirection(along));
                return;
            }

            // A hatching that comes up to the end is closed there.
            for (int i = 0; i < bands.Count; i++)
            {
                if (bands[i].Kind != BandKind.Hatch) continue;
                var (left, right) = (GetPosition((along, sides[i])), GetPosition((along, sides[i + 1])));
                // The Avenue lies to the right of the line.
                sketch.AddLine(
                    Band.GetSolid(Band.GetHatch(bands, i)),
                    DesignPath.Create(side == SpineSide.Start ? new[] { right, left } : new[] { left, right }),
                    DesignLine.DefaultWidth / 2f);
            }
        }

        // What lies across the Avenue at one of its ends.
        public (IReadOnlyList<Band> Bands, float[] Sides) GetEnd(SpineSide side)
        {
            var run = side == SpineSide.Start ? _profile.Runs[0] : _profile.Runs[_profile.Runs.Count - 1];
            return (run.Bands, run.Places[side == SpineSide.Start ? 0 : run.Places.Count - 1].Sides);
        }

        // Only the lanes at one side of an Opening.
        public (IReadOnlyList<Band> Bands, float[] Sides) GetEnd(AvenueEnd end)
        {
            if (end.Opening is not { } opening) return GetEnd(end.Side);
            var (bands, sides) = _profile.Look(end.Along, end.Side);
            var places = opening.Lanes.Select(pair => pair.Before ?? pair.Behind)
                .Select(lane => (Avenue.GetWay(lane).GetSide(end.Along), lane.Width)).ToArray();
            var (left, right) = (
                places.Min(place => place.Item1 - place.Width / 2f), places.Max(place => place.Item1 + place.Width / 2f));
            // Everything outside of them belongs to it as well.
            var inside = Enumerable.Range(0, bands.Count).Where(i => (sides[i] + sides[i + 1]) / 2f is var middle
                && (opening.IsRight ? middle > left : middle < right)).ToArray();

            return inside.Length == 0 ? (Array.Empty<Band>(), Array.Empty<float>())
                : (inside.Select(i => bands[i]).ToArray(),
                    inside.Append(inside[inside.Length - 1] + 1).Select(i => sides[i]).ToArray());
        }

        // The lane that goes on beside those of an Opening where they are not there any more, with its outer side. Null
        // when there is none.
        public (Band Lane, float Side)? FindBeside(AvenueEnd end)
        {
            var (bands, sides) = _profile.Look(
                end.Along, end.Side == SpineSide.End ? SpineSide.Start : SpineSide.End);
            if (bands.Count == 0) return null;
            var (band, side) = end.Opening.IsRight ? (bands[bands.Count - 1], sides[bands.Count]) : (bands[0], sides[0]);
            return band.Kind == BandKind.Lane ? (band, side) : ((Band, float)?)null;
        }

        // Places --------------------
        public Vector2 GetPosition(SpinePoint place) => _frame.GetPosition(place);

        // Across and along the Spine.
        public static DesignPoint CreatePoint(Vector2 position, SpinePoint place) =>
            new(position, new Vector2(place.Side, place.Along));

        public List<SpinePoint> Complete(IReadOnlyList<SpinePoint> places) => _frame.Complete(places);
    }
}
