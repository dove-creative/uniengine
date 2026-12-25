using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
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
            VerifyTools();
            VerifyLanes();
            VerifyTexts();
            VerifyDrag();
            VerifyStation();
            VerifyTextures();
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
                Require(GetArea(scene, material) > 1f, $"a hatching lies between the Avenues ({name})");
                Require(scene.Avenues.Skip(1).All(branch => branch.Lanes.All(lane =>
                    lane.Previous.Concat(lane.Next).Any(other => other.Avenue == scene.Road))),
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

            // The last one would lie too near to the road before it, and the point is not put.
            Require(Click(scene, -40f, 0f) && Click(scene, -10f, 0f) && Click(scene, 18f, 20f)
                && !Click(scene, -10f, 10f), $"a road does not turn back to the one before it ({name})");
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
            scene.Tool = DraftTool.Move;
            Drag(scene, first, new Vector2(-38f, -20f));
            scene.EndTurn();
            Require(first.Position == new Vector2(-38f, -20f) && !scene.Junctions.Any(),
                $"roads in one line need no Junction ({name})");
            CheckGround(scene, name);
            Drag(scene, first, new Vector2(10f, 30f));
            Require(first.Position == new Vector2(-38f, -20f),
                $"no point goes where two roads lie too near to each other ({name})");
            scene.EndTurn();
            Require(scene.Undo() && first.Position == new Vector2(-40f, 0f) && scene.Junctions.Count() == 1,
                $"a road bends again when its way is undone ({name})");

            // From another place to the start of the first road, and then a third road to the bend.
            scene.Tool = DraftTool.Create;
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

            scene.Tool = DraftTool.Erase;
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
            Require(sketch.MoveSpine(1.6f) == 1.5f, "the Spine moves in steps");
            Check("the lanes stay where they are", 1f, -6.5f, -3.5f, -3.5f, -1.5f, 0f, 4f, 4f, 9f);
            Require(sketch.MoveSpine(-100f) == -6.5f && sketch.MoveSpine(-1f) == 0f, "the Spine stays on the lanes");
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

        // Each tool only does what it is for.
        private static void VerifyTools()
        {
            using var scene = new DraftScene();
            Require(scene.Tool == DraftTool.Create && !scene.CanTurn, "a draft begins with the tool that draws");
            Require(Click(scene, -40f, 0f) && Click(scene, 40f, 0f) && scene.IsDrawing, "the first tool draws");

            scene.Tool = DraftTool.Move;
            Require(!scene.IsDrawing && scene.CanTurn, "another tool ends the drawing, and points can be moved");
            Require(!Click(scene, 0f, 20f) && !Click(scene, 0f, 0f) && scene.Avenues.Count == 1 && scene.Erased == null,
                "a click does nothing while points are moved");

            var text = scene.Text;
            scene.Tool = DraftTool.Extend;
            Require(scene.IsPicking && !Click(scene, 0f, 20f) && !Click(scene, 60f, 0f) && scene.Text == text,
                "no road branches off before a lane is picked");
            scene.Tool = DraftTool.None;
            Require(!scene.CanTurn && !scene.CanDraw && !Click(scene, 0f, 20f) && !Click(scene, 0f, 0f)
                && scene.Text == text, "nothing happens without a tool");

            // A point that has no road yet goes with its tool.
            scene.Tool = DraftTool.Create;
            Require(Click(scene, 0f, 20f) && scene.Nodes.Count == 3, "the first point is put");
            scene.Tool = DraftTool.None;
            Require(scene.Nodes.Count == 2 && scene.Text == text && !scene.IsDrawing, "it is taken back with the tool");

            scene.Tool = DraftTool.Create;
            Require(Click(scene, 0f, 30f) && Click(scene, 0f, 0f) && scene.Avenues.Count == 3
                && scene.Junctions.Single().Ends.Count == 3 && scene.Erased == null, "a road comes to the first one");
            var (left, right, side) = (scene.Avenues[0], scene.Avenues[2], scene.Avenues[1]);
            if (GetMiddle(side).X != 0f) (right, side) = (side, right);

            scene.Tool = DraftTool.Erase;
            Require(!scene.CanTurn && !Click(scene, 20f, 20f) && scene.Avenues.Count == 3,
                "nothing is erased where no road is");
            scene.Point(new Vector2(1f, 20f), null);
            Require(scene.Erased == side, "the road under the pointer would be erased");
            scene.Point(new Vector2(-2f, 0.5f), null);
            Require(scene.Erased == scene.Junctions.Single(), "a Junction is there apart from its roads");

            // Only the Junction goes, and all roads stay as they are.
            var lanes = FindLanes();
            Require(Click(scene, -2f, 0.5f) && !scene.Junctions.Any() && scene.Nodes.Count == 6
                && FindLanes().SequenceEqual(lanes), "a Junction is erased, and its roads end before it");
            Require(!Click(scene, 0f, 0f), "nothing is left of an erased Junction");
            Require(scene.Undo() && scene.Junctions.Single().Ends.Count == 3 && scene.Nodes.Count == 4,
                "an erased Junction comes back");
            Require(Click(scene, 1f, 20f) && !scene.Avenues.Contains(side)
                && scene.Avenues.Count == 2 && !scene.Junctions.Any()
                && scene.Erased == null, "one road is erased, and the others go right on again");
            Require(!Click(scene, 1f, 20f), "an erased road is not there any more");
            Require(Click(scene, -20f, 1f) && !scene.Avenues.Contains(left) && scene.Avenues.Single() == right
                && scene.Nodes.Count == 2, "any road can be erased, not only the last one");
            CheckGround(scene, "tools");
            Require(scene.Undo() && scene.Avenues.SequenceEqual(new[] { left, right }) && scene.Undo()
                && scene.Avenues.Contains(side) && scene.Junctions.Single().Ends.Count == 3 && scene.Erased == null,
                "the same roads come back");

            (Vector2, Vector2)[] FindLanes() => scene.Avenues.SelectMany(avenue => avenue.Lanes)
                .Select(lane => (Round(lane.Start.Position), Round(lane.End.Position))).ToArray();
            static Vector2 Round(Vector2 place) => new(MathF.Round(place.X, 3) + 0f, MathF.Round(place.Y, 3) + 0f);
            static Vector2 GetMiddle(Avenue avenue) => avenue.Spine.GetPosition((avenue.Spine.Length / 2f, 0f));
        }

        // Lanes are picked with one click after another, and the next one draws a road that branches off them.
        private static void VerifyLanes()
        {
            using var scene = new DraftScene();
            scene.Take(DraftScene.Templates[1]);
            Click(scene, -50f, 0f);
            Click(scene, 50f, 0f);
            scene.Stop();
            scene.Point(new Vector2(0f, -4.5f), null);
            Require(scene.PointedLane == null && scene.End == Vector2.Zero, "a new road starts on the Spine");
            var road = scene.Avenues.Single();
            var text = scene.Text;
            scene.Tool = DraftTool.Extend;
            Require(scene.FreeLanes.Count == 8, "every lane ends or starts at an end of the road");

            // What a place on the road means
            foreach (var (y, lane) in new[] { (-4.5f, 3), (-6.8f, 3), (-0.1f, 2), (0.1f, 1), (3.1f, 0) })
            {
                scene.Point(new Vector2(0f, y), null);
                Require(scene.PointedLane is { Avenue: var avenue, Along: 50f } pointed && avenue == road
                    && pointed.Lanes.Single() == road.Lanes[lane], $"a lane is pointed at {y} m beside the Spine");
            }
            scene.Point(new Vector2(0f, 7.2f), null);
            Require(scene.PointedLane == null, "no lane is meant beside the road");

            // Picking
            Require(Click(scene, 0f, -4.5f) && Is(3), "a lane is picked");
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
            Require(!Click(scene, 20f, -30f) && scene.Picked != null
                && scene.Text.EndsWith("-- 안 됨: r1의 30 m에서 차선 1개로 (20, -30)"), "an inner lane cannot leave");
            scene.Stop();
            Click(scene, -20f, -4.5f);
            scene.Point(new Vector2(20f, -30f), null);
            Require(scene.CanDraw && scene.Start == new Vector2(-20f, -4.5f) && scene.Sides == (-2.5f, 2.5f),
                "the next road is as wide as the lane");
            Require(scene.Click() && scene.Avenues.Count == 3 && scene.Junctions.Single().Branches.Count == 1
                && scene.Template.Lanes.Count == 4, "a road branches off the lane");
            Require(Click(scene, 40f, -30f) && scene.Avenues[^1].Lanes.Count == 1, "it goes on with the same lane");
            scene.Stop();
            Require(scene.Marks.Single() == new Vector2(-20f, -4.5f), "the place where it branches off is marked");
            Require(scene.Mesh.Normals.All(normal => normal.Y > 0.99f), "a branch is seen from above");

            // Another road comes to the point and not beside it.
            scene.Point(new Vector2(-20f, -3f), null);
            Require(scene.PointedLane == null && scene.End == new Vector2(-20f, 0f), "a Junction is at its point");

            // Moving
            scene.Tool = DraftTool.Move;
            Drag(scene, scene.Nodes.Single(node => node.Position == new Vector2(-50f, 0f)), new Vector2(-50f, 12f));
            scene.EndTurn();
            Require(scene.Marks.Single() != new Vector2(-20f, -4.5f) && scene.Junctions.Count() == 2
                && scene.Undo() && scene.Marks.Single() == new Vector2(-20f, -4.5f), "the branch moves with its road");

            // Erasing
            scene.Tool = DraftTool.Erase;
            Require(Click(scene, -19f, -2f) && !scene.Junctions.Any(junction => junction.Branches.Count > 0)
                && scene.Avenues.Count == 4 && scene.Marks.Count == 0 && scene.Undo(), "the branch comes off");
            Require(Click(scene, -40f, 2f) && scene.Avenues.Count == 3 && scene.Marks.Count == 0
                && scene.Undo() && scene.Marks.Count == 1, "the road goes, and the branch stays");
            Require(Click(scene, 5f, -20f) && scene.Avenues.Count == 3 && scene.Marks.Count == 0,
                "the branch goes, and the point beside the road with it");
            Require(scene.Undo() && scene.Undo() && scene.Undo() && scene.Avenues.Single() == road,
                "a branch is undone at once");

            // A road parts at its end. The second branch begins where the first one has left some lanes free.
            scene.Tool = DraftTool.Extend;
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
            scene.Tool = DraftTool.Move;
            Drag(scene, end, new Vector2(25f, -26f), new Vector2(1f, -25f), new Vector2(26f, -30f));
            scene.EndTurn();
            Drag(scene, end, new Vector2(30f, -30f), new Vector2(26f, -30f));
            scene.EndTurn();
            scene.Tool = DraftTool.Erase;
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
            scene.Tool = DraftTool.Move;
            var (middle, text) = (scene.Nodes[1], scene.Text);
            var ground = GetArea(scene, RoadMaterial.Pavement);

            // Beside its middle, so that it does not jump to the pointer.
            scene.Press(middle, new Vector2(0.52f, 0.31f));
            scene.Turn(middle, new Vector2(0.52f, 15.33f));
            Require(middle.Position == new Vector2(0f, 15f) && scene.Junctions.Count() == 1 && scene.Text == text,
                "the roads follow before there is a text");

            // Back to the beginning in every way in which a drag can end early.
            foreach (var stop in new Action[]
                {
                    scene.CancelTurn, scene.Stop, () => scene.Tool = DraftTool.Create,
                    () => scene.Tool = DraftTool.None,
                })
            {
                scene.Tool = DraftTool.Move;
                if (scene.Manipulator.Mover.State == ManipulatorState.Idle) Drag(scene, middle, new Vector2(5f, 12f));
                stop();
                Require(IsAsBefore() && !scene.Junctions.Any()
                    && IsNear(GetArea(scene, RoadMaterial.Pavement), ground, 0.00001f),
                    "a canceled drag leaves nothing");
                scene.Turn(middle, new Vector2(5f, 12f));
                Require(IsAsBefore(), "a canceled drag does not go on");
            }

            // An Undo in the middle of a drag takes back the text before it, and not the way of the point.
            scene.Tool = DraftTool.Move;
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

        // Each road is as wide as its kind, and every vehicle that comes to a bend goes on.
        private static void CheckGround(DraftScene scene, string name)
        {
            var width = scene.Sides.Right - scene.Sides.Left;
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

        private static void VerifyTextures()
        {
            var dashes = RoadTexture.Create(RoadMaterial.WhiteDashed);
            var painted = Enumerable.Range(0, 600).Select(i => dashes.Sample(new Vector2(0.1f, i * 0.1f)).W).ToArray();
            Require(MathF.Abs(painted.Average() - 0.5f) < 0.01f, "half of a dashed line is painted");
            Require(painted[15] == 1f && painted[45] == 0f && painted[75] == 1f, "a dash comes every 6 m");

            var guide = RoadTexture.Create(RoadMaterial.WhiteGuide);
            Require(
                guide.Sample(new Vector2(0.1f, 0.5f)).W == 1f && guide.Sample(new Vector2(0.1f, 1.5f)).W == 0f
                    && guide.Sample(new Vector2(0.1f, 2.5f)).W == 1f, "a dash of a guide comes every 2 m");
            Require(
                GetColor(RoadMaterial.WhiteHatch) == GetColor(RoadMaterial.White)
                    && GetColor(RoadMaterial.YellowHatch) == GetColor(RoadMaterial.Yellow),
                "a hatching has the color of the lines around it");

            static Vector3 GetColor(RoadMaterial material)
            {
                var color = RoadTexture.Create(material).Sample(new Vector2(0f, 0.1f));
                return new Vector3(color.X, color.Y, color.Z);
            }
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
