using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;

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

        // Straight roads with corners of about 3 m each way between the edges of their pavements, where the curve
        // leaves a sixth of the corner to the pavement.
        private static void VerifyJunction(JunctionScene scene)
        {
            var (pavement, lanes) = scene.Kind switch
            {
                JunctionKind.Wide => (370f, 16),
                JunctionKind.Crossing => (250f, 14),
                JunctionKind.Uneven => (208f, 12),
                JunctionKind.ThreeWay => (223f, 8),
                JunctionKind.Through => (237.5f, 6),
                JunctionKind.Gap => (250f, 13),
                _ => (0f, 20),
            };

            Require(scene.Lanes.Count == lanes && scene.Lanes.All(each => each.Lane.Path.Length > 1f),
                $"every lane goes on as in the picture ({scene.Kind})");
            // The junction lies on the ends of the roads a little, which nobody sees in the mesh.
            var roads = scene.Avenues.Sum(avenue => GetArea(scene.Designs.GetDesign(avenue)));
            if (pavement > 0f)
                Require(
                    IsNear(GetArea(scene, RoadMaterial.Pavement) - roads, pavement, 0.002f),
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
