using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniTraffic
{
    // One Avenue on the ground: its area from white line to white line, and what is painted inside of it. What lies
    // beside it comes from its Outlines.
    internal class AvenueShape
    {
        // Front --------------------
        public Avenue Avenue { get; }
        public List<DesignFace> Faces { get; } = new();
        public List<DesignLine> Lines { get; } = new();
        // The sides of the area, which is interrupted where a lane leaves the Avenue.
        public IReadOnlyList<Outline> Outlines { get; }
        public float LaneWidth => _profile.LaneWidth;

        // Internal
        // Where several narrow bands end together, what lies beside them moves over by as much.
        private const float StepTolerance = 0.02f;
        private readonly AvenueProfile _profile;
        private readonly SpineFrame _frame;

        // Ways that go on into each other from one run of the Avenue to the next.
        private class Chain
        {
            public object Key;
            public List<SpinePoint>[] Ways;
            // The driving direction beside the first way.
            public List<LaneDirection> Directions = new();
        }


        // Content --------------------
        // Construction
        public AvenueShape(Avenue avenue)
        {
            Avenue = avenue;
            (_profile, _frame) = (new AvenueProfile(avenue), new SpineFrame(avenue.Spine));

            foreach (var chain in Follow(run => new[] { ((object)null, new[] { 0, run.Bands.Count }) }))
                Faces.Add(DesignFace.CreatePavement(GetPositions(chain.Ways[0]), GetPositions(chain.Ways[1])));
            foreach (var chain in Follow(FindHatches))
                Faces.Add(DesignFace.CreateBetween(
                    (RoadMaterial)chain.Key, GetPoints(chain.Ways[0]), GetPoints(chain.Ways[1])));
            foreach (var chain in Follow(FindLines))
                Lines.Add(new DesignLine((RoadMaterial)chain.Key, GetPoints(chain.Ways[0])));
            AddEndLines();

            Outlines = Follow(run => new[] { ((object)true, new[] { 0 }), (false, new[] { run.Bands.Count }) })
                .Select(chain => new Outline(this, (bool)chain.Key, chain.Ways[0], chain.Directions))
                .Where(outline => outline.Length > 0f).ToArray();
        }

        // Parts --------------------
        private IEnumerable<(object Key, int[] Sides)> FindHatches(AvenueProfile.Run run) =>
            Enumerable.Range(0, run.Bands.Count).Where(i => run.Bands[i].Kind == BandKind.Hatch)
                .Select(i => ((object)Band.GetHatch(run.Bands, i), new[] { i, i + 1 }));

        private IEnumerable<(object Key, int[] Sides)> FindLines(AvenueProfile.Run run) =>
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

            Chain CreateChain(object key, int count) => new()
            {
                Key = key,
                Ways = Enumerable.Range(0, count).Select(_ => new List<SpinePoint>()).ToArray(),
            };
        }

        private static void Append(Chain chain, AvenueProfile.Run run, int[] sides)
        {
            var direction = run.Bands[Math.Min(sides[0], run.Bands.Count - 1)].Direction;

            foreach (var (along, offsets) in run.Places)
            {
                var way = chain.Ways[0];
                if (way.Count > 0 && way[way.Count - 1].Along == along)
                {
                    chain.Directions[chain.Directions.Count - 1] = direction;
                    continue;
                }

                chain.Directions.Add(direction);
                for (int i = 0; i < sides.Length; i++) chain.Ways[i].Add((along, offsets[sides[i]]));
            }
        }

        // A hatching that comes up to an end of the Avenue is closed there.
        private void AddEndLines()
        {
            foreach (var side in new[] { SpineSide.Start, SpineSide.End })
            {
                var (bands, sides) = GetEnd(side);
                if (!IsOpen(side)) continue;

                for (int i = 0; i < bands.Count; i++)
                {
                    if (bands[i].Kind != BandKind.Hatch) continue;
                    var along = side == SpineSide.Start ? 0f : _profile.Length;
                    var (left, right) = (GetPosition((along, sides[i])), GetPosition((along, sides[i + 1])));
                    // The Avenue lies to the right of it.
                    Lines.Add(DesignLine.Create(
                        Band.GetSolid(Band.GetHatch(bands, i)),
                        side == SpineSide.Start ? new[] { right, left } : new[] { left, right },
                        DesignLine.DefaultWidth / 2f));
                }
            }
        }

        // Ends --------------------
        // What lies across the Avenue at one of its ends.
        public (IReadOnlyList<Band> Bands, float[] Sides) GetEnd(SpineSide side)
        {
            var run = side == SpineSide.Start ? _profile.Runs[0] : _profile.Runs[_profile.Runs.Count - 1];
            return (run.Bands, run.Places[side == SpineSide.Start ? 0 : run.Places.Count - 1].Sides);
        }

        // Whether no other Avenue goes on from there.
        public bool IsOpen(SpineSide side) => !_profile.Strands.Any(strand => strand.GoesOn(side)
            && strand.GetPlace(side) == (side == SpineSide.Start ? 0f : _profile.Length));

        // Places --------------------
        public Vector2 GetPosition(SpinePoint place) => _frame.GetPosition(place);

        private Vector2[] GetPositions(IReadOnlyList<SpinePoint> places) => _frame.GetPositions(places);

        private DesignPoint[] GetPoints(IReadOnlyList<SpinePoint> places) =>
            _frame.Complete(places).Select(GetPoint).ToArray();

        public DesignPoint GetPoint(SpinePoint place) => CreatePoint(GetPosition(place), place);

        // Across and along the Spine.
        public static DesignPoint CreatePoint(Vector2 position, SpinePoint place) =>
            new(position, new Vector2(place.Side, place.Along));

        public List<SpinePoint> Complete(IReadOnlyList<SpinePoint> places) => _frame.Complete(places);
    }
}
