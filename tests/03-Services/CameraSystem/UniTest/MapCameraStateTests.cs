using System;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.UniEngine.CameraSystem;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("CameraSystem")]
    public class MapCameraStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomMapCameraControls(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => new[]
            {
                "MoveRight", "MoveDown", "Begin", "BeginOutside", "DragNear", "DragFar", "End", "ZoomIn", "ZoomOut",
                "ZoomCenter", "Bounds", "ClearBounds", "Viewport", "Limits", "Jump",
            }, Verify), seed);

        // Compares the camera with a model that works in doubles and solves for where each point has to appear.
        private static void Verify(string[] history)
        {
            using var space = new CollisionSpace2D();
            var wide = false;
            var camera = new MapCameraSystem(new CameraView2D(new Vector2(50, 50), 40, Area(wide)), space);
            var (x, y, height) = (50.0, 50.0, 40.0);
            var (min, max) = (0.0, double.MaxValue);
            (double X, double Y)? held = null;
            double? world = null;
            var tight = false;
            foreach (var action in history)
            {
                switch (action)
                {
                    case "MoveRight":
                        camera.Move(new Vector2(15, 0));
                        x += 15;
                        break;
                    case "MoveDown":
                        camera.Move(new Vector2(0, -10));
                        y -= 10;
                        break;
                    case "Begin":
                        camera.BeginDrag(new Vector2(50, 150));
                        held = World(50, 150);
                        break;
                    case "BeginOutside":
                        camera.BeginDrag(new Vector2(50, 200));
                        held = null;
                        break;
                    case "DragNear":
                        camera.Drag(new Vector2(120, 80));
                        if (held is { } near) Place(near, 120, 80);
                        break;
                    case "DragFar":
                        camera.Drag(new Vector2(-300, 500));
                        if (held is { } far) Place(far, -300, 500);
                        break;
                    case "End":
                        camera.EndDrag();
                        held = null;
                        break;
                    case "ZoomIn":
                        camera.Zoom(1.5f, new Vector2(150, 50));
                        Zoom(1.5, 150, 50);
                        break;
                    case "ZoomOut":
                        camera.Zoom(0.5f, new Vector2(20, 190));
                        Zoom(0.5, 20, 190);
                        break;
                    case "ZoomCenter":
                        camera.Zoom(1.25f);
                        height = Math.Clamp(height / 1.25, min, max);
                        break;
                    case "Bounds":
                        world = world == 100 ? 60 : 100;
                        space.SetBounds(new SpatialBounds<Vector2>(Vector2.Zero, new Vector2((float)world.Value)));
                        camera.Update();
                        break;
                    case "ClearBounds":
                        world = null;
                        space.ClearBounds();
                        camera.Update();
                        break;
                    case "Viewport":
                        wide = !wide;
                        camera.SetViewport(Area(wide));
                        break;
                    case "Limits":
                        tight = !tight;
                        (min, max) = tight ? (20, 60) : (5, 200);
                        camera.SetVisibleHeightLimits((float)min, (float)max);
                        height = Math.Clamp(height, min, max);
                        break;
                    case "Jump":
                        camera.SetView(new CameraView2D(new Vector2(30, 70), 50, Area(wide)));
                        (x, y, height) = (30, 70, Math.Clamp(50.0, min, max));
                        break;
                }

                var width = height * Pixels() / 200;
                x = Fit(x, width);
                y = Fit(y, height);
                var tolerance = 1e-3 * Math.Max(1, Math.Max(height, Math.Max(Math.Abs(x), Math.Abs(y))));
                Assert.That(camera.View.Center.X, Is.EqualTo(x).Within(tolerance), action);
                Assert.That(camera.View.Center.Y, Is.EqualTo(y).Within(tolerance), action);
                Assert.That(camera.View.Height, Is.EqualTo(height).Within(tolerance), action);
                Assert.That(camera.VisibleSize.X, Is.EqualTo(width).Within(tolerance * 2), action);

                // Keep rounding from adding up over the history; every step is compared on its own.
                (x, y, height) = (camera.View.Center.X, camera.View.Center.Y, camera.View.Height);
            }

            double Pixels() => wide ? 400 : 200;

            (double X, double Y) World(double screenX, double screenY) =>
                (x + (screenX - Pixels() / 2) * height / 200, y + (screenY - 100) * height / 200);

            // Solves for the center that shows the point at the screen position.
            void Place((double X, double Y) point, double screenX, double screenY) =>
                (x, y) = (point.X - (screenX - Pixels() / 2) * height / 200, point.Y - (screenY - 100) * height / 200);

            void Zoom(double factor, double screenX, double screenY)
            {
                var anchor = World(screenX, screenY);
                height = Math.Clamp(height / factor, min, max);
                Place(anchor, screenX, screenY);
            }

            double Fit(double value, double length)
            {
                if (!(world is { } size)) return value;

                return length > size ? size / 2 : Math.Clamp(value, length / 2, size - length / 2);
            }
        }

        private static Viewport Area(bool wide) => new(Vector2.Zero, new Vector2(wide ? 400 : 200, 200));
    }
}
