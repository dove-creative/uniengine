using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.CameraSystem;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniTraffic;
using SkiaSharp;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    internal static class SceneVerification
    {
        private const float LaneWidth = 3f;
        // On each side of a road.
        private const float Shoulder = 1f;
        // Over a closing the width goes evenly from the whole one to none, so it is worth half of its length.
        private const float Closing = 9f;
        private static int _count;


        public static void Run()
        {
            _count = 0;
            foreach (var shape in Enum.GetValues<SpineShape>())
                foreach (var kind in Enum.GetValues<RoadKind>())
                {
                    using var scene = new RoadScene(kind, shape);
                    VerifyRoad(scene);
                    VerifyTurn(scene);
                }
            foreach (var kind in Enum.GetValues<JunctionKind>())
            {
                using var scene = new JunctionScene(kind);
                VerifyJunction(scene);
                VerifyArms(scene);
            }

            foreach (var template in DraftScene.Templates)
            {
                var name = TemplateSketch.Describe(template);
                VerifyDraft(name, template);
                VerifyDraftJunctions(name, template);
            }
            VerifySketch();
            VerifyKinds();
            VerifyGestures();
            VerifyLanes();
            VerifyEdges();
            VerifyMarks();
            VerifySlopes();
            VerifyCurves();
            VerifyBending();
            VerifySelecting();
            VerifyTexts();
            VerifyDrag();
            VerifyStation();
            VerifyPictures();
            Console.WriteLine($"UniTraffic sample verification passed ({_count} checks).");
        }

        // The road is as large as its lanes and hatchings. A bend makes one side shorter and the other one longer.
        private static void VerifyRoad(RoadScene scene)
        {
            var length = scene.Road.Spine.Length;
            var name = $"{scene.Kind}, {scene.Shape}";
            var tolerance = scene.Shape == SpineShape.Straight ? 0.001f : 0.12f;
            // The lengths of all lanes together, and the hatching.
            var (lanes, hatch, material) = scene.Kind switch
            {
                RoadKind.OuterEnds => (length * 3.65f + Closing / 2f, 0f, RoadMaterial.WhiteHatch),
                RoadKind.InnerGap => (length * 3.58f + Closing, length * 0.42f - Closing, RoadMaterial.YellowHatch),
                RoadKind.MovesOver => (length * 2f, length * 0.5f, RoadMaterial.YellowHatch),
                _ => (0f, 0f, scene.Kind == RoadKind.Forks ? RoadMaterial.YellowHatch : RoadMaterial.WhiteHatch),
            };

            if (lanes > 0f)
            {
                Require(
                    IsNear(GetArea(scene, RoadMaterial.Pavement),
                        (lanes + hatch) * LaneWidth + 2f * Shoulder * length, tolerance),
                    $"the pavement has the area of its lanes ({name})");
                Require(IsNear(GetArea(scene, material), hatch * LaneWidth, tolerance),
                    $"the hatching fills what no lane covers ({name})");
            }
            else
            {
                Require(GetArea(scene, material) > 1f, $"a hatching lies between the ways that part ({name})");
                Require(scene.Avenues.Skip(1).All(branch => branch.Lanes.All(lane =>
                    lane.Previous.Concat(lane.Next).Where(other => other.Junction != null)
                        .SelectMany(other => other.Previous.Concat(other.Next)).Any(other => other.Avenue == scene.Road))),
                    $"every branch goes on from the road ({name})");
            }

            Require(scene.Mesh.Normals.All(normal => normal.Y > 0.99f), $"everything is seen from above ({name})");
        }

        private static void VerifyTurn(RoadScene scene)
        {
            var (area, length) = (GetArea(scene, RoadMaterial.Pavement), scene.Road.Spine.Length);
            var lanes = scene.Lanes.Select(each => (each.Lane, each.Lane.Path.Length)).ToArray();
            var still = scene.Nodes[0].Position;

            for (int i = 1; i <= 24; i++)
                scene.Turn(scene.Nodes[1], still + 20f * new Vector2(MathF.Cos(i * 0.5f), MathF.Sin(i * 0.5f)));
            var direction = Vector2.Normalize(scene.Nodes[1].Position - still);

            Require(scene.Nodes[0].Position == still, "the other end stays where it is");
            Require(
                Vector2.Distance(direction, new Vector2(MathF.Cos(12f), MathF.Sin(12f))) < 1e-3f,
                "the Spine runs to where it is dragged");
            Require(MathF.Abs(scene.Road.Spine.Length - length) < 1e-3f, "the Spine keeps its length");
            Require(lanes.All(each => MathF.Abs(each.Lane.Path.Length - each.Length) < 0.01f),
                "the lanes keep their lengths");
            Require(IsNear(GetArea(scene, RoadMaterial.Pavement), area, 2e-3f), "the road keeps its size");
            Require(scene.Builders.Update().Count == 0, "nothing is built again without a change");
        }

        // The ground between straight roads, without the quarters of circles of about 3 m in its corners.
        private static void VerifyJunction(JunctionScene scene)
        {
            const float Radius = 3f;
            var (ground, corners, lanes) = scene.Kind switch
            {
                JunctionKind.Wide => (400f, 4, 16),
                JunctionKind.Crossing => (280f, 4, 14),
                JunctionKind.Uneven => (238f, 4, 12),
                JunctionKind.ThreeWay => (238f, 2, 8),
                JunctionKind.Through => (252.5f, 2, 6),
                JunctionKind.Gap => (280f, 4, 13),
                _ => (0f, 0, 20),
            };

            Require(scene.Lanes.Count == lanes && scene.Lanes.All(each => each.Lane.Path.Length > 1f),
                $"every lane goes on as in the picture ({scene.Kind})");
            // The junction lies on the ends of the roads a little, which nobody sees in the mesh.
            var roads = scene.Avenues.Sum(avenue => GetArea(scene.Designs.GetDesign(avenue)));
            if (ground > 0f)
                Require(
                    IsNear(GetArea(scene, RoadMaterial.Pavement) - roads,
                        ground - corners * Radius * Radius * MathF.PI / 4f, 0.002f),
                    $"the pavement fills the junction ({scene.Kind})");
            Require(
                scene.Mesh.Indices.ContainsKey((int)RoadMaterial.WhiteGuide) == (scene.Kind != JunctionKind.Through),
                $"there are guides for the turns that were picked ({scene.Kind})");
            Require(
                scene.Mesh.Normals.All(normal => normal.Y > 0.99f), "everything in a junction is seen from above");
        }

        // Every road is dragged all the way around, and stays between its neighbors.
        private static void VerifyArms(JunctionScene scene)
        {
            var lanes = scene.Junction.Lanes.ToArray();
            var order = GetOrder();

            foreach (var node in scene.Nodes)
                for (int i = 1; i <= 24; i++)
                {
                    scene.Turn(node, 30f * new Vector2(MathF.Cos(i * 0.5f), MathF.Sin(i * 0.5f)));
                    Require(scene.Designs.GetDesign(scene.Junction) != null,
                        $"the pavement stays while a road turns ({scene.Kind})");
                    Require(scene.Builders.Builders.Except(scene.Changed).Any(),
                        $"regions without the road or the junction are not built again ({scene.Kind})");
                }

            Require(GetOrder().SequenceEqual(order), "no road passes its neighbor");
            Require(scene.Junction.Lanes.SequenceEqual(lanes), "every lane stays when a road turns");

            // Counterclockwise from the first one.
            int[] GetOrder()
            {
                var angles = scene.Nodes.Select(node => MathF.Atan2(node.Position.Y, node.Position.X)).ToArray();
                return Enumerable.Range(0, angles.Length)
                    .OrderBy(i => (angles[i] - angles[0] + MathF.Tau) % MathF.Tau).ToArray();
            }
        }

        // Straight roads are drawn from point to point, moved and erased, as the pointer would do it.
        private static void VerifyDraft(string name, Template template)
        {
            using var scene = new DraftScene();
            scene.Take(template);
            Require(scene.Mesh.Positions.Count == 0 && scene.Nodes.Count == 0, "a draft starts without a road");

            // The last one would lie on the road before it all the way, and the point is not put.
            Require(Click(scene, -40f, 0f) && Click(scene, -10f, 0f) && Click(scene, 18f, 20f)
                && !Click(scene, -10f, 0f, scene.Nodes[1]), $"a road does not turn back to the one before it ({name})");
            Require(scene.Avenues.Count == 2 && scene.Nodes.Count == 3 && scene.IsDrawing,
                $"a road lies between each point and the next one ({name})");
            Require(scene.Junctions.Single().Lanes.Count == template.Lanes.Count
                && scene.Lanes.Count == 3 * template.Lanes.Count,
                $"each lane goes around the bend into the next road ({name})");
            CheckGround(scene, name);

            // The road follows, and goes right on into the next one when both lie in one line.
            var (first, bend) = (scene.Nodes[0], scene.Nodes[1]);
            Drag(scene, first, new Vector2(-38f, -20f));
            Require(first.Position == new Vector2(-40f, 0f), $"no point is moved while roads are drawn ({name})");
            scene.Stop();
            Drag(scene, first, new Vector2(-38f, -20f));
            scene.EndTurn();
            Require(first.Position == new Vector2(-38f, -20f) && !scene.Junctions.Any(),
                $"roads in one line need no Junction ({name})");
            CheckGround(scene, name);
            Drag(scene, first, new Vector2(-10.5f, 0f));
            Require(first.Position == new Vector2(-38f, -20f),
                $"no point goes where nothing would be left of a road ({name})");
            scene.EndTurn();
            Require(scene.Undo() && first.Position == new Vector2(-40f, 0f) && scene.Junctions.Count() == 1,
                $"a road bends again when its way is undone ({name})");

            // From another place to the start of the first road, and then a third road to the bend.
            Require(Click(scene, -60f, 5f) && Click(scene, -40f, 0f, first), $"a road comes to another one ({name})");
            Require(!scene.IsDrawing && scene.Avenues.Count == 3, "a road that has come to another one ends there");
            Require(Click(scene, 5f, -30f) && Click(scene, -10f, 0f, bend)
                && scene.Junctions.Any(junction => junction.Ends.Count == 3), $"a third road comes to a bend ({name})");
            CheckGround(scene, name);

            // A point that has no road yet goes together with what is drawn next.
            Require(Click(scene, 40f, -25f) && scene.Nodes.Count == 6, "a new road starts at a place of its own");
            scene.Stop();
            Require(scene.Nodes.Count == 5, $"a point is taken back when no road comes from it ({name})");
            Require(scene.Undo() && scene.Avenues.Count == 3 && scene.Nodes.Count == 5, $"a road is undone ({name})");
            Require(scene.Undo() && scene.Nodes.Count == 4 && !bend.IsDisposed,
                $"its first point is undone as well ({name})");
            Require(scene.Junctions.All(junction => junction.Ends.Count == 2),
                $"the others are joined again without the erased road ({name})");
            CheckGround(scene, name);

            Require(scene.EraseAll() && scene.Avenues.Count == 0 && scene.Nodes.Count == 0
                && scene.Builders.Builders.Count == 0 && !scene.Junctions.Any(), "nothing is left when all is erased");
            Require(Click(scene, 0f, 0f) && Click(scene, 20f, 0f) && scene.Avenues.Count == 1,
                "the ground can be used again");
        }

        // A bend at a right angle and a sharper one, a road that comes to the middle of another one, and one that goes
        // on across it. The corner begins 5 m behind the edges of the pavement, and is a part of a circle.
        private static void VerifyDraftJunctions(string name, Template template)
        {
            const float Corner = 5f;
            var isOneWay = template.Lanes.Count == 1;
            using var scene = new DraftScene();
            scene.Take(template);
            var width = scene.Sides.Right - scene.Sides.Left;

            Click(scene, -40f, -20f);
            Click(scene, 0f, -20f);
            Click(scene, 0f, 20f);
            CheckJunctions(GetBend(MathF.PI / 2f), "a bend");
            scene.EraseAll();

            var turn = 127f * MathF.PI / 180f;
            Click(scene, -50f, 20f);
            Click(scene, 0f, 20f);
            Click(scene, 50f * MathF.Cos(turn), 20f - 50f * MathF.Sin(turn));
            CheckJunctions(GetBend(turn), "a sharp bend");
            scene.EraseAll();

            // The pointer is on the pavement, but not on the line in the middle.
            Click(scene, -40f, 0f);
            Click(scene, 40f, 0f);
            scene.Stop();
            Click(scene, 0f, 30f);
            var road = scene.Avenues[0];
            scene.Point(new Vector2(0f, width * 0.4f), null);
            Require(scene.IsOnRoad && scene.CanDraw && scene.End == Vector2.Zero,
                "the pointer goes to the line in the middle of a road");
            Require(scene.Click() && !scene.IsDrawing && scene.Avenues.Count == 3 && scene.Avenues[0] == road,
                $"a road comes to the middle of another one ({name})");
            var corners = 2f * Corner * Corner * (1f - MathF.PI / 4f);
            CheckJunctions((width + 2f * Corner) * width + Corner * width + corners, "a road that ends at another one");
            Require(scene.Junctions.Single().Lanes.Select(lane => (lane.Previous[0].Avenue, lane.Next[0].Avenue))
                .Distinct().Count() == (isOneWay ? 2 : 6), $"vehicles go from each road to the others ({name})");

            // In the Junction the pointer goes to its point.
            scene.Point(new Vector2(width * 0.4f, 0f), null);
            Require(scene.End == Vector2.Zero && scene.IsOnRoad, "the pointer goes to the point of a Junction");
            Require(scene.Click() && Click(scene, 0f, -30f) && scene.Avenues.Count == 4,
                $"a road goes on across another one ({name})");
            CheckJunctions((width + 2f * Corner) * width + 2f * Corner * width + 2f * corners, "a crossing");

            scene.Stop();
            scene.IsDeleting = true;
            Require(Click(scene, 0f, -25f) && Click(scene, 0f, 25f), $"both roads across are erased ({name})");
            Require(!scene.Junctions.Any() && scene.Avenues.Count == 2, $"both halves go right on again ({name})");
            Require(IsNear(GetArea(scene, RoadMaterial.Pavement), 80f * width, 0.001f),
                $"nothing of the Junction is left ({name})");

            // Between the edges, which go around the same middle. The inner one begins 5 m before both edges meet.
            float GetBend(float turn)
            {
                var inner = Corner / MathF.Tan(turn / 2f);
                return ((inner + width) * (inner + width) - inner * inner) * turn / 2f;
            }

            void CheckJunctions(float expected, string what)
            {
                CheckGround(scene, name);
                var roads = scene.Avenues.Sum(avenue => avenue.Spine.Length * width);
                Require(IsNear(GetArea(scene, RoadMaterial.Pavement) - roads, expected, 0.005f),
                    $"the pavement of {what} has the area of its corners ({name}: "
                    + $"{GetArea(scene, RoadMaterial.Pavement) - roads}, not {expected})");
            }
        }

        // A kind of road is edited as its lines are dragged. The places are those of the edges, from the left.
        private static void VerifySketch()
        {
            var sketch = new TemplateSketch(DraftScene.Templates[1]);
            Check("an edited kind begins as it was loaded", 1f, -6f, -3f, -3f, 0f, 0f, 3f, 3f, 6f);
            Require(sketch.FindEdges().SequenceEqual(new[] { (0, false), (1, false), (2, true), (3, true) }),
                "the edges away from the Spine can be moved");

            // Wider and narrower
            Require(sketch.MoveEdge(2, true, 4.1f) && !sketch.MoveEdge(2, true, 3.9f), "an edge moves in steps");
            Check("the lanes outside of a wider one move along", 1f, -6f, -3f, -3f, 0f, 0f, 4f, 4f, 7f);
            sketch.MoveEdge(1, false, 100f);
            Check("a lane does not get too narrow", 1f, -5f, -2f, -2f, 0f, 0f, 4f, 4f, 7f);
            sketch.MoveEdge(3, true, 100f);
            Check("a lane does not get too wide", 1f, -5f, -2f, -2f, 0f, 0f, 4f, 4f, 9f);

            // To the side
            Require(!sketch.MoveLane(2, 5f) && !sketch.MoveLane(1, -4f), "a lane stops at the ones beside it");
            sketch.MoveLane(3, 8f);
            Check("the outermost lane leaves a gap", 1f, -5f, -2f, -2f, 0f, 0f, 4f, 5.5f, 10.5f);
            sketch.MoveLane(2, 100f);
            Check("a lane goes as far as there is a gap", 1f, -5f, -2f, -2f, 0f, 1.5f, 5.5f, 5.5f, 10.5f);
            sketch.MoveLane(0, -100f);
            Check("the outermost lane does not go too far away",
                1f, -15f, -12f, -2f, 0f, 1.5f, 5.5f, 5.5f, 10.5f);
            sketch.MoveLane(0, 0f);
            Check("a lane comes back to the ones beside it", 1f, -5f, -2f, -2f, 0f, 1.5f, 5.5f, 5.5f, 10.5f);

            // Spine and shoulder
            Require(sketch.MoveSpine(1.1f) == 1.5f, "the Spine goes to the nearest edge of a lane");
            Check("the lanes stay where they are", 1f, -6.5f, -3.5f, -3.5f, -1.5f, 0f, 4f, 4f, 9f);
            Require(sketch.MoveSpine(-100f) == -6.5f && sketch.MoveSpine(-1f) == 0f, "the Spine stays on the lanes");
            Require(sketch.MoveSpine(1.9f) == 1.5f && sketch.MoveSpine(0.6f) == 0f && sketch.MoveSpine(0.8f) == 1.5f
                && sketch.MoveSpine(-3f) == -3f, "or to the middle of one");
            Require(sketch.MoveSpine(0.6f, isFree: true) == 0.5f && sketch.MoveSpine(-0.5f, isFree: true) == -0.5f
                && sketch.MoveSpine(-9f, isFree: true) == 0f, "it moves in steps when it is free");
            Require(sketch.SetShoulder(2.4f) && sketch.Template.Shoulder == 2.5f && sketch.SetShoulder(-1f)
                && sketch.Template.Shoulder == 0f && sketch.SetShoulder(100f)
                && sketch.Template.Shoulder == TemplateSketch.MostShoulder,
                "the shoulder has a least and a most width");

            // Direction, more and less lanes
            sketch.Load(DraftScene.Templates[0]);
            sketch.Turn(0);
            Require(sketch.Lanes.All(lane => lane.Direction == LaneDirection.Forward)
                && TemplateSketch.Describe(sketch.Template) == "일방통행 2차선, 폭 8 m", "a lane is turned");
            sketch.MoveEdge(1, true, 4f);
            Require(sketch.AddLane(true) && sketch.AddLane(false), "a lane is added on both sides");
            Check("a new lane is like the one beside it", 1f, -6f, -3f, -3f, 0f, 0f, 4f, 4f, 8f);
            Require(sketch.RemoveLane(1), "a lane is taken away");
            Check("the others stay where they are", 1f, -6f, -3f, 0f, 4f, 4f, 8f);
            while (sketch.AddLane(true)) { }
            Require(sketch.Lanes.Count == TemplateSketch.MostLanes && !sketch.CanAdd, "a road has only so many lanes");
            while (sketch.RemoveLane(0)) { }
            Require(sketch.Lanes.Count == 1 && !sketch.CanRemove, "the last lane stays");

            // One lane alone, with the Spine on it
            sketch.Load(DraftScene.Templates[2]);
            Require(sketch.FindEdges().SequenceEqual(new[] { (0, false), (0, true) }),
                "both of its edges can be moved");
            sketch.MoveEdge(0, true, 2f);
            Check("the other edge stays", 1f, -1.5f, 2f);
            Require(!TemplateSketch.IsSame(sketch.Template, DraftScene.Templates[2])
                && TemplateSketch.IsSame(
                    DraftScene.Templates[2], new TemplateSketch(DraftScene.Templates[2]).Template),
                "an edited kind is another one, and the loaded one has not changed");

            void Check(string what, float shoulder, params float[] edges) => Require(
                sketch.Template.Shoulder == shoulder && sketch.Lanes.SelectMany(lane => new[]
                    { TemplateSketch.GetLeft(lane), TemplateSketch.GetRight(lane) }).SequenceEqual(edges), what);
        }

        // Roads of very different kinds look right alone, and go on into each other.
        private static void VerifyKinds()
        {
            var narrow = new Template(0f, new LaneData(0f, LaneDirection.Forward, 2f));
            // With a hatched gap of 2 m in the middle.
            var wide = new Template(2.5f,
                new LaneData(-6.125f, LaneDirection.Backward, 2.25f),
                new LaneData(-2.5f, LaneDirection.Backward, 5f),
                new LaneData(3.625f, LaneDirection.Forward, 3.25f));
            // All on one side of the Spine.
            var beside = new Template(0.5f,
                new LaneData(1.75f, LaneDirection.Backward, 3.5f), new LaneData(5.25f, LaneDirection.Forward, 3.5f));
            var kinds = new[] { narrow, wide, beside, DraftScene.Templates[1] };

            foreach (var kind in kinds)
            {
                var name = TemplateSketch.Describe(kind);
                var (left, right) = new TemplateSketch(kind).Pavement;
                using var scene = new TemplateScene(kind, (left + right) / 2f, new Vector2(40f, 20f));
                var length = scene.Avenues.Single().Spine.Length;
                Require(length >= 20f && IsNear(GetArea(scene, RoadMaterial.Pavement), length * (right - left), 0.001f),
                    $"the preview is as wide as the kind of the road ({name})");
                Require(IsNear(scene.Mesh.Positions.Average(position => position.X) + 100f, 100f, 0.02f)
                    && IsNear(-scene.Mesh.Positions.Min(position => position.X), (right - left) / 2f, 0.001f),
                    $"the preview lies in the middle ({name})");
                Require(MathF.Abs(GetArea(scene, RoadMaterial.YellowHatch) - (kind == wide ? 2f * length : 0f)) < 8f,
                    $"a gap between the lanes is hatched ({name}: {GetArea(scene, RoadMaterial.YellowHatch)})");
            }

            foreach (var first in kinds)
                foreach (var second in kinds.Where(kind => kind != first))
                {
                    var name = $"{TemplateSketch.Describe(first)} and {TemplateSketch.Describe(second)}";
                    using var scene = new DraftScene();
                    scene.Take(first);
                    Require(Click(scene, -50f, 0f) && Click(scene, 0f, 0f), $"the first road is drawn ({name})");
                    scene.Take(second);
                    Require(Click(scene, 20f, 45f), $"a road bends into one of another kind ({name})");
                    CheckRoads();
                    scene.EraseAll();

                    scene.Take(first);
                    Require(Click(scene, -50f, 0f) && Click(scene, 50f, 0f), $"the first road is drawn again ({name})");
                    scene.Stop();
                    scene.Take(second);
                    Require(Click(scene, 0f, 40f) && Click(scene, 0f, 0f) && scene.Avenues.Count == 3,
                        $"a road comes to the middle of another kind ({name})");
                    CheckRoads();
                    Require(Click(scene, 0f, 0f, scene.Nodes.Single(node => node.Position == Vector2.Zero))
                        && Click(scene, 0f, -40f), $"it goes on across the other one ({name})");
                    CheckRoads();

                    void CheckRoads()
                    {
                        Require(scene.Junctions.Single().Lanes.Count > 0, $"the roads meet ({name})");
                        foreach (var avenue in scene.Avenues)
                        {
                            var (left, right) = DraftScene.GetSides(avenue);
                            Require(IsNear(GetArea(scene.Designs.GetDesign(avenue)),
                                avenue.Spine.Length * (right - left), 0.01f), $"a road keeps its own width ({name})");
                        }
                        Require(scene.Mesh.Normals.All(normal => normal.Y > 0.99f), $"all is seen from above ({name})");
                    }
                }
        }

        // The place and the gesture decide what is done, without any tool.
        private static void VerifyGestures()
        {
            using var scene = new DraftScene();
            Require(Click(scene, -40f, 0f) && Click(scene, 40f, 0f) && scene.IsDrawing, "clicks draw a road");
            scene.Stop();
            var (start, text) = (scene.Nodes[0], scene.Text);
            Require(!scene.IsDrawing && scene.Avenues.Count == 1, "the drawing ends, and the road stays");

            // The same point is clicked, dragged, and let go of where it was.
            Require(!Pull(new Vector2(-40f, 0f), start) && start.Position == new Vector2(-40f, 0f)
                && scene.Text == text,
                "nothing moves without a drag");
            Require(scene.Click() && scene.IsDrawing, "a road goes on from a point that was only clicked");
            scene.Stop();
            Require(Pull(new Vector2(-40f, 0f), start, new Vector2(-40f, 10f)) && scene.Undo() && scene.Text == text,
                "a point is dragged");

            // The road comes along, and what is built of it as well.
            scene.Point(new Vector2(0f, 0.3f), null);
            Require(scene.Pull(new Vector2(0f, 0.3f)), "a road is held by its Spine");
            scene.PullTo(new Vector2(2f, 8.3f));
            Require(scene.Dragged is { Way: var way } && way == new Vector2(2f, 8f)
                && start.Position == new Vector2(-38f, 8f) && scene.Text == text
                && scene.Mesh.Positions.Max(place => place.Z) > 8f, "a road follows the pointer");
            Require(!scene.EndPull() && start.Position == new Vector2(-38f, 8f)
                && scene.Text == text + "\nMOVE r1 BY (2, 8)" && scene.Undo(), "a road is dragged");

            // A point that has no road yet goes when nothing comes of it.
            Require(Click(scene, 0f, 20f) && scene.Nodes.Count == 3, "the first point is put");
            scene.Stop();
            Require(scene.Nodes.Count == 2 && scene.Text == text && !scene.IsDrawing, "it is taken back");

            Require(Click(scene, 0f, 30f) && Click(scene, 0f, 0f) && scene.Avenues.Count == 3
                && scene.Junctions.Single().Ends.Count == 3 && scene.Marked == null, "a road comes to the first one");
            var (left, right, side) = (scene.Avenues[0], scene.Avenues[2], scene.Avenues[1]);
            if (GetMiddle(side).X != 0f) (right, side) = (side, right);

            // A lane, all of the road, or the Junction.
            scene.IsDeleting = true;
            Require(!Click(scene, 20f, 20f) && scene.Avenues.Count == 3, "nothing is deleted where no road is");
            scene.Point(new Vector2(1.5f, 20f), null);
            Require(scene.Marked is Lane { Avenue: var owner } && owner == side, "the lane under the pointer would go");
            scene.Point(new Vector2(5f, 20f), null);
            Require(scene.Marked is Lane && scene.Edge == null, "so would the outer lane where its edge is otherwise");
            scene.Point(new Vector2(0.4f, 20f), null);
            Require(scene.Marked == side, "the road goes where its Spine is");
            Require(!scene.Pull(new Vector2(0.4f, 20f)), "nothing is dragged meanwhile");
            scene.Point(new Vector2(-2f, 0.5f), null);
            Require(scene.Marked == scene.Junctions.Single(), "a Junction is there apart from its roads");

            text = scene.Text;
            Require(Click(scene, 1.5f, 20f) && scene.Avenues.Count == 3 && scene.Text.EndsWith("APPLY t1 TO r3")
                && scene.Avenues.Sum(avenue => avenue.Lanes.Count) == 5, "one lane is deleted");
            Require(Click(scene, -1.5f, 20f) && scene.Avenues.Count == 2, "with the last lane the road goes");
            Require(scene.Undo() && scene.Undo() && scene.Text == text, "both come back");

            // Where an inner lane has gone, another click does not take all of the road.
            scene.IsDeleting = false;
            Require(scene.Run("DEFINE template wide AS (-4.5b, -1.5b, 1.5f, 4.5f) WIDTH 3 SHOULDER 1\n"
                + "APPLY wide TO r1"), "a road gets four lanes");
            scene.IsDeleting = true;
            Require(Click(scene, -25f, -1.5f) && !Click(scene, -25f, -1.5f) && scene.Marked == null
                && scene.Avenues.Count == 3 && scene.Avenues.Max(avenue => avenue.Lanes.Count) == 3,
                "a gap between lanes is nothing to delete");
            Require(scene.Undo(), "the lane comes back");
            (scene.IsDeleting, scene.IsClosing) = (false, true);
            Require(Click(scene, -25f, -1.5f) && scene.Avenues.Max(avenue => avenue.Lanes.Count) == 3
                && DraftScene.GetSides(scene.Avenues[0]) == (-7f, 4f), "the outer lane comes to its place");
            Require(scene.Undo() && scene.Undo() && scene.Text == text, "the road is as before");
            scene.Point(new Vector2(-25f, 0.4f), null);
            Require(scene.Marked == null && scene.Handle == TdlHandle.Spine, "only a lane means something else then");
            (scene.IsDeleting, scene.IsClosing) = (true, false);

            // Only the Junction goes, and all roads stay as they are.
            var lanes = FindLanes();
            Require(Click(scene, -2f, 0.5f) && !scene.Junctions.Any() && scene.Nodes.Count == 6
                && FindLanes().SequenceEqual(lanes), "a Junction is erased, and its roads end before it");
            Require(!Click(scene, 0f, 0f), "nothing is left of an erased Junction");
            Require(scene.Undo() && scene.Junctions.Single().Ends.Count == 3 && scene.Nodes.Count == 4,
                "an erased Junction comes back");
            Require(Click(scene, 0.4f, 20f) && !scene.Avenues.Contains(side)
                && scene.Avenues.Count == 2 && !scene.Junctions.Any()
                && scene.Marked == null, "one road is erased, and the others go right on again");
            Require(!Click(scene, 0.4f, 20f), "an erased road is not there any more");
            Require(Click(scene, -20f, 0.4f) && !scene.Avenues.Contains(left) && scene.Avenues.Single() == right
                && scene.Nodes.Count == 2, "any road can be erased, not only the last one");
            CheckGround(scene, "tools");
            Require(scene.Undo() && scene.Avenues.SequenceEqual(new[] { left, right }) && scene.Undo()
                && scene.Avenues.Contains(side) && scene.Junctions.Single().Ends.Count == 3 && scene.Marked == left,
                "the same roads come back, and the pointer is still at one");

            (Vector2, Vector2)[] FindLanes() => scene.Avenues.SelectMany(avenue => avenue.Lanes)
                .Select(lane => (Round(lane.Start.Position), Round(lane.End.Position))).ToArray();
            static Vector2 Round(Vector2 place) => new(MathF.Round(place.X, 3) + 0f, MathF.Round(place.Y, 3) + 0f);
            static Vector2 GetMiddle(Avenue avenue) => avenue.Spine.GetPosition((avenue.Spine.Length / 2f, 0f));

            // Whether something was dragged.
            bool Pull(Vector2 from, Node node, params Vector2[] places)
            {
                scene.Point(from, node);
                Require(scene.Pull(from), "the pointer takes hold");
                foreach (var place in places) scene.PullTo(place);
                return !scene.EndPull();
            }
        }

        // Lanes are picked with one click after another, and the next one draws a road that branches off them.
        private static void VerifyLanes()
        {
            using var scene = new DraftScene();
            scene.Take(DraftScene.Templates[1]);
            Click(scene, -50f, 0f);
            Click(scene, 50f, 0f);
            scene.Stop();
            scene.Point(new Vector2(0f, -0.6f), null);
            Require(scene.PointedLane == null && scene.End == Vector2.Zero && scene.Handle == TdlHandle.Spine,
                "a new road starts on the Spine");
            var road = scene.Avenues.Single();
            var text = scene.Text;
            Require(scene.FreeLanes.Count == 8, "every lane ends or starts at an end of the road");

            // What a place on the road means
            foreach (var (y, lane) in new[] { (-4.5f, 3), (-6.4f, 3), (-0.8f, 2), (0.8f, 1), (3.1f, 0) })
            {
                scene.Point(new Vector2(0f, y), null);
                Require(scene.PointedLane is { Avenue: var avenue, Along: 50f } pointed && avenue == road
                    && pointed.Lanes.Single() == road.Lanes[lane], $"a lane is pointed at {y} m beside the Spine");
            }
            scene.Point(new Vector2(0f, 7.2f), null);
            Require(scene.PointedLane == null, "no lane is meant beside the road");

            // Picking. The Spine and the edges have no meaning of their own then.
            Require(Click(scene, 0f, -4.5f) && Is(3), "a lane is picked");
            scene.Point(new Vector2(0f, -0.1f), null);
            Require(scene.PointedLane?.Lanes.Single() == road.Lanes[2] && scene.Edge == null, "all of a lane is meant");
            scene.Point(new Vector2(0f, -6.9f), null);
            Require(scene.PointedLane?.Lanes.Single() == road.Lanes[3] && scene.Edge == null, "also its shoulder");
            Require(Click(scene, 2f, 4.5f) && Is(0, 1, 2, 3), "all lanes up to another one are picked");
            Require(Click(scene, 0f, 4.5f) && Is(1, 2, 3) && Click(scene, 0f, 1.5f) && Is(2, 3),
                "outer lanes are taken out again");
            Require(Click(scene, 20f, -4.5f) && Is(3) && scene.Picked.Along == 70f, "farther away it begins again");
            Require(Click(scene, 20f, -4.5f) && scene.Picked == null, "the last lane is taken out");
            Require(Click(scene, -48f, -4.5f) && scene.Picked.Along == 0f, "near to an end the lanes are picked there");
            scene.Stop();
            Require(scene.Picked == null && scene.Text == text && scene.Avenues.Single() == road,
                "nothing has happened to the road");

            // Drawing
            Click(scene, -20f, -1.5f);
            Require(!Click(scene, 20f, 30f) && scene.Picked != null
                && scene.Text.EndsWith("-- 안 됨: r1의 30 m에서 차선 1개로 (20, 30)"), "no lane leaves across the others");
            Require(Click(scene, 20f, -30f) && scene.Avenues[^1].Lanes.Single().Previous.Count == 2,
                "an inner lane leaves together with the one beside it");
            scene.Undo();
            scene.Stop();
            Click(scene, -20f, -4.5f);
            scene.Point(new Vector2(20f, -30f), null);
            Require(scene.CanDraw && scene.Start == new Vector2(-20f, -4.5f) && scene.Sides == (-2.5f, 2.5f),
                "the next road is as wide as the lane");
            Require(scene.Click() && scene.Avenues.Count == 2 && scene.Avenues[0] == road
                && road.Openings.Single().Lanes.Count == 1 && scene.Junctions.Single().Branches.Count == 1
                && scene.Template.Lanes.Count == 4, "a road branches off the lane");
            Require(Click(scene, 40f, -30f) && scene.Avenues[^1].Lanes.Count == 1, "it goes on with the same lane");
            scene.Stop();
            Require(scene.Marks.Single() == new Vector2(-20f, -4.5f), "the place where it branches off is marked");
            Require(scene.Mesh.Normals.All(normal => normal.Y > 0.99f), "a branch is seen from above");

            // The Junction only has one of the lanes, and the others can still be picked beside it.
            scene.Point(new Vector2(-15f, -6f), null);
            Require(scene.PointedLane == null && scene.End == new Vector2(-20f, -4.5f), "a Junction is at its point");
            scene.Point(new Vector2(-15f, 1.5f), null);
            Require(scene.PointedLane?.Lanes.Single() == road.Lanes[1], "another lane goes on beside it");

            // Moving
            scene.Stop();
            Drag(scene, scene.Nodes.Single(node => node.Position == new Vector2(-50f, 0f)), new Vector2(-50f, 12f));
            scene.EndTurn();
            Require(scene.Marks.Single() != new Vector2(-20f, -4.5f) && scene.Junctions.Count() == 2
                && scene.Undo() && scene.Marks.Single() == new Vector2(-20f, -4.5f), "the branch moves with its road");

            // Erasing
            scene.IsDeleting = true;
            Require(Click(scene, -15f, -6f) && !scene.Junctions.Any(junction => junction.Branches.Count > 0)
                && scene.Avenues.Count == 3 && scene.Marks.Count == 0 && scene.Undo(), "the branch comes off");
            Require(Click(scene, -40f, 0.2f) && scene.Avenues.Count == 2 && scene.Marks.Count == 0
                && scene.Undo() && scene.Marks.Count == 1, "the road goes, and the branch stays");
            Require(Click(scene, 5f, -20f) && scene.Avenues.Count == 2 && scene.Marks.Count == 0,
                "the branch goes, and the point beside the road with it");
            Require(scene.Undo() && scene.Undo() && scene.Undo() && scene.Avenues.Single() == road,
                "a branch is undone at once");

            // A road parts at its end. The second branch begins where the first one has left some lanes free.
            scene.IsDeleting = false;
            Require(Click(scene, 50.4f, -4.5f) && Click(scene, 50f, -1.5f) && Is(2, 3) && scene.Picked.Along == 100f
                && Click(scene, 100f, -20f), "two lanes branch off at the end");
            scene.Stop();
            Require(scene.FreeLanes.Count(free => free.Avenue == road) == 6, "the other lanes are free");
            foreach (var lane in new[] { 0, 1 })
            {
                var place = road.Lanes[lane].Start.Position + new Vector2(0.4f, 0f);
                Require(Click(scene, place.X, place.Y), "a free lane is picked over a Junction");
            }
            Require(Is(0, 1) && Click(scene, 100f, 20f) && scene.Junctions.Single().Branches.Count == 2
                && road.Lanes.All(lane => lane.Next.Count + lane.Previous.Count == 1), "the road has two branches");

            bool Is(params int[] lanes) =>
                scene.Picked != null && scene.Picked.Lanes.SequenceEqual(lanes.Select(lane => road.Lanes[lane]));
        }

        // The edges of a road and the places beside it, which change it without another tool.
        private static void VerifyEdges()
        {
            using var scene = new DraftScene();
            Click(scene, -40f, 0f);
            Click(scene, 40f, 0f);
            scene.Stop();
            // From the Spine to the edge of the pavement, which is 4 m away.
            foreach (var (y, handle) in new[]
            {
                (-3.7f, TdlHandle.Shoulder), (4.3f, TdlHandle.Shoulder), (4.6f, TdlHandle.NewLane),
                (-6.2f, TdlHandle.NewLane), (-6.6f, TdlHandle.Ground), (3.3f, TdlHandle.Lanes),
                (0.7f, TdlHandle.Spine),
            })
            {
                scene.Point(new Vector2(5f, y), null);
                Require(scene.Handle == handle && scene.Edge.HasValue == handle is TdlHandle.Shoulder
                    or TdlHandle.NewLane, $"{y} m beside the Spine is {scene.Handle}, not {handle}");
            }
            scene.Point(new Vector2(41f, -4.6f), null);
            Require(scene.Handle == TdlHandle.Ground, "a road has no edge behind its end");
            // Seen from far away, the same edge reaches farther.
            scene.Point(new Vector2(5f, -5f), null, scale: 0.2f);
            Require(scene.Handle == TdlHandle.Shoulder, "an edge can be taken on a small picture");

            // Another lane, on the side of the pointer
            Require(Click(scene, 5f, -5f) && scene.Avenues.Single().Lanes.Count == 3
                && DraftScene.GetSides(scene.Avenues.Single()) == (-4f, 7f), "a road gets a lane on its right");
            Require(scene.Text.EndsWith("DEFINE template t1 AS (-1.5b, 1.5f, 4.5f) WIDTH 3 SHOULDER 1\nAPPLY t1 TO r1"),
                $"the lane is a text: {scene.Text}");
            CheckGround(scene, "a road with another lane", 11f);

            // Both shoulders are as wide as the one that is pulled.
            var text = scene.Text;
            Pull(-7f, -7.6f);
            Require(scene.IsPulling && scene.Change?.Template.Shoulder == 1.5f && scene.Text == text
                && scene.Avenues.Single().Shoulder == 1.5f, "a shoulder follows the pointer");
            CheckGround(scene, "a road that is getting other shoulders", 12f);
            scene.EndPull();
            Require(scene.Avenues.Single().Shoulder == 1.5f && scene.Text.EndsWith("APPLY t2 TO r1"),
                "a road gets other shoulders");
            CheckGround(scene, "a road with other shoulders", 12f);
            Pull(4.5f, 3f);
            CheckGround(scene, "a road that is getting no shoulders", 9f);
            scene.Stop();
            Require(!scene.IsPulling && scene.Avenues.Single().Shoulder == 1.5f, "a pull is taken back");
            CheckGround(scene, "a road that has its shoulders again", 12f);
            Require(scene.Undo() && scene.Undo() && scene.Avenues.Single().Lanes.Count == 2
                && scene.Avenues.Single().Shoulder == 1f, "both are undone");

            // The corner would need more than the short road has.
            Require(Click(scene, 40f, 0f, scene.Nodes[1]) && Click(scene, 40f, 11f), "a short road goes to the left");
            scene.Stop();
            text = scene.Text;
            Require(!Click(scene, 5f, 5f) && scene.Text == text + "\n-- 안 됨: r1에 차선 더하기"
                && scene.Error.Contains("r2 is 11 long, but needs"), $"no lane fits there: {scene.Error}");
            Pull(4f, 7f);
            scene.EndPull();
            Require(scene.Text.EndsWith("-- 안 됨: r1의 갓길 4 m") && scene.Avenues[0].Shoulder == 1f,
                "neither does a wide shoulder");

            // Like the road that it goes on from, or like the next one.
            scene.Take(DraftScene.Templates[2]);
            foreach (var (keeps, count) in new[] { (true, 2), (false, 1) })
            {
                Require(Click(scene, -40f, 0f, scene.Nodes[0]), "a road goes on from the other end");
                scene.KeepsTemplate = keeps;
                Require(Click(scene, -80f, keeps ? 10f : -30f) && scene.Avenues[^1].Lanes.Count == count,
                    $"the next road has {count} lanes");
                scene.Stop();
            }

            void Pull(float from, float to)
            {
                scene.Point(new Vector2(5f, from), null);
                Require(scene.Pull(new Vector2(5f, from)) && scene.IsPulling, "a shoulder can be taken");
                scene.PullTo(new Vector2(5f, to));
            }
        }

        // What would be deleted is shown as a whole, in whatever direction its road goes.
        private static void VerifyMarks()
        {
            foreach (var template in DraftScene.Templates)
                foreach (var angle in new[] { 0f, 9.5f, 77f, 141f, 200f, 305f })
                {
                    using var scene = new DraftScene();
                    scene.Take(template);
                    var (way, next) = (GetWay(angle), GetWay(angle - 40f));
                    Click(scene, -30f * way.X, -30f * way.Y);
                    Click(scene, 0f, 0f);
                    Click(scene, 30f * next.X, 30f * next.Y);
                    scene.Stop();
                    scene.IsDeleting = true;

                    foreach (var place in new[] { -20f * way, 20f * next, Vector2.Zero })
                    {
                        scene.Point(place, null);
                        var design = scene.Marked is Junction junction
                            ? scene.Designs.GetDesign(junction) : scene.Designs.GetDesign((Avenue)scene.Marked);
                        Require(scene.MarkedGround.Count == design.Pavement.Count
                            && design.Pavement.Zip(scene.MarkedGround).All(each => IsSame(each.First, each.Second)),
                            $"all of the {scene.Marked.GetType().Name} is marked at {angle} degrees");
                    }
                }

            static Vector2 GetWay(float angle) =>
                new(MathF.Cos(angle * MathF.PI / 180f), MathF.Sin(angle * MathF.PI / 180f));

            // At places all over the area, none of which lies at a corner.
            static bool IsSame(Area area, Vector2[] corners) => Enumerable.Range(0, 20 * 20).All(i =>
            {
                var rate = new Vector2((i % 20 + 0.37f) / 20f, (i / 20 + 0.61f) / 20f);
                var place = area.Min + (area.Max - area.Min) * rate;
                return area.Contains(place) == Contains(corners, place);
            });

            static bool Contains(Vector2[] corners, Vector2 place)
            {
                var isInside = false;
                for (int i = 0; i < corners.Length; i++)
                {
                    var (from, to) = (corners[i], corners[(i + 1) % corners.Length]);
                    if (from.Y > place.Y == to.Y > place.Y) continue;
                    var x = from.X + (to.X - from.X) * (place.Y - from.Y) / (to.Y - from.Y);
                    if (place.X < x) isInside = !isInside;
                }

                return isInside;
            }
        }

        // Straight on from a road or turned by 45 degrees, along the line of what is dragged, and to other roads on the
        // way.
        private static void VerifySlopes()
        {
            using var scene = new DraftScene();
            scene.Run("DEFINE point p1 AS (-40, -20) DEFINE point p2 AS (-10, -10) "
                + "DEFINE road r1 FROM p1, p2 WITH now DEFINE road r2 FROM (30, -30), (30, 30) WITH now "
                + "DEFINE road r3 FROM (-40, 25), (-10, 25) WITH now");
            scene.KeepsSlope = true;
            scene.Point(new Vector2(3f, 12f), null);
            Require(scene.End == new Vector2(3f, 12f), "nothing is kept before there is a start");

            // The way comes to the place on the line that is nearest to the pointer.
            Require(Click(scene, -10f, -10f, scene.Nodes[1]), "a road goes on from the end of another one");
            scene.Point(new Vector2(3f, -3f), null);
            Require(IsAhead(scene.End) && MathF.Abs(Vector2.Dot(scene.End - new Vector2(3f, -3f), new Vector2(3f, 1f)))
                < 0.01f && scene.CanDraw, "the next road goes straight on");
            foreach (var (x, y, turn) in new[]
            {
                (3f, 12f, 45f), (-14f, 0f, 90f), (-30f, 5f, 135f), (5f, -22f, -45f), (-8f, -25f, -90f),
            })
            {
                scene.Point(new Vector2(x, y), null);
                var (next, ahead) = (scene.End - new Vector2(-10f, -10f), new Vector2(3f, 1f));
                var angle = MathF.Atan2(ahead.X * next.Y - ahead.Y * next.X, Vector2.Dot(ahead, next))
                    * 180f / MathF.PI;
                Require(MathF.Abs(angle - turn) < 0.01f && scene.CanDraw,
                    $"the next road turns by {turn} degrees, not by {angle}");
            }
            // Another road is met where both lines cross.
            scene.Point(new Vector2(31.5f, 6f), null);
            Require(scene.IsOnRoad && scene.End.X == 30f && IsAhead(scene.End), "the slope is kept up to another road");
            Require(scene.Click() && scene.Avenues.Count == 5 && scene.Junctions.Single().Ends.Count == 3,
                "both roads meet there");
            var text = scene.Text;
            Require(text.Contains("DEFINE road r4") || text.Contains("DEFINE road r5"), "it is a text like any other");
            CheckGround(scene, "a road that goes straight on");
            Require(scene.Undo(), "it is undone");

            // The end of a road only moves in its line, and without the key it goes everywhere again.
            scene.Stop();
            var end = scene.Nodes[1];
            scene.Point(end.Position, end);
            Require(scene.Pull(end.Position), "the end is held");
            scene.PullTo(new Vector2(-4f, 0f));
            Require(IsAhead(end.Position) && end.Position != new Vector2(-10f, -10f), "the end stays in its line");
            scene.KeepsSlope = false;
            scene.PullTo(new Vector2(-4f, 0f));
            Require(end.Position == new Vector2(-4f, 0f), "without the slope it follows the pointer");
            scene.Stop();

            // So does a road that is dragged by its Spine.
            scene.KeepsSlope = true;
            scene.Point(new Vector2(-25f, 25.2f), null);
            Require(scene.Pull(new Vector2(-25f, 25.2f)), "the road is held");
            scene.PullTo(new Vector2(-18f, 27f));
            Require(scene.Dragged is { Way: { Y: 0f } way } && MathF.Abs(way.X - 7f) < 0.1f,
                "a road glides in its line");
            scene.PullTo(new Vector2(-24f, 35f));
            Require(scene.Dragged is { Way: { X: 0f } aside } && MathF.Abs(aside.Y - 10f) < 0.3f, "or straight aside");
            scene.Stop();

            // On the line of the first road, to a millimeter.
            static bool IsAhead(Vector2 place) => MathF.Abs((place.Y + 10f) * 3f - (place.X + 10f)) < 0.01f;
        }

        // A curve needs one click more. The road is as large as a straight one of its length, and never folds.
        private static void VerifyCurves()
        {
            foreach (var template in DraftScene.Templates)
                foreach (var (bend, end) in new[]
                {
                    (new Vector2(10f, -20f), new Vector2(10f, 20f)), (new Vector2(-10f, 30f), new Vector2(40f, -20f)),
                    (new Vector2(-5f, -21f), new Vector2(35f, -20f)),
                })
                {
                    using var scene = new DraftScene();
                    scene.Take(template);
                    scene.Line = SpineType.Quadratic;
                    Require(!scene.AwaitsBend && Click(scene, -30f, -20f) && scene.AwaitsBend,
                        "a curve starts at a point");
                    var count = scene.Editor.Sentences.Count;
                    Require(!Click(scene, -30f, -20.5f) && Click(scene, bend.X, bend.Y) && scene.Bend == bend
                        && scene.Editor.Sentences.Count == count, "the bend is no text yet");
                    scene.Point(end, null);
                    Require(scene.CanDraw && scene.Way.Count > 10 && scene.Way[0] == new Vector2(-30f, -20f)
                        && scene.Way[^1] == end, "the way is shown before");
                    var way = scene.Way.Skip(1).Select((place, i) => Vector2.Distance(place, scene.Way[i])).Sum();
                    Require(scene.Click() && scene.AwaitsBend && scene.Text.EndsWith(FormattableString.Invariant(
                        $"DEFINE road r1 FROM p1, p2 WITH now, quadratic(({bend.X}, {bend.Y}))")),
                        $"it is a text: {scene.Text}");
                    scene.Stop();

                    var (left, right) = new TemplateSketch(template).Pavement;
                    Require(MathF.Abs(scene.Avenues[0].Spine.Length - way) < 0.001f, "it is as long as it was shown");
                    CheckGround(scene, "a curve", right - left);
                    // What is dropped is shown in its form.
                    scene.IsDeleting = true;
                    scene.Point(scene.Avenues[0].Spine.GetPosition((way * 0.3f, 0f)), null);
                    var (corners, design) = (scene.MarkedGround, scene.Designs.GetDesign(scene.Avenues[0]));
                    Require(scene.Marked == scene.Avenues[0] && corners.Count == design.Pavement.Count
                        && corners.Sum(each => each.Length) > 40, "a whole curve is marked");
                    scene.IsDeleting = false;

                    // A road goes on from the middle of it, and all of it is the same once more.
                    var middle = scene.Avenues[0].Spine.GetPosition((way / 2f, 0f));
                    var across = scene.Avenues[0].Spine.GetPosition((way / 2f, 18f)) - middle;
                    scene.Line = SpineType.Straight;
                    Require(Click(scene, middle.X, middle.Y) && scene.Avenues.Count == 2
                        && Click(scene, middle.X + across.X, middle.Y + across.Y) && scene.Junctions.Count() == 1,
                        "a curve is split like any other road");
                    scene.Stop();
                    Require(MathF.Abs(scene.Bends.Count - 2f) < 1f, "both halves are curves");
                    CheckGround(scene, "a road from a curve");
                    while (scene.Undo()) { }
                    Require(scene.IsEmpty, "all of it is undone");
                }

            // The kind of line can be changed on the way.
            using var draft = new DraftScene();
            draft.Line = SpineType.Quadratic;
            Require(Click(draft, -30f, 0f) && Click(draft, 0f, 20f) && draft.Bend != null, "a curve is begun");
            draft.Line = SpineType.Straight;
            Require(draft.Bend == null && draft.Way.Count == 2 && Click(draft, 20f, 0f)
                && draft.Text.EndsWith("DEFINE road r1 FROM p1, p2 WITH now"), "it gets straight again");
            draft.Line = SpineType.Quadratic;
            Require(draft.AwaitsBend && !Click(draft, 20.5f, 0f) && draft.Text.EndsWith("로 휘기"),
                "the bend is not where it starts");
            Require(Click(draft, 25f, 0f) && !Click(draft, 21f, 3f) && draft.Bend != null && !draft.CanDraw,
                "the lanes cannot turn like that, and the bend stays");
        }

        // By its Spine, which stays under the pointer, and by the place that it is pulled to.
        private static void VerifyBending()
        {
            using var scene = new DraftScene();
            scene.Run("DEFINE road r1 FROM (-40, 0), (0, 0) WITH now DEFINE road r2 FROM p2, (0, 30) WITH now");
            var text = scene.Text;
            scene.IsBending = true;
            scene.Point(new Vector2(-24f, 0.3f), null);
            Require(scene.Handle == TdlHandle.Spine && scene.Pull(new Vector2(-24f, 0.3f)), "the Spine is held");
            scene.PullTo(new Vector2(-24f, -7.7f));
            Require(scene.Bending is { } bending && scene.CanChange && scene.Text == text
                && bending.Spine.Min(place => Vector2.Distance(place, new Vector2(-24f, -8f))) < 0.7f,
                "the line follows the pointer");
            CheckGround(scene, "a road that is bent now");
            scene.Stop();
            Require(scene.Text == text && scene.Bends.Count == 0, "it can be stopped");
            CheckGround(scene, "a road that is straight again");
            scene.Point(new Vector2(-24f, 0.3f), null);
            scene.Pull(new Vector2(-24f, 0.3f));
            scene.PullTo(new Vector2(-24f, -7.7f));
            Require(!scene.EndPull() && scene.Text == text + "\nAPPLY quadratic((-20, -16.7)) TO r1",
                $"it is a text: {scene.Text}");
            CheckGround(scene, "a road that was bent");

            // A click with the same key still goes on from there.
            scene.Point(new Vector2(-40f, 0f), scene.Nodes[0]);
            scene.IsBending = false;
            scene.Point(new Vector2(-20f, -16.6f), null);
            Require(scene.Handle == TdlHandle.Bend && !scene.CanDraw && scene.PointedBend != null,
                "the bend can be taken");
            Require(scene.Pull(new Vector2(-20f, -16.6f)), "it is held");
            scene.PullTo(new Vector2(-16f, 12.4f));
            Require(!scene.EndPull() && scene.Text.EndsWith("MOVE r1.handles[0] TO (-16, 12.3)"),
                $"the bend goes along: {scene.Text}");

            // Straight on into the road behind it.
            scene.KeepsSlope = true;
            scene.Point(new Vector2(-16f, 12.3f), null);
            scene.Pull(new Vector2(-16f, 12.3f));
            scene.PullTo(new Vector2(-3f, -17f));
            Require(scene.Bending?.Bend == new Vector2(0f, -17f), $"the bend keeps the slope: {scene.Bending?.Bend}");
            scene.EndPull();
            Require(scene.Junctions.Count() == 0, "both roads lie in one line at the point");
            CheckGround(scene, "a road that goes on into a curve");

            // Too much for its lanes
            text = scene.Text;
            scene.KeepsSlope = false;
            scene.Point(new Vector2(0f, -17f), null);
            scene.Pull(new Vector2(0f, -17f));
            scene.PullTo(new Vector2(-39f, -4f));
            Require(!scene.CanChange && !scene.EndPull() && scene.Text == text + "\n-- 안 됨: r1: (-39, -4)로 휘기"
                && scene.Error.Contains("turns with a radius of"), $"it is refused: {scene.Error}");
            // From a bend that does fit it stays there.
            scene.Pull(new Vector2(0f, -17f));
            scene.PullTo(new Vector2(-4f, -17f));
            scene.PullTo(new Vector2(-39f, -4f));
            Require(!scene.CanChange && !scene.EndPull() && scene.Text.EndsWith("MOVE r1.handles[0] TO (-4, -17)"),
                $"it stays where it did fit: {scene.Text}");
            while (scene.Undo()) { }
            Require(scene.IsEmpty, "all of it is undone");
        }

        // A rectangle selects roads, or deletes them at once, and what is selected moves and goes together.
        private static void VerifySelecting()
        {
            using var scene = new DraftScene();
            scene.Run("DEFINE road r1 FROM (-40, 0), (0, 0) WITH now DEFINE road r2 FROM p2, (0, 30) WITH now "
                + "DEFINE road r3 FROM (20, -20), (50, -20) WITH now");
            var (text, roads) = (scene.Text, scene.Avenues.ToArray());
            scene.Point(new Vector2(-20f, -10f), null);
            Require(!scene.IsSelecting && !scene.Pull(new Vector2(-20f, -10f)), "nothing is selected to draw");
            Click(scene, -20f, 20f);
            var changes = 0;
            scene.LineChanged += () => changes++;
            scene.Line = null;
            Require(scene.IsSelecting && scene.Text == text && !scene.IsDrawing && changes == 1,
                "a road that was begun ends with the line");

            // A road is clicked anywhere on its pavement, and its points mean nothing.
            Require(Click(scene, -20f, 2.5f) && scene.Selected.SequenceEqual(roads[..1]), "a click selects a road");
            scene.SelectType = SelectType.Additional;
            Require(Click(scene, 30f, -21f) && !Click(scene, 30f, -21f) && scene.Selected.Count == 2, "or adds it");
            scene.SelectType = SelectType.Subtractive;
            Require(Click(scene, -20f, 0f) && scene.Selected.SequenceEqual(roads[2..]), "or takes it away");
            scene.SelectType = SelectType.Clean;
            scene.Point(new Vector2(0f, 0f), scene.Nodes[1]);
            Require(scene.Handle == TdlHandle.Ground && scene.PointedRoad == null, "a point is no road");
            Require(Click(scene, -20f, 20f) && scene.Selected.Count == 0 && !Click(scene, -20f, 20f)
                && scene.Text == text, "a click beside the roads lets go of them");

            Require(Frame(-20f, -10f, 10f, 10f) && scene.Selected.SequenceEqual(roads[..2]) && scene.Text == text,
                "a rectangle selects what it touches");
            scene.IsEnclosing = true;
            Require(Frame(-20f, -10f, 10f, 40f) && scene.Selected.SequenceEqual(new[] { roads[1] }),
                "or only what lies inside");
            Require(Frame(10f, -30f, 54f, -10f, SelectType.Additional)
                && scene.Selected.SequenceEqual(roads[1..]), "a rectangle adds");
            Require(Frame(10f, -30f, 54f, -10f, SelectType.Subtractive)
                && scene.Selected.SequenceEqual(new[] { roads[1] }), "and takes away");
            scene.IsEnclosing = false;

            // The view can be turned.
            scene.AreaRotation = 90f;
            Begin(-20f, -10f);
            scene.PullTo(new Vector2(10f, 10f));
            Require(scene.Area is { Roads: { Count: 2 }, Corners: var corners }
                && Vector2.Distance(corners[1], new Vector2(-20f, 10f)) < 0.001f, "its sides are turned like the view");
            scene.Stop();
            Require(scene.Area == null && scene.Selected.SequenceEqual(new[] { roads[1] }), "it can be stopped");
            scene.AreaRotation = 0f;

            // One of them takes the other along.
            Frame(-20f, -10f, 10f, 10f);
            scene.Point(new Vector2(-20f, 0.2f), null);
            Require(scene.Handle == TdlHandle.Spine && scene.Pull(new Vector2(-20f, 0.2f)), "the Spine is held");
            scene.PullTo(new Vector2(-22f, -9.8f));
            Require(scene.Dragged is { Roads: { Count: 2 }, Way: var way } && way == new Vector2(-2f, -10f),
                $"both are dragged: {scene.Dragged?.Way}");
            Require(scene.IsFollowing && scene.Text == text && scene.Nodes[0].Position == new Vector2(-42f, -10f)
                && scene.Nodes[2].Position == new Vector2(-2f, 20f), "both follow the pointer before there is a text");
            CheckGround(scene, "roads that are on their way");
            Require(!scene.EndPull() && scene.Text == text + "\nMOVE r1, r2 BY (-2, -10)",
                $"both ways are one text: {scene.Text}");
            CheckGround(scene, "roads that were moved together");
            scene.Undo();
            Require(scene.Selected.Count == 2 && scene.Text == text, "they are still selected after an Undo");

            // Anywhere on one of them, also at a lane.
            scene.IsDeleting = true;
            scene.Point(new Vector2(-20f, 2f), null);
            Require(scene.Handle == TdlHandle.Spine && scene.MarkedRoads.Count == 2 && scene.MarkedGround.Count >= 2
                && scene.CanDraw, "both would go");
            Require(scene.Click() && scene.Text == text + "\nDROP r1, r2, p1, p2, p3" && scene.Avenues.Count == 1,
                $"both have gone: {scene.Text}");
            scene.Undo();
            Begin(-20f, -1f);
            scene.PullTo(new Vector2(30f, 10f));
            Require(scene.MarkedRoads.SequenceEqual(roads[..2]) && scene.Text == text, "a rectangle shows what goes");
            scene.PullTo(new Vector2(30f, -30f));
            Require(!scene.EndPull() && scene.Text == text + "\nDROP r1, r3, p1, p4, p5",
                $"a rectangle deletes: {scene.Text}");
            scene.Undo();
            scene.IsDeleting = false;

            Require(!scene.EraseSelected(), "nothing is selected any more");
            Frame(10f, 40f, -10f, 20f);
            Require(scene.EraseSelected() && scene.Text == text + "\nDROP r2, p3", $"the key deletes: {scene.Text}");
            Frame(-20f, -30f, 30f, 10f);
            scene.Stop();
            Require(scene.Selected.Count == 0, "a stop lets go of them");

            // Another road than the selected ones goes alone, and is selected then. None is any more to draw.
            scene.Undo();
            Frame(-20f, -10f, 10f, 10f);
            scene.Point(new Vector2(35f, -21f), null);
            scene.Pull(new Vector2(35f, -21f));
            scene.PullTo(new Vector2(35f, -26f));
            Require(!scene.EndPull() && scene.Text == text + "\nMOVE r3 BY (0, -5)"
                && scene.Selected.SequenceEqual(roads[2..]), $"another road goes alone: {scene.Text}");
            scene.Line = SpineType.Quadratic;
            Require(scene.Selected.Count == 0 && !scene.IsSelecting && Click(scene, -40f, 0f, scene.Nodes[0])
                && scene.AwaitsBend, "a line draws again");
            scene.Stop();
            while (scene.Undo()) { }
            Require(scene.IsEmpty, "all of it is undone");
            VerifyCorners();
            VerifyBulldozing();

            void Begin(float x, float y)
            {
                scene.Point(new Vector2(x, y), null);
                Require(scene.Pull(new Vector2(x, y)), "a rectangle begins");
            }

            bool Frame(float startX, float startY, float endX, float endY, SelectType type = SelectType.Clean)
            {
                Begin(startX, startY);
                scene.SelectType = type;
                scene.PullTo(new Vector2(endX, endY));
                return scene.Area != null && !scene.EndPull();
            }
        }

        // The corner between two roads is selected and deleted without them.
        private static void VerifyCorners()
        {
            using var scene = CreateCorner();
            var (text, roads) = (scene.Text, scene.Avenues.ToArray());
            scene.Line = null;
            var corner = scene.Junctions.Single();
            // All of its pavement counts, and not only its point.
            foreach (var place in new[] { new Vector2(0f, 0f), new Vector2(-3f, 1f) })
            {
                scene.Point(place, null);
                Require(scene.PointedJunction == corner && scene.PointedRoad == null && scene.CanDraw,
                    $"the corner is there at {place}");
            }
            Require(Click(scene, 0f, 0f) && scene.SelectedJunctions.SequenceEqual(new[] { corner })
                && scene.Selected.Count == 0 && scene.GetGround(corner).Count > 0 && scene.Text == text,
                "a click selects a corner");
            scene.SelectType = SelectType.Additional;
            Require(Click(scene, -20f, 0f) && scene.Selected.Count == 1 && scene.SelectedJunctions.Count == 1,
                "together with a road");
            scene.SelectType = SelectType.Subtractive;
            Require(Click(scene, 0f, 0f) && scene.Selected.Count == 1 && scene.SelectedJunctions.Count == 0,
                "or takes it away");
            scene.SelectType = SelectType.Clean;
            Require(Click(scene, 0f, 0f) && scene.Selected.Count == 0, "or selects it instead of the road");
            Require(scene.EraseSelected() && scene.Text == text + "\nSINGLE DROP p2  -- p4, p5" && !scene.Junctions.Any()
                && scene.Avenues.SequenceEqual(roads), $"only the corner is deleted: {scene.Text}");
            CheckGround(scene, "roads without their corner");
            scene.Undo();
            Require(scene.Junctions.Any() && scene.SelectedJunctions.Count == 0, "it comes back");
        }

        // One click after another deletes, and nothing has to be selected before.
        private static void VerifyBulldozing()
        {
            using var scene = CreateCorner();
            var text = scene.Text;
            var changes = 0;
            scene.LineChanged += () => changes++;
            scene.IsBulldozing = true;
            Require(scene.IsBulldozing && scene.IsDeleting && scene.IsSelecting && scene.Line == null && changes == 1,
                "the bulldozer is on");
            scene.Point(new Vector2(-20f, 2f), null);
            Require(scene.Marked == scene.Avenues[0] && scene.MarkedRoads.Count == 1, "it shows what goes");
            Require(Click(scene, 0f, 0f) && scene.Text == text + "\nSINGLE DROP p2  -- p4, p5" && scene.IsBulldozing,
                $"a click deletes the corner: {scene.Text}");
            Require(Click(scene, -20f, 2f) && scene.Avenues.Count == 1 && Click(scene, 1f, 20f)
                && scene.Avenues.Count == 0 && !Click(scene, 1f, 20f), "and then one road after the other");
            for (int i = 0; i < 3; i++) scene.Undo();
            Require(scene.Text == text && scene.Avenues.Count == 2 && scene.IsBulldozing, "each click is undone");

            scene.IsBulldozing = false;
            Require(!scene.IsDeleting && scene.Line == SpineType.Straight && changes == 2, "the line comes back");
            scene.Line = null;
            Click(scene, -20f, 0f);
            scene.IsBulldozing = true;
            Require(scene.Selected.Count == 0, "nothing else goes with a click");
            scene.Line = SpineType.Quadratic;
            Require(!scene.IsBulldozing && !scene.IsDeleting && scene.Line == SpineType.Quadratic, "a line ends it");
            // A road that was begun ends as well.
            Click(scene, -20f, 20f);
            scene.IsBulldozing = true;
            Require(scene.Text == text && !scene.IsDrawing, "nothing is left of a road that was begun");
            scene.IsBulldozing = false;
            Require(scene.Line == SpineType.Quadratic, "the same line comes back");
        }

        private static DraftScene CreateCorner()
        {
            var scene = new DraftScene();
            scene.Run("DEFINE road r1 FROM (-40, 0), (0, 0) WITH now DEFINE road r2 FROM p2, (0, 30) WITH now");
            return scene;
        }

        // Everything that is done on the ground is a text, and running all of it again makes the same roads.
        private static void VerifyTexts()
        {
            const string First = "DEFINE template now AS (-1.5b, 1.5f) WIDTH 3 SHOULDER 1";
            using var scene = new DraftScene();
            Require(scene.Text == First && scene.IsEmpty && !scene.CanUndo, "at first there is only a kind of road");
            scene.Take(DraftScene.Templates[1]);
            Click(scene, -20.5f, 5f);
            Click(scene, 20f, 5f);
            Click(scene, 20.5f, 5f);
            scene.Stop();
            scene.Stop();
            scene.Take(DraftScene.Templates[0]);
            Click(scene, 0f, 5.5f);
            Click(scene, 0f, -25f);
            Click(scene, 25f, -25f);
            var end = scene.Nodes.Single(node => node.Position == new Vector2(25f, -25f));

            // A whole drag is one text, and nothing when the point comes back.
            scene.Stop();
            Drag(scene, end, new Vector2(25f, -26f), new Vector2(1f, -25f), new Vector2(26f, -30f));
            scene.EndTurn();
            Drag(scene, end, new Vector2(30f, -30f), new Vector2(26f, -30f));
            scene.EndTurn();
            scene.IsDeleting = true;
            Click(scene, -10f, 5f);

            var expected = string.Join("\n",
                First, "DEFINE template now AS (-4.5b, -1.5b, 1.5f, 4.5f) WIDTH 3 SHOULDER 1",
                "DEFINE point p1 AS (-20.5, 5)", "DEFINE point p2 AS (20, 5)", "DEFINE road r1 FROM p1, p2 WITH now",
                "-- 안 됨: (20.5, 5)", First, "DEFINE point p3 ON r1 AT 20.5", "SPLIT r1 AT p3 INTO r1, r2",
                "DEFINE point p4 AS (0, -25)", "DEFINE road r3 FROM p3, p4 WITH now",
                "DEFINE point p5 AS (25, -25)", "DEFINE road r4 FROM p4, p5 WITH now", "MOVE p5 TO (26, -30)",
                "DROP r1, p1");
            Require(scene.Text == expected, $"every action is written in order:\n{scene.Text}\n");

            // Everything at once is one text as well.
            using var again = new DraftScene();
            Require(again.Run(expected.Replace("\n", "\r\n")) && again.Error == null,
                $"it runs again: {again.Error}");
            Require(again.Nodes.Select(node => node.Position).SequenceEqual(scene.Nodes.Select(node => node.Position))
                && FindEnds(again).SequenceEqual(FindEnds(scene))
                && IsNear(GetArea(again, RoadMaterial.Pavement), GetArea(scene, RoadMaterial.Pavement), 0.00001f),
                "the same roads are made again");
            Require(again.Undo() && again.IsEmpty && again.Text == First && !again.CanUndo,
                "one text is undone at once");

            // A wrong text says why and changes nothing.
            var count = scene.Avenues.Count;
            Require(!scene.Run("DEFINE road x FROM (-40, -20), (-30, -20) WITH now\nMOVE p5 TO (1, -25)")
                && scene.Error.Contains("r4 is 1 long") && scene.Text == expected && scene.Avenues.Count == count,
                $"a text that leaves a road too short is refused: {scene.Error}");
            Require(scene.EraseAll() && scene.IsEmpty && scene.Undo() && scene.Avenues.Count == count
                && scene.Text == expected && scene.Error == null, "all that was erased comes back");

            // Back to the beginning, with the kind of the road.
            Require(scene.Undo() && scene.Avenues.Count == count + 1, "the erased road comes back");
            while (scene.Undo()) { }
            Require(scene.IsEmpty && scene.Text == First && scene.Mesh.Positions.Count == 0
                && TemplateSketch.IsSame(scene.Template, DraftScene.Templates[0]), "everything can be undone");

            // What has no lanes is only shown, and a road can begin there.
            Require(scene.Run("DEFINE line guide FROM (-40, 0), (0, 0) WITH quadratic((-20, 20))\n"
                + "DEFINE point m ON guide AT 10 DEFINE road x FROM m, (-30, -25) WITH now")
                && scene.Guides.Count == 1 && scene.Marks.Count == 1 && scene.Avenues.Count == 1, "lines are shown");

            static IEnumerable<(Vector2, Vector2)> FindEnds(DraftScene scene) => scene.Avenues
                .SelectMany(avenue => avenue.Lanes).Select(lane => (lane.Start.Position, lane.End.Position));
        }

        // Whatever comes during a drag, the texts always tell where the points are.
        private static void VerifyDrag()
        {
            using var scene = new DraftScene();
            Click(scene, -40f, 0f);
            Click(scene, 0f, 0f);
            Click(scene, 40f, 0f);
            scene.Stop();
            var (middle, text) = (scene.Nodes[1], scene.Text);
            var ground = GetArea(scene, RoadMaterial.Pavement);

            // Beside its middle, so that it does not jump to the pointer.
            scene.Press(middle, new Vector2(0.52f, 0.31f));
            scene.Turn(middle, new Vector2(0.52f, 15.33f));
            Require(middle.Position == new Vector2(0f, 15f) && scene.Junctions.Count() == 1 && scene.Text == text,
                "the roads follow before there is a text");

            // Back to the beginning in every way in which a drag can end early.
            foreach (var stop in new Action[] { scene.CancelTurn, scene.Stop })
            {
                if (scene.Manipulator.Mover.State == ManipulatorState.Idle) Drag(scene, middle, new Vector2(5f, 12f));
                stop();
                Require(IsAsBefore() && !scene.Junctions.Any()
                    && IsNear(GetArea(scene, RoadMaterial.Pavement), ground, 0.00001f),
                    "a canceled drag leaves nothing");
                scene.Turn(middle, new Vector2(5f, 12f));
                Require(IsAsBefore(), "a canceled drag does not go on");
            }

            // An Undo in the middle of a drag takes back the text before it, and not the way of the point.
            Drag(scene, middle, new Vector2(0f, 10f));
            scene.EndTurn();
            Drag(scene, middle, new Vector2(0f, 20f));
            Require(scene.Undo() && IsAsBefore(), "an Undo comes before a drag");
            scene.Turn(middle, new Vector2(0f, 20f));
            scene.EndTurn();
            Require(middle.Position == new Vector2(0f, 20f) && scene.Text == text + "\nMOVE p2 TO (0, 20)"
                && scene.Undo() && IsAsBefore(), "the drag goes on after an Undo");

            bool IsAsBefore() => middle.Position == Vector2.Zero && scene.Text == text;
        }

        // The pointer takes hold of the middle of a point and does not let it go yet.
        private static void Drag(BrushScene scene, Node node, params Vector2[] places)
        {
            scene.Press(node, node.Position);
            foreach (var place in places) scene.Turn(node, place);
        }

        private static bool Click(DraftScene scene, float x, float y, Node node = null)
        {
            scene.Point(new Vector2(x, y), node);
            return scene.Click();
        }

        // Each road is as wide as the next one would be, or as wide as it is told, and every vehicle that comes to a
        // bend goes on.
        private static void CheckGround(DraftScene scene, string name, float? told = null)
        {
            var width = told ?? scene.Sides.Right - scene.Sides.Left;
            Require(scene.Avenues.All(avenue => IsNear(
                GetArea(scene.Designs.GetDesign(avenue)), avenue.Spine.Length * width, 0.01f)),
                $"the pavement is as wide as the kind of the road ({name})");
            Require(scene.Junctions.Where(junction => junction.Ends.Count == 2).SelectMany(junction => junction.Ends)
                .All(end => end.Inbound.All(lane => lane.Next.Count > 0)
                    && end.Outbound.All(lane => lane.Previous.Count > 0)),
                $"every lane goes on around a bend ({name})");
            Require(scene.Mesh.Normals.All(normal => normal.Y > 0.99f), "a drawn road is seen from above");
        }

        // The Brush takes all roads of the city, and nobody gets stuck between them.
        private static void VerifyStation()
        {
            using var scene = new StationScene();
            var lanes = scene.Avenues.SelectMany(avenue => avenue.Lanes).ToArray();
            // Where the roads leave the picture.
            var outer = scene.Nodes.Where(node => node.Segments.OfType<Segment>().Count() == 1).ToArray();
            Require(scene.Avenues.Count == 29 && scene.Nodes.Count == 27 && outer.Length == 10,
                "all roads around the station are drawn");
            Require(scene.Avenues.All(avenue => avenue.Lanes.Count > 0 && avenue.Spine.Length > 1f),
                "every road is long enough between its Junctions");

            // Backward from the lanes that leave the picture.
            var ways = new HashSet<Lane>(lanes.Where(lane => lane.Next.Count == 0));
            Require(ways.All(lane => outer.Any(node => Vector2.Distance(node.Position, lane.End.Position) < 15f)),
                "a lane only ends where its road leaves the picture");
            for (var last = ways.ToArray(); last.Length > 0;)
                last = last.SelectMany(lane => lane.Previous).Distinct().Where(ways.Add).ToArray();
            Require(lanes.All(ways.Contains), "every vehicle gets out of the picture");

            Require(scene.Junctions.All(junction => junction.Lanes.All(lane => lane.Path.Length > 1f)),
                "every lane goes across its Junction");
            Require(!scene.Lawn.Any(place => scene.Designs.Designs.Any(design =>
                design.Pavement.Any(area => area.Contains(place)))), "no road lies on the lawn");
            Require(scene.Labels.All(label => MathF.Abs(label.Place.X) < scene.Size.X / 2f
                && MathF.Abs(label.Place.Y) < scene.Size.Y / 2f), "all names lie in the picture");
            Require(scene.Mesh.Normals.All(normal => normal.Y > 0.99f), "the city is seen from above");

            // One point moves, and most of the city is not built again.
            var node = scene.Nodes.OrderBy(node => node.Position.Length()).First();
            var (count, place) = (scene.Builders.Builders.Count, node.Position + new Vector2(3f, -2f));
            Drag(scene, node, place);
            Require(node.Position == place && scene.Avenues.SelectMany(avenue => avenue.Lanes).SequenceEqual(lanes),
                "the roads follow a point of the city");
            Require(scene.Changed.Count > 0 && scene.Changed.Count < count / 2, "the rest of the city stays as it is");
            scene.EndTurn();
            Require(node.Position == place && scene.Avenues.SelectMany(avenue => avenue.Lanes).SequenceEqual(lanes)
                && scene.Editor.Undo() && node.Position == place - new Vector2(3f, -2f),
                "the way of the point is a text");
        }

        // What a pixel shows is what lies on the ground there, also from low above and with ground behind the eye.
        private static void VerifyPictures()
        {
            var views = new[] { CreateView(0f, 90f, 40f), CreateView(40f, 30f, 35f), CreateView(-60f, 11.5f, 12f) };
            var dashes = new[] { (RoadMaterial.WhiteDashed, 3f), (RoadMaterial.WhiteGuide, 1f) };
            foreach (var view in views)
                foreach (var (material, length) in dashes)
                {
                    using var picture = Paint(view, material);
                    var (painted, empty) = (0, 0);
                    for (int y = 0; y < picture.Height; y += 5)
                        for (int x = 0; x < picture.Width; x += 5)
                        {
                            var ray = view.Project(new Vector2(x + 0.5f, picture.Height - y - 0.5f)).Value;
                            var place = ray.Origin - ray.Direction * (ray.Origin.Y / ray.Direction.Y);
                            // Edges are soft, and far away one pixel shows more than one dash.
                            var rest = ((place.Z % length) + length) % length;
                            if (MathF.Min(rest, length - rest) < length / 4f || MathF.Abs(place.X) is > 7f and < 9f
                                || Vector3.Distance(place, view.Position) > 60f * length) continue;

                            var isPainted = MathF.Abs(place.X) < 8f && MathF.Floor(place.Z / length) % 2f == 0f;
                            var alpha = picture.GetPixel(x, y).Alpha;
                            if (isPainted ? alpha > 250 : alpha < 5) (painted, empty) =
                                (painted + (isPainted ? 1 : 0), empty + (isPainted ? 0 : 1));
                            else Require(false, $"{material} from {view.Pitch}° at {place} is painted with {alpha}");
                        }
                    Require(painted > 100 && empty > 100, $"half of {material} is painted: {painted}, {empty}");
                }

            foreach (var (hatch, line) in new[]
                { (RoadMaterial.WhiteHatch, RoadMaterial.White), (RoadMaterial.YellowHatch, RoadMaterial.Yellow) })
            {
                using var lines = Paint(views[0], line);
                using var hatches = Paint(views[0], hatch);
                var color = lines.GetPixel(200, 150);
                var solid = hatches.Pixels.Where(pixel => pixel.Alpha == 255).ToArray();
                Require(solid.Length > 100 && solid.All(pixel => IsSame(pixel, color))
                    && hatches.Pixels.Contains(SKColors.Empty),
                    "a hatching has the color of the lines around it, and gaps");
                // The line lies on the pavement, whichever comes first in the mesh.
                using var both = Paint(views[1], line, RoadMaterial.Pavement);
                Require(IsSame(both.GetPixel(200, 150), color), "a line is painted over the pavement");
            }

            // Apart from rounding
            static bool IsSame(SKColor a, SKColor b) => Math.Abs(a.Red - b.Red) < 3 && Math.Abs(a.Green - b.Green) < 3
                && Math.Abs(a.Blue - b.Blue) < 3 && a.Alpha == b.Alpha;

            static CameraView3D CreateView(float yaw, float pitch, float distance) => new(
                new Vector3(1f, 0f, 2f), yaw, pitch, distance, CameraProjection.Perspective(35f),
                new Viewport(Vector2.Zero, new Vector2(400f, 300f)), 0.1f, 1000f);
        }

        // Of a strip that is 16 m wide and longer than what is seen, without a window and by the processor.
        private static SKBitmap Paint(CameraView3D view, params RoadMaterial[] materials)
        {
            var mesh = new MeshBuffer();
            foreach (var material in materials)
            {
                var first = mesh.Positions.Count;
                foreach (var (x, z) in new[] { (-8f, -300f), (-8f, 300f), (8f, 300f), (8f, -300f) })
                {
                    mesh.Positions.Add(new Vector3(x, 0f, z));
                    mesh.UVs.Add(new Vector2(x, z));
                }
                mesh.Indices[(int)material] = new[] { 0, 1, 2, 0, 2, 3 }.Select(index => first + index).ToList();
            }

            var size = view.Viewport.Size;
            using var picture = new RoadPicture(new Avalonia.Size(size.X, size.Y));
            picture.AddMesh(mesh, view, materials.ToDictionary(each => (int)each, RoadTexture.Create));
            var image = new SKBitmap(new SKImageInfo((int)size.X, (int)size.Y));
            using var canvas = new SKCanvas(image);
            canvas.Clear(SKColors.Transparent);
            picture.Draw(canvas);

            return image;
        }

        private static float GetArea(Design design)
        {
            var ground = Area.Unite(design.Pavement.ToArray());
            return ground.Triangles.Sum(each =>
            {
                var (a, b, c) = (ground.Positions[each.A], ground.Positions[each.B], ground.Positions[each.C]);
                return ((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) / 2f;
            });
        }

        private static float GetArea(DemoScene scene, RoadMaterial material)
        {
            var positions = scene.Mesh.Positions;
            var indices = scene.Mesh.Indices.GetValueOrDefault((int)material) ?? new List<int>();
            return Enumerable.Range(0, indices.Count / 3).Sum(i => Vector3.Cross(
                positions[indices[i * 3 + 1]] - positions[indices[i * 3]],
                positions[indices[i * 3 + 2]] - positions[indices[i * 3]]).Length() / 2f);
        }

        private static bool IsNear(float value, float expected, float tolerance) =>
            MathF.Abs(value - expected) <= expected * tolerance;

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException($"Verification failed: {message}.");
            _count++;
        }
    }
}
