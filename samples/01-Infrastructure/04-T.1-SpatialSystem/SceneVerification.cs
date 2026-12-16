using System;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Samples.SpatialSystem
{
    internal static class SceneVerification
    {
        private static int _checks;


        public static void Run()
        {
            _checks = 0;
            VerifyContacts();
            VerifyQueries();
            VerifyBounds();
            VerifyLifetime();
            Console.WriteLine($"SpatialSystem scene verification passed ({_checks} checks).");
        }

        private static void VerifyContacts()
        {
            using var scene = new SpatialDemoScene();
            var circle = Find(scene, "Circle");
            var zone = Find(scene, "Zone");
            Require(scene.Shapes.Count == 5 && scene.Collisions.Count == 0, "the probe starts without contacts");

            Place(scene, scene.Probe, circle.Handle.Pose.Position - new Vector2(1.6f, 0f));
            var contact = scene.Collisions.Single();
            Require(ReferenceEquals(contact.Subject, circle), "a contact leads back to the domain object");
            Require(contact.ContactPoints.Count > 0 && contact.ContactPoints[0].Normal.X < -0.9f,
                "the contact normal points from the opponent toward the probe");
            Require(scene.Events[0].Contains("접촉 시작"), "entering a contact is notified");

            var stays = scene.StayCount;
            Step(scene);
            Require(scene.StayCount == stays + 1, "a lasting contact stays once per update");

            scene.SetProbeMask(SpatialDemoScene.ObstacleLayer, false);
            Require(scene.Collisions.Count == 1, "a new mask waits for the next update");
            Step(scene);
            Require(scene.Collisions.Count == 0 && scene.Events[0].Contains("접촉 종료"), "a refused pair exits");
            Require(scene.Sensed.Contains(circle.Handle), "queries ignore masks and still find the refused shape");

            scene.SetProbeMask(SpatialDemoScene.ObstacleLayer, true);
            Step(scene);
            Require(scene.Collisions.Count == 1, "an allowed pair enters again");

            Place(scene, scene.Probe, zone.Handle.Pose.Position);
            var overlap = scene.Collisions.Single();
            Require(ReferenceEquals(overlap.Subject, zone) && overlap.Contacts[0].IsTrigger
                && overlap.ContactPoints.Count == 0, "a trigger overlaps without contact points");
            Require(scene.Events[0].Contains("영역 진입"), "entering a trigger is notified");

            Place(scene, scene.Probe, new Vector2(-3f, 3f));
            Require(scene.Collisions.Count == 0 && scene.Events[0].Contains("영역 이탈"), "leaving a trigger is notified");
        }

        private static void VerifyQueries()
        {
            using var scene = new SpatialDemoScene();
            var circle = Find(scene, "Circle");
            Place(scene, scene.Probe, new Vector2(-2f, 0f));
            var hit = scene.Sight.Hits.Single();
            Require(ReferenceEquals(hit.Collider, circle.Handle), "the ray skips the probe it starts in");
            Require(MathF.Abs(hit.Distance - 5.9f) < 0.001f, "the ray measures the distance to the surface");

            scene.SetSightDistance(5f);
            Step(scene);
            Require(scene.Sight.Hits.Count == 0, "a shorter ray does not reach the shape");

            scene.SetSightDistance(12f);
            scene.RotateProbe(90f);
            Step(scene);
            Require(scene.Sight.Hits.Count == 0, "the ray follows the rotation of the probe");

            scene.RotateProbe(0f);
            Step(scene);
            scene.MoveShape(circle, new Vector2(4.8f, 3f));
            Step(scene);
            Require(scene.Sight.Hits.Count == 0, "a still ray notices that the shape has left");

            scene.MoveShape(circle, new Vector2(0.5f, 0f));
            scene.SetSenseRadius(1.5f);
            Step(scene);
            Require(scene.Sensed.Count == 0, "a small circle finds nothing around the probe");

            scene.SetSenseRadius(2f);
            Step(scene);
            Require(scene.Sensed.Single() == circle.Handle, "a larger circle overlaps the shape");
            Require(scene.FindShape(new Vector2(-2f, 0f)) == scene.Probe
                && scene.FindShape(new Vector2(7f, 4f)) == null, "a point finds the shape under it");
        }

        private static void VerifyBounds()
        {
            using var scene = new SpatialDemoScene();
            var outside = new Vector2(20f, 0f);
            Place(scene, scene.Probe, outside);
            Require(scene.BoundsMode == SpatialBoundsMode.Logical
                && scene.Probe.Handle.Pose.Position.X == scene.Area.Max.X, "logical bounds limit the position");
            Require(scene.Collisions.Count == 0, "logical bounds have no walls");

            scene.SetBoundsMode(SpatialBoundsMode.Physical);
            Step(scene);
            Require(scene.Collisions.Count == 1 && scene.Describe(scene.Collisions[0].Subject) == "범위의 벽",
                "physical bounds add walls the probe touches");
            Require(scene.Sensed.Single() == Find(scene, "Circle").Handle && scene.Sight.Hits.Count == 0,
                "queries leave the walls out");

            scene.SetBoundsMode(SpatialBoundsMode.None);
            Place(scene, scene.Probe, outside);
            Require(scene.Collisions.Count == 0 && scene.Probe.Handle.Pose.Position == outside,
                "without bounds the position is free");

            scene.SetBoundsMode(SpatialBoundsMode.Logical);
            Require(scene.Probe.Handle.Pose.Position.X == scene.Area.Max.X, "new bounds bring the shapes back");
        }

        private static void VerifyLifetime()
        {
            var scene = new SpatialDemoScene();
            var box = scene.Probe.Handle;
            var pose = box.Pose;
            scene.SetProbeMask(SpatialDemoScene.ZoneLayer, false);
            scene.SetProbeShape(ProbeShape.Capsule);
            Step(scene);
            Require(box.IsDisposed && scene.Probe.Handle is CapsuleCollider2D, "another shape replaces the handle");
            Require(scene.Probe.Handle.Pose == pose && scene.ProbeMasks == SpatialDemoScene.ObstacleLayer,
                "the new handle keeps the pose and the masks");

            var capsule = scene.Probe.Handle;
            var sight = scene.Sight;
            scene.Reset();
            Require(capsule.IsDisposed && sight.IsDisposed, "a reset releases the previous handles and queries");
            Require(scene.ProbeShape == ProbeShape.Box && scene.Shapes.Count == 5 && scene.Events.Count == 1,
                "a reset restores the initial state");

            var last = scene.Probe.Handle;
            scene.Dispose();
            Require(last.IsDisposed && scene.Sight.IsDisposed, "disposing the scene releases its world");
        }

        private static DemoShape Find(SpatialDemoScene scene, string name) =>
            scene.Shapes.Single(shape => shape.Name == name);

        private static void Place(SpatialDemoScene scene, DemoShape shape, Vector2 position)
        {
            scene.MoveShape(shape, position);
            Step(scene);
        }

        private static void Step(SpatialDemoScene scene) => scene.Advance(0.016f);

        private static void Require(bool condition, string contract)
        {
            if (!condition) throw new InvalidOperationException("Scenario verification failed: " + contract);
            _checks++;
        }
    }
}
