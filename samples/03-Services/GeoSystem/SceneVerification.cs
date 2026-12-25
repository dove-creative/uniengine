using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Samples.GeoSystem
{
    internal static class SceneVerification
    {
        public static void Run()
        {
            using var scene = new GeoDemoScene();
            Require(scene.Nodes.Count == 4 && scene.Segments.Count == 3, "graph construction");
            Require(scene.Clip.IsValid && scene.Clip.IsForward, "initial clip");
            Require(Math.Abs(scene.Clip.Length - scene.Segments[1].Length * 0.6f) < 0.0001f, "clip length");
            var length = scene.Route.Length;
            scene.MoveNode(1, scene.Nodes[1].Position + new Vector2(0f, 3f));
            Require(scene.Route.Length > length, "node movement propagates to route length");
            Require(scene.Events.Count > 1, "engine notifications are recorded");
            scene.SetClipRate(true, 0.9f);
            scene.SetClipRate(false, 0.1f);
            Require(scene.Clip.IsValid && !scene.Clip.IsForward, "clip reversal follows physical pin positions");
            scene.SetClipRate(false, 0.9f);
            Require(!scene.Clip.IsValid, "coincident pins invalidate the clip");
            scene.SetClipRate(false, 0.1f);
            Require(scene.Clip.IsValid, "clip recovers after a pin moves");
            scene.SetProgress(0f);
            Require(scene.Traveller.Position == scene.Nodes[0].Position, "forward origin");
            scene.SetForward(false);
            Require(scene.Traveller.Position == scene.Nodes[3].Position, "reverse origin");
            Require(scene.Hold.Position == scene.Traveller.Position && scene.Hold.IsValid, "hold follows its pin");
            scene.SetProgress(0.3f);
            scene.SetPlaying(true);
            scene.Advance(0.5f);
            var progress = scene.Progress;
            Require(progress > 0.3f, "playback advances by elapsed time");
            scene.SetPlaying(false);
            scene.Advance(1f);
            Require(scene.Progress == progress, "pause preserves progress");
            Require(scene.TryGetPose(out _), "pose is supplied by the route");
            var previousRoute = scene.Route;
            var previousNode = scene.Nodes[0];
            scene.Reset();
            Require(previousRoute.IsDisposed && previousNode.IsDisposed, "reset releases the previous graph");
            Require(!scene.IsPlaying && scene.IsForward && scene.Clip.IsValid, "reset restores the initial state");
            var route = scene.Route;
            var hold = scene.Hold;
            scene.Dispose();
            Require(route.IsDisposed && hold.IsDisposed, "scene disposal releases owned objects");
            Console.WriteLine("GeoSystem scene verification passed (17 checks).");
            VerifyTracers();
            VerifyEditor();
        }

        private static void VerifyTracers()
        {
            using var scene = new TracerDemoScene();
            Require(scene.RouteTracer.State == TracerState.Tracking && scene.SegmentTracer.State == TracerState.Tracking,
                "both tracers start tracking");
            Require(scene.SegmentTracer.TryGetTransform(out var start, out _)
                && scene.RouteTracer.TryGetTransform(out var same, out _) && Vector2.Distance(same, start) < 0.0001f,
                "the two markers start together");
            scene.Graph.MoveNode(0, scene.Graph.Nodes[0].Position - new Vector2(1f, 0f));
            Require(scene.SegmentTracer.TryGetTransform(out var anchored, out _) && Vector2.Distance(start, anchored) < 0.0001f
                && scene.RouteTracer.TryGetTransform(out var routePosition, out _) && Vector2.Distance(start, routePosition) > 0.1f,
                "editing the preceding edge separates the two position sources");
            scene.Place();
            scene.ReserveBranch();
            scene.Detach();
            Require(scene.RouteTracer.State == TracerState.Derailed && scene.SegmentTracer.State == TracerState.Rolling,
                "detaching separates Derailed and Rolling");
            scene.SetFailureOption(true);
            scene.Move(1f);
            Require(scene.SegmentMove == (false, 1f) && scene.SegmentTracer.Wheel.ReservedRoutes.Count == 1,
                "TrackingFailure preserves the position, request distance and reservation");
            scene.SetFailureOption(false);
            scene.Move(1f);
            Require(scene.RouteMove == (false, 1f) && scene.SegmentMove == (true, 0f)
                && scene.SegmentTracer.Wheel.ReservedRoutes.Count == 1, "only the rolling tracer moves before the junction");
            scene.Move(2f);
            Require(ReferenceEquals(scene.SegmentTracer.Segment, scene.Branch) && scene.SegmentTracer.Wheel.ReservedRoutes.Count == 0,
                "crossing C consumes index one and enters the curve");
            scene.Move(20f);
            Require(scene.SegmentMove.Value.Remaining > 0f && scene.SegmentTracer.TryGetTransform(out var end, out _)
                && Vector2.Distance(end, scene.BranchEnd.Position) < 0.0001f,
                "the curve ends at E with excess distance");
            scene.Place();
            scene.Detach();
            scene.Move(3f);
            Require(ReferenceEquals(scene.SegmentTracer.Segment, scene.Graph.Segments[2]),
                "without a reservation the smallest turn leads to D");
            Console.WriteLine("Tracer and Wheel comparison passed (9 checks).");
        }

        private static void VerifyEditor()
        {
            using var scene = new EditorScene();
            var editor = scene.Editor;
            Draw(0f, 0f);
            Draw(10f, 0.1f);
            Require(editor.Sentences.SequenceEqual(new[]
            {
                "DEFINE point p1 AS (0, 0)", "DEFINE point p2 AS (10, 0)", "DEFINE line l1 FROM p1, p2",
            }), "each click becomes sentences, on the grid");
            scene.EndWay();
            Draw(5f, 5f);
            Draw(4f, 0.1f);
            Require(scene.Lines.Count == 3 && editor.Sentences.Last() == "DEFINE line l3 FROM p3, p4",
                "a click on a line splits it");
            Draw(7f, 0.1f, true);
            Require(scene.Lines.Count == 4 && scene.Points[^1] is ISegmentPin { AnchorSegment: var anchor }
                && anchor == editor.Find("l2").Single(), "with the special key a point is only attached");
            scene.Click(new Vector2(0f, 0.1f), 0.2f, false);
            Require(scene.Points.Count == 5 && scene.Creator.AnchorNode == editor.Find("p1").Single(),
                "a point that is there is used again");

            var count = editor.Sentences.Count;
            Require(!scene.Run("MOVE p3 TO (5, 6)\nMOVE nobody TO (1, 1)") && scene.Error.StartsWith("Line 2, column 6")
                && scene.Points[2].Position == new Vector2(5f, 5f) && editor.Sentences.Count == count,
                "a mistake is shown with its place, and nothing of the text is done");
            Require(scene.Run("MOVE p3 TO (5, 6) DEFINE line c FROM p1, p2 WITH quadratic((5, -5))")
                && scene.Lines[^1].Hinges.Count > 2, "a text can move and curve");
            scene.SetDrawing(false);
            scene.Select(scene.Detect(new Vector2(5f, 6f), 0.2f).Node, false);
            scene.MoveSelected(new Vector2(1f, 0f));
            Require(editor.Sentences.Last() == "MOVE p3 BY (1, 0)", "what is selected is written by its name");
            scene.DropSelected(false);
            Require(scene.Points.Count == 4 && scene.Selected.Count == 0, "a point goes together with its lines");

            var other = new GdlEditor<Vector2>(new PlanarGdlSpace());
            foreach (var sentence in editor.Sentences) other.Run(sentence);
            Require(other.Names.SequenceEqual(editor.Names) && editor.Names.All(name => IsSame(
                editor.Find(name).Single(), other.Find(name).Single())), "the sentences make the same network again");
            while (editor.CanUndo) scene.Undo();
            Require(scene.Points.Count == 0 && scene.Lines.Count == 0 && editor.Sentences.Count == 0,
                "everything can be undone");
            Console.WriteLine("GDL editor verification passed (10 checks).");

            void Draw(float x, float y, bool isAttaching = false) => scene.Click(new Vector2(x, y), 0.2f, isAttaching);
            static bool IsSame(object one, object two) => one is INode<Vector2> point
                ? point.Position == ((INode<Vector2>)two).Position
                : ((Segment)one).Hinges.SequenceEqual(((Segment)two).Hinges);
        }

        private static void Require(bool condition, string contract)
        {
            if (!condition) throw new InvalidOperationException("Scenario verification failed: " + contract);
        }
    }
}
