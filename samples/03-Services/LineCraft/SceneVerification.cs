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
            VerifySentences();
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
            var (point, axis) = (scene.GetName(DemoScene.GetPoints(scene.Across)[2].Pin), DemoScene.AcrossName);

            scene.Slide(point, axis, 3.4f);
            Require(MathF.Abs(GetDistance() - 3.4f) < 1e-4f, "a point goes where it is dragged to");
            // One post moves, and the three rails have their seam somewhere else.
            Require(scene.ChangedBars == 1 + 3, "the other posts stay as they are");
            scene.Slide(point, axis, 100f);
            Require(GetDistance() > 6f && GetDistance() < scene.Across.Length, "a point stays on its line");
            Require(
                scene.Model.Elements.Intersect(bars).Count() == bars.Length - 1, "only its own post is another one");
            scene.EndDrag();

            scene.AddPoint(axis, 0.5f);
            Require(scene.GetBars(scene.Up).Length == 9, "a new point gets a post");
            Require(scene.ChangedBars == 1 + 3, "the posts that were there stay as they are");
            scene.Remove(point);
            Require(scene.GetBars(scene.Up).Length == 8, "a post goes with its point");

            float GetDistance() =>
                DemoScene.GetPoints(scene.Across).Single(each => scene.GetName(each.Pin) == point).Distance;
        }

        private static void VerifyNodes()
        {
            using var scene = new DemoScene();
            var bars = scene.Model.Elements.ToArray();

            scene.Move(scene.GetName(scene.GetNodes(DemoScene.AcrossName)[1]), new Vector3(10f, 0f, 0f));
            scene.EndDrag();
            scene.Move("corner", new Vector3(1f, -1f, 0f));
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

            scene.AddPoint(DemoScene.UpName, 1f);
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

            scene.AddPoint(DemoScene.AcrossName, 0.5f);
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
            scene.Move(scene.GetName(scene.GetNodes(DemoScene.BeamName)[1]), new Vector3(0f, 5f, 1f));
            Require(scene.ChangedBars == 1 && !beam.IsDisposed, "the beam follows its corner");
            Require(beam.Polys.SelectMany(poly => poly.Edges).All(edge => !edge.IsBorder), "the beam stays closed");
        }

        private static void VerifySentences()
        {
            using var scene = new DemoScene();
            var start = GetPositions(scene);
            var count = scene.Editor.Sentences.Count;

            for (int i = 1; i <= 5; i++) scene.Move("corner", new Vector3(i, -i, 0f));
            scene.EndDrag();
            Require(
                scene.Editor.Sentences.Skip(count).SequenceEqual(new[] { "MOVE corner TO (5, -5, 0)" }),
                "a drag is one sentence, whatever its way was");
            scene.Undo();
            Require(GetPositions(scene).SequenceEqual(start), "a drag is undone at once");

            Require(!scene.TryRun("MOVE corner BY (1, 1, 1)\nMOVE nobody BY (1, 1, 1)", out var error)
                && error.StartsWith("Line 2, column 6") && scene.ChangedBars == 0,
                "a mistake is found in its line, and nothing is done");

            Run("SPLIT horizontal AT p5 INTO horizontal, rest DEFINE horizontal AS horizontal, rest "
                + "MOVE p5 BY (0, 0, 1)");
            Require(
                scene.GetNodes(DemoScene.AcrossName).Count == 3
                    && scene.Across.Points.Count(point => point.IsCorner) == 1
                    && scene.GetBars(scene.Across).Length == 3,
                "an axis can go over several lines, and turns with them");
            Run("DEFINE line other FROM corner, (4, 0, 0), (4, 0, 3)");
            Require(scene.GetOtherLines().Count == 2, "a line that is no axis is there as well");
            Run("DEFINE horizontal AS other");
            Require(MathF.Abs(scene.Across.Length - 7f) < 1e-4f, "an axis goes where its name goes");

            using var other = new DemoScene();
            while (other.Editor.Sentences.Count > 0) other.Undo();
            Require(other.Mesh.Positions.Count == 0 && other.Beam.Length == 0f, "without its lines nothing is there");
            Require(other.TryRun(string.Join("\n", scene.Editor.Sentences), out _)
                && GetPositions(other).SequenceEqual(GetPositions(scene)), "the sentences make the same structures");

            void Run(string text) => Require(scene.TryRun(text, out var mistake), mistake ?? "a text is run");
            static Vector3[] GetPositions(DemoScene scene) => scene.Mesh.Positions
                .OrderBy(each => each.X).ThenBy(each => each.Y).ThenBy(each => each.Z).ToArray();
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException($"Verification failed: {message}.");
            _count++;
        }
    }
}
