using System;
using System.Numerics;
using BlackThunder.UniEngine.CameraSystem;

namespace BlackThunder.UniEngine.Samples.CameraSystem
{
    internal static class SceneVerification
    {
        private static int _checks;


        public static void Run()
        {
            _checks = 0;
            VerifyDrag();
            VerifyZoom();
            VerifyKeys();
            VerifyWorld();
            VerifyMinimap();
            VerifyLifetime();
            Console.WriteLine($"CameraSystem scene verification passed ({_checks} checks).");
        }

        private static void VerifyDrag()
        {
            using var scene = new CameraDemoScene();
            var start = new Vector2(450f, 300f);
            var held = PointAt(scene, start);
            scene.BeginDrag(start);
            scene.Drag(new Vector2(500f, 260f));
            Require(Near(PointAt(scene, new Vector2(500f, 260f)), held), "the held point follows the pointer");
            Require(Near(scene.Anchor.Value, held), "the anchor shows the held point");

            scene.Drag(new Vector2(3000f, 260f));
            Require(Near(LowerLeft(scene).X, scene.World.Min.X), "a long drag stops at the edge of the world");
            scene.Drag(new Vector2(480f, 310f));
            Require(Near(PointAt(scene, new Vector2(480f, 310f)), held), "the held point meets the returning pointer");

            scene.EndDrag();
            var view = scene.Map.View;
            scene.Drag(start);
            Require(scene.Map.View.Equals(view) && scene.Anchor.HasValue, "nothing follows after the drag");
            scene.Advance(1f);
            Require(scene.Anchor == null, "the anchor disappears after a moment");
        }

        private static void VerifyZoom()
        {
            using var scene = new CameraDemoScene();
            var pointer = new Vector2(600f, 400f);
            var point = PointAt(scene, pointer);
            scene.Zoom(3f, pointer);
            Require(scene.Map.View.Height < 60f && Near(PointAt(scene, pointer), point),
                "zooming keeps the point under the pointer");

            scene.Zoom(50f, pointer);
            var closest = scene.Map.View;
            scene.Zoom(50f, pointer);
            Require(closest.Height == scene.Map.MinVisibleHeight && scene.Map.View.Equals(closest),
                "the view does not drift at the closest zoom");

            scene.SetMinHeight(30f);
            Require(scene.Map.View.Height == 30f && Near(scene.Map.View.Center, closest.Center),
                "a new limit applies at once around the center");
            scene.SetMaxHeight(20f);
            Require(scene.Map.MinVisibleHeight == 20f && scene.Map.MaxVisibleHeight == 20f,
                "the limits push each other");
        }

        private static void VerifyKeys()
        {
            using var scene = new CameraDemoScene();
            scene.Direction = Vector2.UnitX;
            var near = Move();
            scene.Map.SetView(new CameraView2D(Vector2.Zero, 30f, scene.Map.View.Viewport));
            Require(near > 0f && Near(Move() * 2f, near), "half the visible length moves half as fast");

            scene.Direction = Vector2.Zero;
            Require(Move() == 0f, "released keys stop the map");

            float Move()
            {
                var before = scene.Map.View.Center.X;
                scene.Advance(0.1f);
                return scene.Map.View.Center.X - before;
            }
        }

        private static void VerifyWorld()
        {
            using var scene = new CameraDemoScene();
            scene.Map.SetView(new CameraView2D(new Vector2(100f), 30f, scene.Map.View.Viewport));
            var view = scene.Map.View;
            scene.SetWorldLength(80f);
            Require(scene.Map.View.Equals(view), "a smaller world waits for the next frame");
            scene.Advance(0.016f);
            Require(Near(UpperRight(scene), scene.World.Max), "the map follows the world without being controlled");

            // 60 units high is 90 wide: too wide for the world, but not too high.
            scene.Map.SetView(new CameraView2D(new Vector2(100f), 60f, scene.Map.View.Viewport));
            Require(Near(scene.Map.View.Center, new Vector2(0f, 10f)), "an axis that does not fit stays in the middle");

            scene.SetBoundsEnabled(false);
            scene.Map.SetView(new CameraView2D(new Vector2(500f), 60f, scene.Map.View.Viewport));
            Require(scene.Map.View.Center == new Vector2(500f), "without bounds the map goes anywhere");
            scene.SetBoundsEnabled(true);
            scene.Advance(0.016f);
            Require(Near(scene.Map.View.Center, new Vector2(0f, 10f)), "restored bounds bring the map back");

            scene.ShowWorld();
            Require(scene.Map.VisibleSize.X >= 80f && scene.Map.VisibleSize.Y >= 80f, "the overview shows the world");
        }

        private static void VerifyMinimap()
        {
            using var scene = new CameraDemoScene();
            var minimap = scene.Minimap.View;
            var middle = minimap.Viewport.Center;
            Require(scene.IsOnMinimap(middle) && !scene.IsOnMinimap(new Vector2(450f, 300f)),
                "the minimap has its area");
            Require(ReferenceEquals(scene.Map.Space, scene.Minimap.Space), "both cameras share one space");

            // 45 pixels are a quarter of the minimap, which shows 120 units.
            scene.LookAtMinimap(middle + new Vector2(0f, 45f));
            Require(Near(scene.Map.View.Center, new Vector2(0f, 30f)), "the map goes to the place on the minimap");
            scene.LookAtMinimap(new Vector2(-500f, 5000f));
            Require(Near(LowerLeft(scene).X, scene.World.Min.X) && Near(UpperRight(scene).Y, scene.World.Max.Y),
                "a drag past the minimap stops at the corner");
            Require(scene.Minimap.View.Equals(minimap), "the minimap itself stays");

            scene.Resize(new Vector2(600f, 400f));
            Require(scene.Map.View.Height == 60f && Near(scene.Map.VisibleSize.X, 90f)
                && scene.Minimap.View.Viewport.Position.X == 404f, "a new size keeps the visible height");
        }

        private static void VerifyLifetime()
        {
            var scene = new CameraDemoScene();
            scene.Zoom(2f, new Vector2(100f));
            var map = scene.Map;
            var view = map.View;
            scene.Reset();
            Require(Throws(map.Update) && ReferenceEquals(map.View, view), "a released camera keeps its last view");
            Require(scene.Map.View.Height == 60f && scene.Anchor == null, "a reset restores the initial state");

            scene.Dispose();
            Require(Throws(scene.Map.Update), "disposing the scene releases its space");

            static bool Throws(Action action)
            {
                try { action(); }
                catch (ObjectDisposedException) { return true; }

                return false;
            }
        }

        private static Vector2 PointAt(CameraDemoScene scene, Vector2 position) =>
            scene.Map.Project(position).Value.Origin;

        private static Vector2 LowerLeft(CameraDemoScene scene) => scene.Map.View.Center - scene.Map.VisibleSize / 2f;
        private static Vector2 UpperRight(CameraDemoScene scene) => scene.Map.View.Center + scene.Map.VisibleSize / 2f;
        private static bool Near(Vector2 left, Vector2 right) => Vector2.Distance(left, right) < 0.001f;
        private static bool Near(float left, float right) => MathF.Abs(left - right) < 0.001f;

        private static void Require(bool condition, string contract)
        {
            if (!condition) throw new InvalidOperationException("Scenario verification failed: " + contract);
            _checks++;
        }
    }
}
