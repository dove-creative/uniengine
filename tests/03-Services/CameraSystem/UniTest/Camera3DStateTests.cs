using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.UniEngine.CameraSystem;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("CameraSystem")]
    public class Camera3DStateTests
    {
        private const double Far = 1000;
        private static readonly Vector3 _pivot = new(12, 8, -5);
        private static readonly string[] _sharedActions =
        {
            "MoveRight", "MoveDown", "Begin", "BeginHit", "BeginOutside", "DragNear", "DragHigh", "DragFar", "End",
            "ZoomIn", "ZoomOut", "ZoomHit", "ZoomCenter", "Turn", "TurnBack", "Bounds", "ClearBounds", "Viewport",
            "Limits", "Projection", "Jump",
        };


        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomFreeCameraControls(int seed) => RunAsync(seed, true, "Pivot");

        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomFlyCameraControls(int seed) => RunAsync(seed, false, "Ground", "Pitches");

        private static Task RunAsync(int seed, bool isFree, params string[] actions)
        {
            var candidates = _sharedActions.Concat(actions).ToArray();
            return RandomContinuousTest.RunAsync(
                new InfrastructureContinuousProject(_ => candidates, history => Verify(history, isFree)), seed);
        }

        // Compares the camera with a model that works in doubles and solves for where each point has to appear.
        private static void Verify(string[] history, bool isFree)
        {
            using var world = new SpatialFixture3D();
            var (wide, tight, steep) = (false, false, false);
            var (min, max) = (5.0, 500.0);
            var (lowest, highest) = isFree ? (-90.0, 90.0) : (10.0, 90.0);
            var (ground, slack) = (0.0, 0.0);
            SpatialBounds<Vector3>? bounds = null;
            Point3? held = null;
            var start = new CameraView3D(
                Vector3.Zero, 20, 35, 100, CameraProjection.Perspective(60), Area(wide), 1, (float)Far);
            var free = isFree ? new FreeCameraSystem(start, world.Space) : null;
            var fly = isFree ? null : new FlyCameraSystem(start, world.Space);
            var camera = (CameraSystem3D)free ?? fly;
            camera.SetVisibleHeightLimits((float)min, (float)max);
            var model = new CameraModel3D(camera.View);
            foreach (var action in history)
            {
                slack = 0;
                switch (action)
                {
                    case "MoveRight":
                        camera.Move(new Vector2(15, 0));
                        model.Center += model.Right * 15;
                        break;
                    case "MoveDown":
                        camera.Move(new Vector2(0, -10));
                        model.Center += (isFree ? model.Up : model.Ahead) * -10;
                        break;
                    case "Begin":
                        camera.BeginDrag(new Vector2(60, 150));
                        held = isFree
                            ? model.PointAt(new Vector2(60, 150), model.Distance) : Ground(new Vector2(60, 150));
                        break;
                    case "BeginHit":
                        held = Hit(new Vector2(60, 150));
                        camera.BeginDrag(new Vector2(60, 150));
                        break;
                    case "BeginOutside":
                        camera.BeginDrag(new Vector2(50, 200));
                        held = null;
                        break;
                    case "DragNear":
                        Drag(new Vector2(120, 80));
                        break;
                    case "DragHigh":
                        Drag(new Vector2(100, 195));
                        break;
                    case "DragFar":
                        Drag(new Vector2(-150, -120));
                        break;
                    case "End":
                        camera.EndDrag();
                        held = null;
                        break;
                    case "ZoomIn":
                        Zoom(1.5, new Vector2(150, 50), isFree ? null : Ground(new Vector2(150, 50)));
                        break;
                    case "ZoomOut":
                        Zoom(0.6, new Vector2(20, 190), isFree ? null : Ground(new Vector2(20, 190)));
                        break;
                    case "ZoomHit":
                        Zoom(1.4, new Vector2(40, 170), Hit(new Vector2(40, 170)));
                        break;
                    case "ZoomCenter":
                        Zoom(1.25, null, null);
                        break;
                    case "Turn":
                        camera.Rotate(130, 25);
                        Turn(130, 25, model.Center);
                        break;
                    case "TurnBack":
                        camera.Rotate(-20, -40);
                        Turn(-20, -40, model.Center);
                        break;
                    case "Pivot":
                        free.Rotate(50, -15, _pivot);
                        Turn(50, -15, new Point3(_pivot));
                        break;
                    case "Bounds":
                        bounds = bounds?.Max.X == 60
                            ? new SpatialBounds<Vector3>(new Vector3(-15, -5, -20), new Vector3(10, 10, 15))
                            : new SpatialBounds<Vector3>(new Vector3(-60, -20, -60), new Vector3(60, 40, 60));
                        world.Space.SetBounds(bounds.Value);
                        camera.Update();
                        break;
                    case "ClearBounds":
                        bounds = null;
                        world.Space.ClearBounds();
                        camera.Update();
                        break;
                    case "Viewport":
                        wide = !wide;
                        camera.SetViewport(Area(wide));
                        model.Viewport = Area(wide);
                        break;
                    case "Limits":
                        tight = !tight;
                        (min, max) = tight ? (30, 90) : (5, 500);
                        camera.SetVisibleHeightLimits((float)min, (float)max);
                        break;
                    case "Projection":
                        model.IsOrthographic = !model.IsOrthographic;
                        model.Lens = model.IsOrthographic ? 80 : 60;
                        camera.SetView(camera.View.With(projection: model.IsOrthographic
                            ? CameraProjection.Orthographic(80) : CameraProjection.Perspective(60)));
                        break;
                    case "Jump":
                        camera.SetView(camera.View.With(new Vector3(20, 30, -10), 70, 5, 120));
                        (model.Center, model.Yaw, model.Distance) = (new Point3(20, 30, -10), 70, 120);
                        model.Pitch = Math.Clamp(5, lowest, highest);
                        if (!isFree) Land();
                        break;
                    case "Ground":
                        ground = ground == 0 ? 6 : 0;
                        fly.SetGroundHeight((float)ground);
                        model.Center = new Point3(model.Center.X, ground, model.Center.Z);
                        break;
                    case "Pitches":
                        steep = !steep;
                        (lowest, highest) = steep ? (30, 60) : (10, 90);
                        fly.SetPitchLimits((float)lowest, (float)highest);
                        model.Pitch = Math.Clamp(model.Pitch, lowest, highest);
                        break;
                }

                world.Hits.Clear();
                Fit(model.VisibleHeight);
                if (bounds is { } box)
                {
                    model.Center = new Point3(
                        Math.Clamp(model.Center.X, box.Min.X, box.Max.X),
                        isFree ? Math.Clamp(model.Center.Y, box.Min.Y, box.Max.Y) : ground,
                        Math.Clamp(model.Center.Z, box.Min.Z, box.Max.Z));
                }

                var actual = new CameraModel3D(camera.View);
                var size = Math.Max(Math.Max(1, model.Center.Length), Math.Max(model.Distance, model.VisibleHeight));
                var tolerance = 1e-4 * size + slack;
                Assert.That((actual.Center - model.Center).Length, Is.LessThan(tolerance), action);
                Assert.That(actual.Distance, Is.EqualTo(model.Distance).Within(tolerance), action);
                Assert.That(actual.VisibleHeight, Is.EqualTo(model.VisibleHeight).Within(tolerance * 2), action);
                Assert.That(Math.IEEERemainder(actual.Yaw - model.Yaw, 360), Is.Zero.Within(1e-3), action);
                Assert.That(actual.Pitch, Is.EqualTo(model.Pitch).Within(1e-3), action);
                Assert.That(actual.IsOrthographic, Is.EqualTo(model.IsOrthographic), action);
                Assert.That(camera.VisibleSize.X,
                    Is.EqualTo(model.VisibleHeight * (wide ? 2 : 1)).Within(tolerance * 4), action);
                if (!isFree) Assert.That(camera.View.Center.Y, Is.EqualTo((float)ground), action);

                // Keep rounding from adding up over the history; every step is compared on its own.
                model = actual;
            }

            // Lets the next query hit something between the camera and its center.
            Point3 Hit(Vector2 screen)
            {
                var point = model.PointAt(screen, model.Distance * 0.6).ToVector3();
                world.Hits.Add(new SpatialRaycastHit<Vector3>(world.First, point, Vector3.UnitY, 1));
                return new Point3(point);
            }

            Point3? Ground(Vector2 screen) => Level(screen, ground);

            // Solves for the point of a level that appears at the screen position, if perspective shows one.
            Point3? Level(Vector2 screen, double height)
            {
                var point = model.Slide(new Point3(0, height, 0), model.Right, model.Ahead, screen);
                var depth = model.DepthOf(point);
                if (!model.IsOrthographic && !(depth > 0 && depth <= Far)) return null;

                // Close to the horizon, rounding a direction moves the point much farther.
                var rise = Math.Max(1e-3, Math.Abs(model.Position.Y - height));
                if (!model.IsOrthographic) slack = 1e-6 * depth * depth / rise;
                return point;
            }

            void Drag(Vector2 screen)
            {
                camera.Drag(screen);
                if (!(held is { } point)) return;

                if (!isFree)
                {
                    if (Level(screen, point.Y) is { } level) model.Center += point - level;
                    return;
                }

                var depth = model.DepthOf(point);
                if (model.IsOrthographic || depth > 0) model.Center += point - model.PointAt(screen, depth);
            }

            void Zoom(double factor, Vector2? screen, Point3? anchor)
            {
                camera.Zoom((float)factor, screen);
                var point = anchor ?? model.Center;
                var shown = anchor.HasValue ? screen.Value : model.Viewport.Center;

                // What a perspective view holds is never shown larger than the limit, nor cut off by the near depth.
                if (!model.IsOrthographic && factor > 1)
                {
                    var closest = Math.Max(min / model.HeightOf(point), 1 / model.DepthOf(point));
                    factor = Math.Min(factor, Math.Max(1, 1 / closest));
                }

                if (isFree)
                {
                    // The anchor stays on the screen, and as many times the distance away as before.
                    var (height, depth) = (model.VisibleHeight, model.DepthOf(point) - model.Distance);
                    Fit(height / factor);
                    depth = depth * model.VisibleHeight / height + model.Distance;
                    model.Center += point - model.PointAt(shown, depth);
                    return;
                }

                // Perspective divides the height of the camera over the anchor; the ground decides the distance.
                var sine = Math.Sin(model.Pitch * Math.PI / 180);
                var rise = point.Y + (model.Position.Y - point.Y) / factor - ground;
                Fit(model.IsOrthographic
                    ? model.VisibleHeight / factor : rise / sine * model.VisibleHeight / model.Distance);
                model.Center += point - model.Slide(
                    new Point3(0, point.Y, 0), model.Right, model.Ahead, shown);
            }

            void Turn(double yaw, double pitch, Point3 pivot)
            {
                var offset = model.Center - pivot;
                var (x, y, z) = (offset.Dot(model.Right), offset.Dot(model.Up), offset.Dot(model.Direction));
                model.Yaw += yaw;
                model.Pitch = Math.Clamp(model.Pitch + pitch, lowest, highest);
                model.Center = pivot + model.Right * x + model.Up * y + model.Direction * z;
            }

            // Follows the sight line to the ground, or lifts a perspective camera that is below it.
            void Land()
            {
                var (position, sine) = (model.Position, Math.Sin(model.Pitch * Math.PI / 180));
                var distance = (position.Y - ground) / sine;
                if (model.IsOrthographic || distance > 0) model.Center = position + model.Direction * distance;
                else model.Center = new Point3(model.Center.X, ground, model.Center.Z);
                if (!model.IsOrthographic && distance > 0) model.Distance = distance;
            }

            // Sets the visible height within the limits, by the distance in perspective.
            void Fit(double height)
            {
                height = Math.Clamp(height, min, max);
                if (model.IsOrthographic) model.Lens = height;
                else model.Distance = height / (2 * Math.Tan(model.Lens * Math.PI / 360));
            }
        }

        private static Viewport Area(bool wide) => new(Vector2.Zero, new Vector2(wide ? 400 : 200, 200));
    }
}
