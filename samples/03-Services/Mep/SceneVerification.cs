using System;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniEngine.Utilities.Json;

namespace BlackThunder.UniEngine.Samples.Mep
{
    internal static class SceneVerification
    {
        private static int _count;


        public static void Run()
        {
            _count = 0;
            VerifyPoints();
            VerifyFront();
            VerifyLimits();
            VerifySaving();
            VerifyRemoval();
            Console.WriteLine($"MEP sample verification passed ({_count} checks).");
        }

        // A ring hangs on the bar at the bottom, another one on the bar at the top, where a point is added.
        private static void VerifyPoints()
        {
            using var scene = new DemoScene();
            var wall = scene.Wall;
            var (top, bottom) = (wall.Sides[1], wall.Sides[3]);
            scene.AddRing(scene.Frame.GetRail(top.Edges[0]), 0.75f);
            var (bottomRing, topRing) = (scene.Rings[0], scene.Rings[1]);
            var (bottomStart, topStart) = (GetPlace(bottomRing), GetPlace(topRing));
            var parts = new[] { 0, 2, 3 }
                .SelectMany(i => scene.Frame.GetRail(wall.Sides[i].Edges[0]).Faces).ToArray();
            Require(CountFaces(scene.Frame.Element) == 24, "each bar has three sides of two Faces");

            Require(scene.TryAddPoint(top.Edges[0], 0.3f), "a point fits on the top of the window");
            Require(top.Edges.Count == 2 && wall.Element.Polys[0].Segments.Count == 4, "the top is still one Segment");
            Require(CountFaces(scene.Frame.Element) == 30, "one bar became two");
            Require((scene.WallReports, scene.FrameReports) == (1, 1), "the wall and the frame report once");
            Require(scene.MovedRings == 0, "no ring had to move");
            Require(IsNear(GetPlace(topRing), topStart), "the ring on the split bar keeps its place");
            Require(parts.All(part => !part.IsDisposed), "the other bars are the same objects");

            var point = wall.GetOutline().Single(wall.IsAddedPoint);
            var offset = new Vector3(0.1f, 0.3f, 0f);
            Require(scene.Move(new[] { point }, offset) == offset, "there is room to move the point");
            Require((scene.WallReports, scene.FrameReports, scene.MovedRings) == (1, 1, 1), "one ring had to follow");
            Require(IsNear(GetPlace(bottomRing), bottomStart), "the ring at the bottom stays");

            scene.Move(new[] { point }, -offset);
            Require(scene.TryRemovePoint(point), "the point can be removed again");
            Require(top.Edges.Count == 1 && CountFaces(scene.Frame.Element) == 24, "two bars became one");
            Require(IsNear(GetPlace(topRing), topStart), "the ring is back at its place");

            scene.Move(wall.GetOutline(), Vector3.UnitX * 0.2f);
            Require((scene.WallReports, scene.FrameReports, scene.MovedRings) == (1, 1, 2), "everything follows once");
            Require(IsNear(GetPlace(bottomRing), bottomStart + Vector3.UnitX * 0.2f), "the ring went with the window");
            Require(!wall.IsAddedPoint(bottom.From), "a corner of the window has to stay");
        }

        // The Faces that fill the wall cannot follow every point, and are laid out again when they would turn over.
        private static void VerifyFront()
        {
            using var scene = new DemoScene();
            var wall = scene.Wall;
            scene.TryAddPoint(wall.Sides[1].Edges[0], 0.5f);
            var point = wall.GetOutline().Single(wall.IsAddedPoint);
            var area = GetFrontArea(wall);

            foreach (var (x, y) in new[] { (-0.9f, 0.4f), (1.8f, 0f), (-0.9f, -1.5f) })
            {
                var offset = new Vector3(x, y, 0f);
                Require(scene.Move(new[] { point }, offset) == offset, "there is room for the point");
                Require(MathF.Abs(GetFrontArea(wall) - area) < 1e-4f, "the front is covered once");
                Require(wall.Sides[1].Vertices.Contains(point) && scene.Rings.Count == 1, "the lines stay the same");
            }

            Require(scene.TryRemovePoint(point), "a point that was moved far can be removed as well");
            Require(MathF.Abs(GetFrontArea(wall) - area) < 1e-4f, "and the front is covered once again");
        }

