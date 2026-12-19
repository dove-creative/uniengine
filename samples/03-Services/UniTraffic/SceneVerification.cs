using System;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    internal static class SceneVerification
    {
        private const float LaneWidth = 3f;
        private static int _count;


        public static void Run()
        {
            _count = 0;
            foreach (var shape in Enum.GetValues<BaselineShape>())
                foreach (var edit in Enum.GetValues<RoadEdit>())
                {
                    using var scene = new RoadScene(edit, shape);
                    VerifyRoad(scene);
                    VerifyTurn(scene);
                }
            foreach (var kind in Enum.GetValues<JunctionKind>())
            {
                using var scene = new JunctionScene(kind);
                VerifyJunction(scene);
                VerifyArms(scene);
            }

            VerifyMaterials();
            VerifyTextures();
            Console.WriteLine($"UniTraffic sample verification passed ({_count} checks).");
        }

        // The road is as large as its table. A bend makes one side shorter and the other one longer.
        private static void VerifyRoad(RoadScene scene)
        {
            var (edit, length) = (scene.RoadEdit, scene.Road.Length);
            var isStraight = scene.BaselineShape == BaselineShape.Straight;
            // The stretches of CreateRoad. A transition has half of its cell.
            var (zone, rest) = (length * 0.42f - 6f, length * 0.35f - 3f);
            var pavement = length * 4f + edit switch
            {
                RoadEdit.Cover => 0f,
                RoadEdit.Insert => zone,
                _ => -rest,
            };
            var tolerance = isStraight ? 0.001f : 0.1f;

            Require(
                IsNear(GetArea(scene, RoadMaterial.Pavement), pavement * LaneWidth, tolerance),
                $"the pavement has the area of the table ({scene.RoadEdit}, {scene.BaselineShape})");
            if (edit is RoadEdit.Cover or RoadEdit.Insert)
                Require(
                    IsNear(GetArea(scene, RoadMaterial.Zone), zone * LaneWidth, tolerance),
                    $"the zone has the area of the table ({scene.RoadEdit}, {scene.BaselineShape})");
            Require(
                scene.Mesh.Normals.All(normal => normal.Y > 0.99f), "everything is seen from above");
        }

        private static void VerifyTurn(RoadScene scene)
        {
            var area = GetArea(scene, RoadMaterial.Pavement);
            var elements = scene.Model.Elements.ToArray();
            var still = scene.Nodes[0].Position;

            for (int i = 1; i <= 24; i++)
                scene.Turn(scene.Nodes[1], still + 20f * new Vector2(MathF.Cos(i * 0.5f), MathF.Sin(i * 0.5f)));
            var direction = Vector2.Normalize(scene.Nodes[1].Position - still);

            Require(scene.Nodes[0].Position == still, "the other end stays where it is");
            Require(
                Vector2.Distance(direction, new Vector2(MathF.Cos(12f), MathF.Sin(12f))) < 1e-3f,
                "the baseline runs to where it is dragged");
            Require(
                MathF.Abs(scene.Baseline.Length - scene.Road.Length) < 1e-3f, "the baseline keeps its length");
            Require(scene.Model.Elements.SequenceEqual(elements), "every mesh stays when the baseline turns");
            Require(IsNear(GetArea(scene, RoadMaterial.Pavement), area, 1e-3f), "the road keeps its size");
        }

        // Straight roads with corners of about 3 m each way between the edges of their pavements, where the curve
        // leaves a sixth of the corner to the pavement.
        private static void VerifyJunction(JunctionScene scene)
        {
            var (pavement, links) = scene.Kind switch
            {
                JunctionKind.Wide => (370f, 16),
                JunctionKind.Crossing => (250f, 14),
                JunctionKind.Uneven => (208f, 12),
                JunctionKind.ThreeWay => (223f, 8),
                JunctionKind.Through => (237.5f, 6),
                JunctionKind.Zone => (250f, 13),
                _ => (0f, 20),
            };
            var area = scene.JunctionMesh.Structure.Blueprint.Areas.Single().Element;

            Require(scene.Ways.Count == links && scene.Ways.All(way => way.Path.Length > 1f),
                $"every lane goes on as in the picture ({scene.Kind})");
            if (pavement > 0f)
                Require(
                    IsNear(area.Polys.SelectMany(poly => poly.Faces).Sum(GetArea), pavement, 0.002f),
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
            var elements = scene.Model.Elements.ToArray();
            var pavement = scene.JunctionMesh.Structure.Blueprint.Areas.Single().Element;
            var order = GetOrder();

            foreach (var node in scene.Nodes)
                for (int i = 1; i <= 24; i++)
                {
                    scene.Turn(node, 30f * new Vector2(MathF.Cos(i * 0.5f), MathF.Sin(i * 0.5f)));
                    Require(pavement.Polys.Count > 0, $"the pavement stays while a road turns ({scene.Kind})");
                }

            Require(GetOrder().SequenceEqual(order), "no road passes its neighbor");
            Require(scene.Model.Elements.SequenceEqual(elements), "every mesh stays when a road turns");

            // Counterclockwise from the first one.
            int[] GetOrder()
            {
                var angles = scene.Nodes.Select(node => MathF.Atan2(node.Position.Y, node.Position.X)).ToArray();
                return Enumerable.Range(0, angles.Length)
                    .OrderBy(i => (angles[i] - angles[0] + MathF.Tau) % MathF.Tau).ToArray();
            }
        }

        private static void VerifyMaterials()
        {
            using var covered = new RoadScene(RoadEdit.Cover, BaselineShape.Straight);
            Require(
                covered.Mesh.Indices.Keys.SequenceEqual(
                    Enum.GetValues<RoadMaterial>().Except(new[] { RoadMaterial.WhiteGuide }).Cast<int>()),
                "a road with a zone has every material but the one for guides");

            using var dropped = new RoadScene(RoadEdit.DropInner, BaselineShape.Straight);
            Require(!dropped.Mesh.Indices.ContainsKey((int)RoadMaterial.Zone), "a dropped lane leaves no zone");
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
        }

        private static float GetArea(Face face) => Vector3.Cross(
            face.Vertices[1].Position - face.Vertices[0].Position,
            face.Vertices[2].Position - face.Vertices[0].Position).Length() / 2f;

        private static float GetArea(DemoScene scene, RoadMaterial material)
        {
            var (positions, indices) = (scene.Mesh.Positions, scene.Mesh.Indices[(int)material]);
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
