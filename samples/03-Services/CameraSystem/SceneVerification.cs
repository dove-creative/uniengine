using System;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.CameraSystem;

namespace BlackThunder.UniEngine.Samples.CameraSystem
{
    internal static class SceneVerification
    {
        // Internal
        private static int _checks;
        private static readonly (bool IsFree, bool IsOrthographic)[] _modes =
            { (false, false), (false, true), (true, false), (true, true) };

        // The roof of the tower next to the center, which is high enough to be hidden by nothing.
        private static readonly Vector3 _roof = CityMap.Lots
            .Where(lot => lot.Kind == LotKind.Tower)
            .OrderBy(lot => lot.Center.Length())
            .Select(lot => lot.Center3D + new Vector3(0f, lot.Height / 2f, 0f))
            .First();


        // Content --------------------
        public static void Run()
        {
            _checks = 0;

            VerifyDrag();
            VerifyZoom();
            VerifyKeys();
            VerifyWorld();
            VerifyMinimap();
            VerifyLifetime();
            VerifyCityView();
            VerifyCityDrag();
            VerifyCityZoom();
            VerifyCityRotation();
            VerifyCityKeys();
            VerifyCityModes();
            VerifyCityWorld();
            VerifyCityLifetime();
            Console.WriteLine($"CameraSystem scene verification passed ({_checks} checks).");
        }

        // Map
        private static void VerifyDrag()
        {
            using var scene = new MapDemoScene();
            var start = new Vector2(450f, 300f);
            var held = PointAt(scene, start);
            scene.Press(start, false);
            scene.MovePointer(new Vector2(500f, 260f));
            Require(Near(PointAt(scene, new Vector2(500f, 260f)), held), "the held point follows the pointer");
            Require(Near(scene.Anchor.Value, held), "the anchor shows the held point");

            scene.MovePointer(new Vector2(3000f, 260f));
            Require(Near(LowerLeft(scene).X, scene.World.Min.X), "a long drag stops at the edge of the world");
            scene.MovePointer(new Vector2(480f, 310f));
            Require(Near(PointAt(scene, new Vector2(480f, 310f)), held), "the held point meets the returning pointer");

            scene.Release();
            var view = scene.Map.View;
            scene.MovePointer(start);
            Require(scene.Map.View.Equals(view) && scene.Anchor.HasValue, "nothing follows after the drag");
            scene.Advance(1f);
            Require(scene.Anchor == null, "the anchor disappears after a moment");
        }

        private static void VerifyZoom()
        {
            using var scene = new MapDemoScene();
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
            using var scene = new MapDemoScene();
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
            using var scene = new MapDemoScene();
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
            using var scene = new MapDemoScene();
            var minimap = scene.Minimap.View;
            var middle = minimap.Viewport.Center;
            scene.Zoom(2f, middle);
            Require(scene.Map.View.Height == 60f && scene.Anchor == null, "the wheel does nothing on the minimap");
            Require(ReferenceEquals(scene.Map.Space, scene.Minimap.Space), "both cameras share one space");

            // 45 pixels are a quarter of the minimap, which shows 120 units.
            scene.Press(middle + new Vector2(0f, 45f), false);
            Require(Near(scene.Map.View.Center, new Vector2(0f, 30f)) && !scene.IsDragging,
                "the map goes to the place on the minimap");
            scene.MovePointer(new Vector2(-500f, 5000f));
            Require(Near(LowerLeft(scene).X, scene.World.Min.X) && Near(UpperRight(scene).Y, scene.World.Max.Y),
                "a drag past the minimap stops at the corner");
            Require(scene.Minimap.View.Equals(minimap), "the minimap itself stays");
            scene.Release();
            var view = scene.Map.View;
            scene.MovePointer(middle);
            Require(scene.Map.View.Equals(view), "the released minimap no longer moves the map");

            scene.Resize(new Vector2(600f, 400f));
            Require(scene.Map.View.Height == 60f && Near(scene.Map.VisibleSize.X, 90f)
                && scene.Minimap.View.Viewport.Position.X == 404f, "a new size keeps the visible height");
        }

        private static void VerifyLifetime()
        {
            var scene = new MapDemoScene();
            scene.Zoom(2f, new Vector2(100f));
            var map = scene.Map;
            var view = map.View;
            scene.Reset();
            Require(Throws(map.Update) && ReferenceEquals(map.View, view), "a released camera keeps its last view");
            Require(scene.Map.View.Height == 60f && scene.Anchor == null, "a reset restores the initial state");

            scene.Dispose();
            Require(Throws(scene.Map.Update), "disposing the scene releases its space");
        }