        private static void VerifyLimits()
        {
            using var scene = new DemoScene();
            var corner = scene.Wall.Sides[0].From;
            var start = corner.Position;
            Require(scene.Move(scene.Wall.GetOutline(), Vector3.UnitX * -9f).X > -start.X, "the window stays inside");

            start = corner.Position;
            var edges = scene.Wall.Element.Polys[0].Edges.ToHashSet();
            Require(scene.Move(new[] { corner }, new Vector3(2.75f, 0.7f, 0f)) == Vector3.Zero, "sides cannot cross");
            Require(scene.Move(new[] { corner }, new Vector3(2.85f, 1.7f, 0f)) == Vector3.Zero, "nor turn it over");
            Require(corner.Position == start && !corner.IsDisposed, "an edit without room is taken back");
            Require(edges.SetEquals(scene.Wall.Element.Polys[0].Edges), "and the Edges are the ones from before");

            Require(!scene.TryAddPoint(scene.Wall.Sides[0].Edges[0], 0.01f), "a point near a corner is refused");
            Require(scene.Wall.GetOutline().Length == 4 && scene.Rings.Count == 1, "everything is back");
        }

        private static void VerifySaving()
        {
            using var scene = new DemoScene();
            scene.TryAddPoint(scene.Wall.Sides[2].Edges[0], 0.5f);
            scene.Move(new[] { GetPoint() }, Vector3.UnitX * 0.3f);
            scene.AddRing(scene.Frame.GetRail(scene.Wall.Sides[2].Edges[1]), 0.2f);
            var mesh = scene.Mesh;

            var options = new JsonSerializerOptions().AddUniEngineConverters();
            var text = JsonSerializer.Serialize(scene.Save(), options);
            Require(JsonSerializer.Serialize(JsonSerializer.Deserialize<SceneData>(text, options), options) == text,
                "the scene passes through JSON");

            scene.FinishEditing();
            Require(!scene.IsEditing && scene.Wall == null && scene.Rings.Count == 0, "no layer is left");
            Require(scene.Mesh == mesh, "the mesh stays");

            scene.ResumeEditing();
            Require(scene.Rings.Count == 2 && scene.Mesh.Positions.Count == mesh.Positions.Count
                && scene.Mesh.Positions.Zip(mesh.Positions).All(pair => IsNear(pair.First, pair.Second)),
                "the same mesh comes back");
            Require(scene.Mesh.Indices.All(pair => pair.Value.SequenceEqual(mesh.Indices[pair.Key])), "in order");

            scene.Move(scene.Wall.GetOutline(), Vector3.UnitY * 0.1f);
            Require((scene.FrameReports, scene.MovedRings) == (1, 2), "the layers are connected again");
            Require(scene.TryRemovePoint(GetPoint()), "so is the point");

            Vertex GetPoint() => scene.Wall.GetOutline().Single(scene.Wall.IsAddedPoint);
        }

        private static void VerifyRemoval()
        {
            using var scene = new DemoScene();
            var (wall, frame, ring) = (scene.Wall, scene.Frame, scene.Rings[0]);
            foreach (var face in wall.Sides[0].Edges[0].Faces) face.Dispose();

            Require(wall.Sides[0].IsDisposed, "a Segment goes with its last Edge");
            Require(frame.Element.IsDisposed && ring.Element.IsDisposed, "both layers go with the window");
            Require(!wall.Element.IsDisposed && scene.Rings.Count == 0, "the wall stays");
        }

        private static int CountFaces(Element element) => element.Polys.Sum(poly => poly.Faces.Count);

        private static float GetFrontArea(Wall wall) => wall.Element.Polys.SelectMany(poly => poly.Faces)
            .Where(face => face.Vertices.All(vertex => vertex.Position.Z == 0f))
            .Sum(face => Vector3.Cross(
                face.Vertices[1].Position - face.Vertices[0].Position,
                face.Vertices[2].Position - face.Vertices[0].Position).Length() / 2f);

        private static Vector3 GetPlace(Ring ring) => ring.Element.Polys[0].Vertices[0].Position;

        private static bool IsNear(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 1e-4f;

        private static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException($"Verification failed: {description}");
            _count++;
        }
    }
}
