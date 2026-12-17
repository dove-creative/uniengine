using System;
using System.Linq;
using System.Numerics;

namespace BlackThunder.UniEngine.Samples.LineCraft
{
    internal static class SceneVerification
    {
        private static int _count;


        public static void Run()
        {
            _count = 0;
            VerifyStart();
            VerifyPoints();
            VerifyNodes();
            VerifyRules();
            VerifyText();
            VerifyBeam();
            Console.WriteLine($"LineCraft sample verification passed ({_count} checks).");
        }

        private static void VerifyStart()
        {
            using var scene = new DemoScene();
            Require(scene.GetBars(scene.Up).Length == 8, "a post stands at each point across");
            Require(scene.GetBars(scene.Across).Length == 3, "a rail lies at each point upward");
            Require(scene.BeamStructure.Blueprint.Shapes.Count == 1, "the beam is one long bar");
            Require(scene.Mesh.Indices.Values.Sum(indices => indices.Count) > 0, "there is something to see");
        }

        private static void VerifyPoints()
        {
            using var scene = new DemoScene();
            var bars = scene.Model.Elements.ToArray();
            var point = DemoScene.GetPoints(scene.Across)[2];

            scene.Move(point, 3.4f);
            Require(MathF.Abs(point.Distance - 3.4f) < 1e-4f, "a point goes where it is dragged to");
            // One post moves, and the three rails have their seam somewhere else.
            Require(scene.ChangedBars == 1 + 3, "the other posts stay as they are");
            scene.Move(point, 100f);
            Require(point.IsActive && point.Distance < scene.Across.Length, "a point stays on its line");
            Require(scene.Model.Elements.SequenceEqual(bars), "a point keeps its post when it passes others");

            scene.AddPoint(scene.Across, 0.5f);
            Require(scene.GetBars(scene.Up).Length == 9, "a new point gets a post");
            Require(scene.ChangedBars == 1 + 3, "the posts that were there stay as they are");
            scene.Remove(point);
            Require(scene.GetBars(scene.Up).Length == 8, "a post goes with its point");
        }

        private static void VerifyNodes()
        {
            using var scene = new DemoScene();
            var bars = scene.Model.Elements.ToArray();

            scene.Move(scene.WindowNodes[1], new Vector3(10f, 0f, 0f));
            scene.Move(scene.WindowNodes[0], new Vector3(1f, -1f, 0f));
            Require(scene.Model.Elements.SequenceEqual(bars), "every bar stays when the lines move");
            Require(scene.ChangedBars == 8 + 3, "the window follows the Node that its lines share");
        }

        private static void VerifyRules()
        {
            using var scene = new DemoScene();
            scene.SetRule(WindowRule.Frame);
            Require(
                (scene.GetBars(scene.Up).Length, scene.GetBars(scene.Across).Length) == (8, 3),
                "another Rule has the same points");

            scene.AddPoint(scene.Up, 1f);
            Require(scene.GetBars(scene.Across).Length == 4, "a Rule of one's own hears of new points as well");
            Require(
                scene.GetBars(scene.Across).Select(bar => bar.Section).Distinct().Count() == 2,
                "only the frame is thick");
        }

        private static void VerifyText()
        {
            using var scene = new DemoScene();
            scene.SetRule(WindowRule.Text);
            Require(CountBars() == (8, 3), "a text makes the same bars");
            Require(
                scene.GetBars(scene.Up).Count(post => post.Line.Length < scene.Up.Length) == 3,
                "every second post ends at the rail");
            Require(CountPanes() == (4, 7), "there is a pane in each cell");

            scene.AddPoint(scene.Across, 0.5f);
            Require((CountBars(), CountPanes()) == ((9, 3), (4, 8)), "bars and panes follow a new point");
            Require(
                scene.Model.Elements.SelectMany(element => element.Polys)
                    .SelectMany(poly => poly.Edges).All(edge => !edge.IsBorder),
                "every bar and pane is closed");

            var elements = scene.Model.Elements.ToArray();
            Require(GetError("DROP", "DORP").StartsWith("Line 10,"), "a mistake is found in its line");
            Require(scene.Model.Elements.SequenceEqual(elements), "a text with a mistake changes nothing");
            Require(
                GetError("window_top", "roof").StartsWith("Line 4,"), "a blueprint that does not exist is found as well");
            Require((CountBars(), CountPanes()) == ((9, 3), (4, 8)), "the window comes back after that");

            string GetError(string word, string other) =>
                scene.TryUseText(DemoScene.WindowText.Replace(word, other), out var error) ? "" : error;
            (int Posts, int Rails) CountBars() => (scene.GetBars(scene.Up).Length, scene.GetBars(scene.Across).Length);
            (int Top, int Bottom) CountPanes() => (
                scene.GetPanes().Count(pane => pane.Material == DemoScene.TopMaterial),
                scene.GetPanes().Count(pane => pane.Material == DemoScene.BottomMaterial));
        }

        private static void VerifyBeam()
        {
            using var scene = new DemoScene();
            var beam = scene.BeamStructure.Blueprint.Shapes[0].Element;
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