        // City
        private static void VerifyCityView()
        {
            using var scene = new CityDemoScene();
            foreach (var isOrthographic in new[] { false, true })
            {
                scene.SetOrthographic(isOrthographic);
                for (int i = 0; i < 3; i++)
                {
                    var position = new Vector2(450f, 300f) + new Vector2(210f, -140f) * i;
                    var ray = scene.View.Project(position).Value;
                    Require(Near(scene.ToScreen(ray.Origin + ray.Direction * 60f).Value, position, 0.05f),
                        "a point on the ray of a position appears at that position");
                }
            }

            scene.SetOrthographic(false);
            Require(scene.ToScreen(scene.View.Position - scene.View.Direction) == null,
                "nothing behind the camera appears");
        }

        private static void VerifyCityDrag()
        {
            foreach (var (isFree, isOrthographic) in _modes)
            {
                using var scene = CreateCity(isFree, isOrthographic);
                var start = scene.ToScreen(_roof).Value;
                scene.Press(start, false);
                Require(Near(scene.Anchor.Value, _roof, 0.01f), "a drag holds the roof under the pointer");

                var target = start - new Vector2(80f, 30f);
                scene.MovePointer(target);
                Require(Near(scene.ToScreen(_roof).Value, target, 0.05f), "the held roof follows the pointer");
                Require(isFree || scene.View.Center.Y == 0f, "flying stays over the ground");

                scene.Release();
                scene.Advance(1f);
                Require(scene.Anchor == null, "the anchor of the city disappears after a moment");
            }
        }

        private static void VerifyCityZoom()
        {
            foreach (var (isFree, isOrthographic) in _modes)
            {
                using var scene = CreateCity(isFree, isOrthographic);
                var pointer = scene.ToScreen(_roof).Value;
                var height = scene.VisibleSize.Y;
                scene.Zoom(3f, pointer);
                Require(scene.VisibleSize.Y < height && Near(scene.ToScreen(_roof).Value, pointer, 0.05f),
                    "zooming keeps the roof under the pointer");

                // A perspective view shows less of the roof than of the ground behind it, so the roof stops the zoom.
                scene.Zoom(50f, pointer);
                var view = scene.View;
                var depth = Vector3.Dot(_roof - view.Position, view.Direction);
                var shown = isOrthographic ? scene.VisibleSize.Y : scene.VisibleSize.Y * depth / view.Distance;
                Require(Near(shown, scene.MinHeight, 0.01f) && Near(scene.ToScreen(_roof).Value, pointer, 0.05f),
                    "the zoom stops at the closest height of the roof");
                Require(isOrthographic || view.Position.Y > _roof.Y, "the camera stays above the roof");
                scene.SetMaxHeight(8f);
                Require(Near(scene.VisibleSize.Y, 8f, 0.01f) && scene.MinHeight == 8f,
                    "a new limit of the city applies at once");
            }
        }

        private static void VerifyCityRotation()
        {
            foreach (var (isFree, isOrthographic) in _modes)
            {
                using var scene = CreateCity(isFree, isOrthographic);
                var start = scene.ToScreen(_roof).Value;
                var (yaw, pitch, center) = (scene.View.Yaw, scene.View.Pitch, scene.View.Center);
                scene.Press(start, true);
                scene.MovePointer(start + new Vector2(50f, 80f));
                Require(Near(scene.View.Yaw - yaw, 15f, 0.01f) && Near(scene.View.Pitch - pitch, -24f, 0.01f),
                    "dragging with the right button turns the city");
                Require(isFree
                    ? Near(scene.ToScreen(_roof).Value, start, 0.05f) && Near(scene.Anchor.Value, _roof, 0.01f)
                    : scene.View.Center == center && scene.Anchor == center,
                    "the point to turn around stays in place");

                scene.MovePointer(start + new Vector2(50f, 2000f));
                Require(scene.View.Pitch == (isFree ? -90f : scene.Fly.MinPitch), "the pitch stops at its limit");

                scene.Release();
                var view = scene.View;
                scene.MovePointer(start);
                Require(scene.View.Equals(view) && !scene.IsRotating, "nothing turns after the release");
            }
        }

