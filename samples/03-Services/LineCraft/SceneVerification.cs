using System;
using System.Linq;
using System.Numerics;
using BlackThunder.LineCraft;

namespace BlackThunder.UniEngine.Samples.LineCraft
{
    internal static class SceneVerification
    {
        private static int _count;


        public static void Run()
        {
            _count = 0;
            VerifyStart();
            VerifyMarks();
            VerifyPolicies();
            VerifyBeam();
            Console.WriteLine($"LineCraft sample verification passed ({_count} checks).");
        }

        private static void VerifyStart()
        {
            using var scene = new DemoScene();
            Require(scene.Window.GetBars(scene.Up).Count == 8, "a post stands at each mark and end across");
            Require(scene.Window.GetBars(scene.Across).Count == 3, "a rail lies at each mark and end upward");
            Require(scene.BeamStructure.GetBars(scene.Beam).Count == 1, "the beam is one long bar");
            Require(scene.Mesh.Indices.Values.Sum(indices => indices.Count) > 0, "there is something to see");
        }

        private static void VerifyMarks()
        {
            using var scene = new DemoScene();
            scene.MoveMark(scene.Across, 3, 3.4f);
            Require(scene.Policy == MarkPolicy.Fixed, "a mark that was dragged has its own place");
            // One post moves, and the three rails have their seam somewhere else.
            Require(scene.ChangedBars == 1 + 3, "the other posts stay as they are");

            scene.MoveMark(scene.Across, 3, 100f);
            var marks = DemoScene.GetMarks(scene.Across);
            Require(marks[3] < marks[4], "a mark stays between its neighbours");
        }

        private static void VerifyPolicies()
        {
            foreach (var (policy, posts) in new[]
                { (MarkPolicy.Cells, 8), (MarkPolicy.Spacing, 11), (MarkPolicy.Fixed, 8) })
            {
                using var scene = new DemoScene();
                scene.SetPolicy(policy);
                Require(scene.Window.GetBars(scene.Up).Count == 8, "a policy starts with the same cells");

                scene.Move(scene.WindowNodes[1], new Vector3(10f, 0f, 0f));
                Require(scene.Window.GetBars(scene.Up).Count == posts, $"{policy} has {posts} posts on a longer axis");
            }
        }

        private static void VerifyBeam()
        {
            using var scene = new DemoScene();
            var beam = scene.BeamStructure.GetBars(scene.Beam)[0];
            Require(beam.Polys.Count == 3, "a block divides the beam");

            scene.SetBlock(false);
            Require(beam.Polys.Count == 1 && scene.ChangedBars == 1, "a mitered beam is one piece");
            scene.Move(scene.BeamNodes[1], new Vector3(0f, 5f, 1f));
            Require(scene.ChangedBars == 1 && !beam.IsDisposed, "the beam follows its corner");
            Require(beam.Polys.SelectMany(poly => poly.Edges).All(edge => !edge.IsBorder), "the beam stays closed");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException($"Verification failed: {message}.");
            _count++;
        }
    }
}
