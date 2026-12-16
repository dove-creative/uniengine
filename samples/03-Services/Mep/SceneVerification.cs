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
            VerifyLimits();
            VerifySaving();
            VerifyRemoval();
            Console.WriteLine($"MEP sample verification passed ({_count} checks).");
        }

        // A ring hangs on the bar at the bottom, another one on the bar at the top, where a point is added.
        private static void VerifyPoints()
        {
            using var scene = new DemoScene();
            var window = scene.Wall.Window;
            var (top, bottom) = (window.Edges[1], window.Edges[3]);
            scene.AddRing(scene.Frame.GetRail(top), 0.75f);
            var (bottomRing, topRing) = (scene.Rings[0], scene.Rings[1]);
            var (bottomStart, topStart) = (GetPlace(bottomRing), GetPlace(topRing));
            var parts = window.Edges.Where(edge => edge != top)
                .SelectMany(edge => scene.Frame.GetRail(edge).Polys).ToArray();

            Require(scene.TryAddPoint(top, 0.3f), "a point fits on the top of the window");
            Require(window.Vertices.Count == 5 && scene.Frame.Element.Polys.Count == 15, "one bar became two");
            Require((scene.WallReports, scene.FrameReports) == (1, 1), "the wall and the frame report once");
            Require(scene.MovedRings == 0, "no ring had to move");
            Require(IsNear(GetPlace(topRing), topStart), "the ring on the split bar keeps its place");
            Require(parts.All(part => !part.IsDisposed), "the other bars are the same objects");

            var point = window.Vertices.Single(Wall.IsAddedPoint);
            var offset = new Vector3(0.1f, 0.3f, 0f);
            Require(scene.Move(point, offset) == offset, "there is room to move the point");
            Require((scene.WallReports, scene.FrameReports, scene.MovedRings) == (1, 1, 1), "one ring had to follow");
            Require(IsNear(GetPlace(bottomRing), bottomStart), "the ring at the bottom stays");

            scene.Move(point, -offset);
            Require(scene.TryRemovePoint(point), "the point can be removed again");
            Require(window.Vertices.Count == 4 && scene.Frame.Element.Polys.Count == 12, "two bars became one");
            Require(IsNear(GetPlace(topRing), topStart), "the ring is back at its place");

            scene.Move(window, Vector3.UnitX * 0.2f);
            Require((scene.WallReports, scene.FrameReports, scene.MovedRings) == (1, 1, 2), "everything follows once");
            Require(IsNear(GetPlace(bottomRing), bottomStart + Vector3.UnitX * 0.2f), "the ring went with the window");
            Require(!Wall.IsAddedPoint(window.Vertices[0]), "a corner of the window has to stay");
        }

        private static void VerifyLimits()
        {
            using var scene = new DemoScene();
            var window = scene.Wall.Window;
            var start = window.Vertices[0].Position;
            Require(scene.Move(window, Vector3.UnitX * -9f).X > -start.X, "the window stays inside the wall");

            var corner = window.Vertices[0].Position;
            Require(scene.Move(window.Vertices[0], new Vector3(2.75f, 0.7f, 0f)) == Vector3.Zero, "sides cannot cross");
            Require(scene.Move(window.Vertices[0], new Vector3(2.85f, 1.7f, 0f)) == Vector3.Zero, "nor turn it over");
            Require(window.Vertices[0].Position == corner, "an edit without room is taken back");

            var count = window.Vertices.Count;
            Require(!scene.TryAddPoint(window.Edges[0], 0.01f), "a point too close to a corner is refused");
            Require(scene.Wall.Window.Vertices.Count == count && scene.Rings.Count == 1, "everything is back");
        }

        private static void VerifySaving()
        {
            using var scene = new DemoScene();
            scene.TryAddPoint(scene.Wall.Window.Edges[2], 0.5f);
            scene.Move(scene.Wall.Window.Vertices.Single(Wall.IsAddedPoint), Vector3.UnitX * 0.3f);
            scene.AddRing(scene.Frame.Element.Edges[9], 0.2f);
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

            scene.Move(scene.Wall.Window, Vector3.UnitY * 0.1f);
            Require((scene.FrameReports, scene.MovedRings) == (1, 2), "the layers are connected again");
            Require(scene.TryRemovePoint(scene.Wall.Window.Vertices.Single(Wall.IsAddedPoint)), "so is the point");
        }

        private static void VerifyRemoval()
        {
            using var scene = new DemoScene();
            var (wall, frame, ring) = (scene.Wall, scene.Frame, scene.Rings[0]);

            scene.TryAddPoint(wall.Window.Edges[1], 0.5f);
            var point = wall.Window.Vertices.Single(Wall.IsAddedPoint);
            var seam = frame.Element.Edges.First(edge => MathF.Abs(edge.From.Position.X - point.Position.X) < 1e-4f
                && MathF.Abs(edge.To.Position.X - point.Position.X) < 1e-4f);
            scene.AddRing(seam, 0.5f);
            Require(scene.TryRemovePoint(point) && scene.Rings.Single() == ring, "a ring goes with its Edge");

            wall.Window.Dispose();
            Require(frame.Element.IsDisposed && ring.Element.IsDisposed, "both layers go with the window");
            Require(!wall.Element.IsDisposed && scene.Rings.Count == 0, "the wall stays");
        }

        private static Vector3 GetPlace(Ring ring) => ring.Element.Vertices[0].Position;

        private static bool IsNear(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 1e-4f;

        private static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException($"Verification failed: {description}");
            _count++;
        }
    }
}