        private static void VerifyCityKeys()
        {
            foreach (var isFree in new[] { false, true })
            {
                using var scene = CreateCity(isFree, false);
                var (center, yaw) = (scene.View.Center, scene.View.Yaw);
                scene.Direction = Vector2.UnitY;
                scene.Advance(0.1f);
                var moved = scene.View.Center - center;
                Require(Near(moved.Length(), 5.6f, 0.01f) && (isFree ? moved.Y > 1f : moved.Y == 0f),
                    "the up key moves ahead over the ground, or up along the screen of the free camera");

                scene.Direction = Vector2.Zero;
                scene.Turn = 1f;
                scene.Advance(0.1f);
                Require(Near(scene.View.Yaw - yaw, 9f, 0.01f), "the turn key turns to the right");
            }
        }

        private static void VerifyCityModes()
        {
            using var scene = new CityDemoScene();
            scene.SetMaxHeight(150f);
            scene.Zoom(1f, new Vector2(300f, 200f));
            var view = scene.View;
            scene.SetFree(true);
            Require(scene.View.Equals(view) && scene.MaxHeight == 150f, "the free camera takes over the view");
            scene.SetOrthographic(true);
            Require(scene.IsOrthographic && scene.View.Center == view.Center
                && Near(scene.VisibleSize.Y, view.VisibleSize.Y, 0.01f),
                "the projection changes around the same center");
            scene.SetOrthographic(false);
            Require(Near(scene.View.Position, view.Position, 0.01f), "perspective returns to the same place");

            // The free camera may look up from below its center, which the fly camera does not allow.
            scene.Free.Rotate(0f, -60f);
            Require(scene.View.Pitch < 0f, "the free camera looks up");
            scene.SetFree(false);
            Require(scene.View.Pitch == scene.Fly.MinPitch && scene.View.Center.Y == 0f,
                "the fly camera brings the view back over the ground");
        }

        private static void VerifyCityWorld()
        {
            foreach (var isFree in new[] { false, true })
            {
                using var scene = CreateCity(isFree, false);
                scene.Direction = Vector2.UnitX;
                for (int i = 0; i < 100; i++) scene.Advance(0.1f);

                Require(Near(scene.View.Center.X, 60f, 0.001f), "the center stops at the edge of the world");
                scene.Direction = Vector2.Zero;
                scene.SetWorldLength(80f);
                Require(Near(scene.View.Center.X, 60f, 0.001f), "a smaller city waits for the next frame");
                scene.Advance(0.016f);
                Require(Near(scene.View.Center.X, 40f, 0.001f), "the camera follows the smaller city");

                scene.ShowWorld();
                foreach (var x in new[] { -40f, 40f })
                {
                    foreach (var z in new[] { -40f, 40f })
                    {
                        var corner = scene.ToScreen(new Vector3(x, 0f, z)).Value;
                        Require(scene.View.Viewport.Contains(corner), "the overview shows every corner of the world");
                    }
                }
            }
        }

        private static void VerifyCityLifetime()
        {
            var scene = new CityDemoScene();
            scene.SetFree(true);
            scene.Press(new Vector2(600f, 380f), true);
            scene.MovePointer(new Vector2(700f, 380f));
            var camera = scene.Camera;
            scene.Reset();
            Require(scene.IsFree && !scene.IsRotating && scene.Anchor == null && scene.View.Yaw == 30f,
                "a reset keeps the mode and restores the view");
            Require(Throws(camera.Update), "a reset releases the previous camera");

            scene.Dispose();
            Require(Throws(scene.Camera.Update), "disposing the city releases its space");
        }

        private static CityDemoScene CreateCity(bool isFree, bool isOrthographic)
        {
            var scene = new CityDemoScene();
            scene.SetFree(isFree);
            scene.SetOrthographic(isOrthographic);
            return scene;
        }

        // Checks
        private static Vector2 PointAt(MapDemoScene scene, Vector2 position) =>
            scene.Map.Project(position).Value;

        private static Vector2 LowerLeft(MapDemoScene scene) => scene.Map.View.Center - scene.Map.VisibleSize / 2f;
        private static Vector2 UpperRight(MapDemoScene scene) => scene.Map.View.Center + scene.Map.VisibleSize / 2f;

        private static bool Near(float left, float right, float tolerance = 0.001f) =>
            MathF.Abs(left - right) < tolerance;

        private static bool Near(Vector2 left, Vector2 right, float tolerance = 0.001f) =>
            Vector2.Distance(left, right) < tolerance;

        private static bool Near(Vector3 left, Vector3 right, float tolerance) =>
            Vector3.Distance(left, right) < tolerance;

        private static bool Throws(Action action)
        {
            try { action(); }
            catch (ObjectDisposedException) { return true; }

            return false;
        }

        private static void Require(bool condition, string contract)
        {
            if (!condition) throw new InvalidOperationException("Scenario verification failed: " + contract);
            _checks++;
        }
    }
}
