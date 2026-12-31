using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.TdlFixture;

namespace BlackThunder.UniEngine.Tests
{
    // How a TdlManipulator selects roads by clicks and by rectangles in its mode for that, and what it does with them.
    [TestFixture, Category("UniTraffic"), Category("TdlManipulator")]
    public class RoadSelectionTests
    {
        // Three roads in a row that go on into each other, and one above them.
        private const string Roads = "DEFINE road a FROM (0, 0), (60, 0) WITH two DEFINE road b FROM p2, (120, 0) "
            + "WITH two DEFINE road c FROM p3, (180, 0) WITH two DEFINE road d FROM (0, 60), (180, 60) WITH four";

        private CollisionAgency2DRapier _agency;
        private CollisionSpace2D _space;
        private TdlEditor _editor;
        private RoadColliders _colliders;
        private TdlManipulator _hand;
        private int _count;


        // Content --------------------
        private void Begin(string text = Roads)
        {
            _agency = new CollisionAgency2DRapier();
            _space = new CollisionSpace2D();
            _space.Connect(_agency);
            _editor = CreateEditor(text);
            _colliders = new RoadColliders(_editor, _space);
            _hand = new TdlManipulator(_editor, BrushHand.TwoWay, _colliders);
            _hand.Mover.DragDistance = 0.5f;
            _hand.Mode = TdlMode.Selection;
            _editor.Changed += () => _space.Update(1f);
            _space.Update(1f);
            _count = _editor.Sentences.Count;
        }

        [TearDown]
        public void TearDown()
        {
            if (_editor == null) return;
            _hand.Dispose();
            _colliders.Dispose();
            _editor.Dispose();
            _space.Dispose();
            _agency.Dispose();
            _editor = null;
        }

        private IEnumerable<string> News => _editor.Sentences.Skip(_count);
        private Avenue FindRoad(string name) => _editor.FindRoads(name).Single();
        private INode<Vector2> FindPoint(string name) => (INode<Vector2>)_editor.Find(name).Single();
        private string Write(IEnumerable<Avenue> roads) =>
            string.Join(" ", roads.Select(road => _editor.GetName(BrushHand.GetLine(road))));
        private string Selected => Write(_hand.Selected);

        private void Point(float x, float y) => _hand.Point(new Detection<Vector2>(new Vector2(x, y)));
        private void PointRoad(string road, float x, float y) => _hand.Point(
            new Detection<Vector2>(new Vector2(x, y), segment: BrushHand.GetLine(FindRoad(road))));
        private void PointAt(string point) =>
            _hand.Point(new Detection<Vector2>(FindPoint(point).Position, FindPoint(point)));
        private void PointLane(string road, int lane)
        {
            var place = new LanePick(FindRoad(road), 20f, FindRoad(road).Lanes[lane]);
            _hand.Point(new Detection<Vector2>(place.Position), RoadHandle.OfLane(place));
        }

        // Over free ground, unless something else was pointed at.
        private ManipulatorResult Drag(
            float startX, float startY, float endX, float endY, SelectType type = SelectType.Clean,
            bool isReleased = true)
        {
            Point(startX, startY);
            Assert.That(_hand.Press(new Vector2(startX, startY)), Is.True);
            _hand.SelectType = type;
            _hand.Drag((new Vector2(startX, startY) + new Vector2(endX, endY)) / 2f);
            _hand.Drag(new Vector2(endX, endY));
            var result = isReleased ? _hand.Release() : ManipulatorResult.None;
            if (isReleased) _hand.SelectType = SelectType.Clean;
            return result;
        }

        private ManipulatorResult DragRoad(string road, Vector2 from, Vector2 way)
        {
            PointRoad(road, from.X, from.Y);
            Assert.That(_hand.Press(from), Is.True);
            _hand.Drag(from + way);
            return _hand.Release();
        }


        // Selecting --------------------
        [Test]
        public void ARectangleSelectsWhatItTouches()
        {
            Begin();
            Assert.That(Drag(50f, -10f, 70f, 10f, isReleased: false), Is.EqualTo(ManipulatorResult.None));
            // Only the last place counts, and nothing is selected before the end.
            Assert.That((_hand.Step, _hand.Handle, _hand.CanClick), Is.EqualTo(
                (TdlStep.SelectRoads, TdlHandle.None, false)));
            Assert.That((Write(_hand.Area.Value.Roads), Selected), Is.EqualTo(("a b", "")));
            Assert.That(_hand.Area.Value.Corners, Is.EqualTo(new Vector2[]
            {
                new(50f, -10f), new(70f, -10f), new(70f, 10f), new(50f, 10f),
            }));
            _hand.Drag(new Vector2(130f, 58f));
            Assert.That(Write(_hand.Area.Value.Roads), Is.EqualTo("a b c d"));
            _hand.Drag(new Vector2(40f, 5f));
            Assert.That(Write(_hand.Area.Value.Roads), Is.EqualTo("a"));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That((Selected, _hand.Step, _hand.Area.HasValue), Is.EqualTo(("a", TdlStep.Idle, false)));
            Assert.That(News, Is.Empty);

            // From another corner, and over nothing.
            Drag(100f, 70f, 90f, -20f);
            Assert.That(Selected, Is.EqualTo("b d"));
            Drag(0f, 20f, 30f, 40f);
            Assert.That(Selected, Is.Empty);
        }

        [Test]
        public void ARectangleAddsAndTakesAway()
        {
            Begin();
            Drag(10f, -10f, 20f, 10f);
            Drag(130f, 10f, 140f, -10f, SelectType.Additional);
            Assert.That(Selected, Is.EqualTo("a c"));
            Drag(-10f, -10f, 200f, 100f, SelectType.Additional);
            Assert.That(Selected, Is.EqualTo("a b c d"));
            Drag(0f, 20f, 30f, 40f, SelectType.Additional);
            Drag(0f, 20f, 30f, 40f, SelectType.Subtractive);
            Assert.That(Selected, Is.EqualTo("a b c d"));
            Drag(50f, -10f, 70f, 100f, SelectType.Subtractive);
            Assert.That(Selected, Is.EqualTo("c"));
            Assert.Throws<ArgumentOutOfRangeException>(() => _hand.SelectType = (SelectType)3);
        }

        [Test]
        public void ARectangleOnlySelectsWhatItEncloses()
        {
            Begin();
            _hand.Selector.IsEnclosing = true;
            Drag(-10f, -10f, 130f, 10f);
            Assert.That(Selected, Is.EqualTo("a b"));
            Drag(-10f, -3f, 130f, 10f);
            Assert.That(Selected, Is.Empty);

            // Turned, the one between the same two corners reaches farther up.
            _hand.Selector.IsEnclosing = false;
            Drag(70f, 40f, 110f, 38f);
            Assert.That(Selected, Is.Empty);
            _hand.Selector.Rotation = 45f;
            Drag(70f, 40f, 110f, 38f);
            Assert.That(Selected, Is.EqualTo("d"));
        }

        [Test]
        public void AClickSelectsARoad()
        {
            Begin();
            // Before the click it is known whether anything would come of it.
            Assert.That((Click("a", 30f, 3f), Selected), Is.EqualTo((TdlClick.Selected, "a")));
            Assert.That((Click("a", 30f, 0f), Click("c", 150f, 0f), Selected), Is.EqualTo(
                (TdlClick.None, TdlClick.Selected, "c")));
            _hand.SelectType = SelectType.Additional;
            Assert.That((Click("a", 30f, 0f), Click("a", 30f, 0f), Selected), Is.EqualTo(
                (TdlClick.Selected, TdlClick.None, "a c")));
            Assert.That((Click(null, 20f, 30f), Selected), Is.EqualTo((TdlClick.None, "a c")));
            _hand.SelectType = SelectType.Subtractive;
            Assert.That((Click("d", 30f, 60f), Click(null, 20f, 30f), Selected), Is.EqualTo(
                (TdlClick.None, TdlClick.None, "a c")));
            Assert.That((Click("a", 30f, 0f), Selected), Is.EqualTo((TdlClick.Selected, "c")));
            _hand.SelectType = SelectType.Clean;
            Drag(10f, -10f, 200f, 10f);
            Assert.That((Click("b", 90f, 0f), Selected), Is.EqualTo((TdlClick.Selected, "b")), "one of several");

            // Beside all roads nothing is meant.
            Assert.That((Click(null, 20f, 30f), Click(null, 20f, 30f), Selected), Is.EqualTo(
                (TdlClick.Selected, TdlClick.None, "")));
            Assert.That(News, Is.Empty);
        }

        private TdlClick Click(string road, float x, float y)
        {
            if (road == null) Point(x, y);
            else PointRoad(road, x, y);
            Assert.That(Write(_hand.PointedRoad == null ? Array.Empty<Avenue>() : new[] { _hand.PointedRoad }),
                Is.EqualTo(road ?? ""));
            // The pointer goes a little on the way, and that is still a click.
            Assert.That(_hand.Press(new Vector2(x, y)), Is.True);
            _hand.Drag(new Vector2(x + 0.4f, y));
            Assert.That((_hand.Area.HasValue, _hand.Release()), Is.EqualTo((false, ManipulatorResult.Clicked)));
            var canClick = _hand.CanClick;
            var click = _hand.Click();
            Assert.That(canClick, Is.EqualTo(click != TdlClick.None));
            return click;
        }

        // Only whole roads are there, whatever part of one the pointer is at. A point is ground.
        [Test]
        public void OnlyRoadsAreTakenHoldOf()
        {
            Begin(Roads + " DEFINE road e FROM (0, 100), (60, 100) WITH two, quadratic((30, 120)) "
                + "DEFINE point free AS (20, 30)");
            var places = new (string Name, Action Point, string Road)[]
            {
                ("ground", () => Point(20f, 40f), ""), ("point", () => PointAt("p2"), ""),
                ("free point", () => PointAt("free"), ""), ("road", () => PointRoad("a", 30f, 0f), "a"),
                ("lane", () => PointLane("d", 0), "d"),
                ("new lane", () => _hand.Point(default, RoadHandle.OfNewLane(FindRoad("d"), true)), "d"),
                ("shoulder", () => _hand.Point(default, RoadHandle.OfShoulder(FindRoad("d"), true)), "d"),
                ("bend", () => _hand.Point(default, RoadHandle.OfBend(FindRoad("e"))), "e"),
            };
            foreach (var (name, point, road) in places)
                foreach (var isDeleting in new[] { false, true })
                {
                    point();
                    // These only mean something in the other mode.
                    (_hand.IsDeleting, _hand.IsClosing, _hand.IsBending) = (isDeleting, true, true);
                    Assert.That(_hand.Handle, Is.EqualTo(road == "" ? TdlHandle.Ground : TdlHandle.Spine), name);
                    Assert.That(_hand.Change, Is.Null, name);
                    Assert.That(Write(_hand.MarkedRoads), Is.EqualTo(isDeleting ? road : ""), name);
                    Assert.That(_hand.Marked, Is.SameAs(isDeleting && road != "" ? FindRoad(road) : null), name);
                    Assert.That(_hand.Press(new Vector2(20f, 30f)), Is.True, name);
                    Assert.That(_hand.Step, Is.EqualTo(
                        road != "" && !isDeleting ? TdlStep.Move : TdlStep.SelectRoads), name);
                    // Another button, and a click of it.
                    Assert.That((_hand.Press(default), _hand.Click()), Is.EqualTo((false, TdlClick.None)), name);
                    Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Clicked), name);
                }
            Assert.That((News.Count(), Selected), Is.EqualTo((0, "")));

            // Without a lane it has no ground, and nothing of it can be selected.
            (_hand.IsDeleting, _hand.IsClosing, _hand.IsBending) = (false, false, false);
            foreach (var lane in FindRoad("d").Lanes.ToArray()) FindRoad("d").RemoveLane(lane);
            _editor.Run("MOVE free BY (0, 1)");
            PointRoad("d", 90f, 60f);
            Assert.That((_hand.Handle, _hand.CanClick, _hand.Press(new Vector2(90f, 60f)), _hand.Step), Is.EqualTo(
                (TdlHandle.Ground, false, true, TdlStep.SelectRoads)));
        }

        [Test]
        public void WhoeverLeavesItOutSelectsNothing()
        {
            Begin();
            foreach (var (jobs, isDeleting, isArea, isMove) in new[]
            {
                (TdlJobs.SelectRoads, false, true, false),
                (TdlJobs.All & ~TdlJobs.SelectRoads, false, false, true),
                (TdlJobs.SelectRoads, true, false, false), (TdlJobs.SelectRoads | TdlJobs.Delete, true, true, true),
                (TdlJobs.Delete, true, false, false),
            })
            {
                (_hand.Jobs, _hand.IsDeleting) = (jobs, isDeleting);
                Point(20f, 30f);
                Assert.That(_hand.Press(new Vector2(20f, 30f)), Is.EqualTo(isArea), $"{jobs}, {isDeleting}");
                _hand.Cancel();
                PointRoad("a", 30f, 0f);
                Assert.That(_hand.Press(new Vector2(30f, 0f)), Is.EqualTo(isMove), $"{jobs}, {isDeleting}");
                _hand.Cancel();
                if (isDeleting) continue;
                var canSelect = jobs.HasFlag(TdlJobs.SelectRoads);
                Assert.That((_hand.CanClick, _hand.Click()), Is.EqualTo(
                    (canSelect, canSelect ? TdlClick.Selected : TdlClick.None)));
                _hand.Cancel();
            }

            // Without colliders there is only the other mode.
            using var other = new TdlManipulator(_editor, BrushHand.TwoWay);
            Assert.That((other.Mode, other.Selector, other.Selected.Count, other.Area.HasValue), Is.EqualTo(
                (TdlMode.Craft, (RoadSelector)null, 0, false)));
            Assert.Throws<InvalidOperationException>(() => other.Mode = TdlMode.Selection);
            Assert.That((other.Mode, other.DropSelected()), Is.EqualTo((TdlMode.Craft, TdlClick.None)));
        }

        // Modes --------------------
        // What is begun in one of them does not go on in the other.
        [Test]
        public void AnotherModeEndsWhatIsBegun([Values] TdlStep step)
        {
            if (step is TdlStep.Construct) return;
            Begin(Roads + " DEFINE road e FROM (0, 100), (60, 100) WITH two, quadratic((30, 120))");
            var before = Describe(_editor);
            if (step is not (TdlStep.SelectRoads or TdlStep.Move)) _hand.Mode = TdlMode.Craft;
            var mode = _hand.Mode;
            if (step == TdlStep.DrawSpine)
            {
                Point(20f, 30f);
                _hand.Click();
            }
            else if (step == TdlStep.SelectLanes)
            {
                PointLane("d", 0);
                _hand.Click();
            }
            else if (step != TdlStep.Idle)
            {
                if (step == TdlStep.Move) PointRoad("a", 30f, 0f);
                else if (step == TdlStep.SelectRoads) Point(20f, 30f);
                else _hand.Point(default, step == TdlStep.ModifyShoulder
                    ? RoadHandle.OfShoulder(FindRoad("d"), true) : RoadHandle.OfBend(FindRoad("e")));
                _hand.Press(new Vector2(20f, 30f));
                _hand.Drag(new Vector2(25f, 35f));
            }
            Assert.That(_hand.Step, Is.EqualTo(step));

            _hand.Mode = mode;
            Assert.That(_hand.Step, Is.EqualTo(step), "it is the same one");
            _hand.Mode = mode == TdlMode.Craft ? TdlMode.Selection : TdlMode.Craft;
            Assert.That((_hand.Step, _hand.Release(), _hand.Next.HasValue, _hand.Lanes, Selected), Is.EqualTo(
                (TdlStep.Idle, ManipulatorResult.None, false, (LanePick)null, "")));
            Assert.That((Describe(_editor), News.Count()), Is.EqualTo((before, 0)));
            // The next thing can begin at once.
            Point(20f, 30f);
            Assert.That((_hand.Handle, _hand.CanClick), Is.EqualTo((TdlHandle.Ground, mode != TdlMode.Craft)));
            Assert.That(_hand.Press(new Vector2(20f, 30f)), Is.EqualTo(mode == TdlMode.Craft));
        }

        // Nothing is selected there, and a drag that takes hold of nothing means nothing.
        [Test]
        public void NothingIsSelectedInCraft()
        {
            Begin();
            Drag(-10f, -10f, 170f, 70f);
            Assert.That(Selected, Is.EqualTo("a b c d"));
            _hand.Mode = TdlMode.Craft;
            Assert.That((Selected, _hand.PointedRoad, _hand.DropSelected()), Is.EqualTo(
                ("", (Avenue)null, TdlClick.None)));
            foreach (var isDeleting in new[] { false, true })
            {
                _hand.IsDeleting = isDeleting;
                Point(20f, 30f);
                Assert.That(_hand.Press(new Vector2(20f, 30f)), Is.False);
                PointLane("d", 0);
                Assert.That(_hand.Press(new Vector2(20f, 60f)), Is.False);
            }

            // What someone else selects does not come along either.
            _hand.Selection.Select(new[] { "a", "b" }.SelectMany(name => _colliders.Find(FindRoad(name))));
            PointRoad("a", 30f, 0f);
            Assert.That(Write(_hand.MarkedRoads), Is.EqualTo("a"));
            _hand.IsDeleting = false;
            DragRoad("a", new Vector2(30f, 0f), new Vector2(0f, -10f));
            Assert.That(News.Last(), Is.EqualTo("MOVE a BY (0, -10)"));
            Assert.Throws<ArgumentOutOfRangeException>(() => _hand.Mode = (TdlMode)2);
        }

        // Moving --------------------
        [Test]
        public void SelectedRoadsMoveTogether()
        {
            Begin();
            Drag(10f, -10f, 70f, 10f);
            Assert.That(Selected, Is.EqualTo("a b"));
            PointRoad("b", 90f, 0f);
            _hand.Press(new Vector2(90f, 0f));
            _hand.Drag(new Vector2(92f, -20f));
            Assert.That(_hand.Mover.Dragged, Is.EquivalentTo(
                new[] { FindRoad("a"), FindRoad("b") }.Select(BrushHand.GetLine)));
            Assert.That(_hand.Mover.Target - _hand.Mover.Origin, Is.EqualTo(new Vector2(2f, -20f)));
            // They are there already, with the next one.
            Assert.That((FindPoint("p1").Position, News.Count()), Is.EqualTo((new Vector2(2f, -20f), 0)));
            var dragged = Describe(_editor);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(Describe(_editor), Is.EqualTo(dragged));

            // One text, and the next road only follows with the end that it has in common.
            Assert.That(News, Is.EqualTo(new[] { "MOVE a, b BY (2, -20)" }));
            Assert.That(new[] { "p1", "p2", "p3", "p4" }.Select(name => FindPoint(name).Position), Is.EqualTo(
                new Vector2[] { new(2f, -20f), new(62f, -20f), new(122f, -20f), new(180f, 0f) }));
            Assert.That(Selected, Is.EqualTo("a b"));
            // They are found where they are now.
            Drag(10f, -10f, 70f, 10f);
            Assert.That(Selected, Is.Empty);
            Drag(10f, -30f, 70f, -10f);
            Assert.That(Selected, Is.EqualTo("a b"));
            _editor.Undo();
            Assert.That((Selected, FindPoint("p1").Position), Is.EqualTo(("a b", Vector2.Zero)));
            CheckSentences(_editor);
        }

        // One that is not selected goes alone, and is the selected one from then on.
        [Test]
        public void AnotherRoadMovesAlone()
        {
            Begin();
            Drag(10f, -10f, 70f, 10f);
            PointRoad("d", 90f, 60f);
            _hand.Press(new Vector2(90f, 60f));
            Assert.That(Selected, Is.EqualTo("a b"), "it can still be a click");
            _hand.Drag(new Vector2(90f, 70f));
            Assert.That((Selected, _hand.Mover.Dragged.Count), Is.EqualTo(("d", 1)));
            // Another button means nothing meanwhile, wherever it is pressed.
            PointRoad("a", 30f, 0f);
            Assert.That(_hand.Press(new Vector2(30f, 0f)), Is.False);
            _hand.Drag(new Vector2(90f, 70f));
            Assert.That(Selected, Is.EqualTo("d"));
            Assert.That((_hand.Release(), News.Last(), Selected), Is.EqualTo(
                (ManipulatorResult.Dragged, "MOVE d BY (0, 10)", "d")));

            // Not even after they have moved together.
            Drag(70f, 80f, 130f, -20f);
            DragRoad("d", new Vector2(90f, 70f), new Vector2(0f, 10f));
            Assert.That((News.Last(), Selected), Is.EqualTo(("MOVE b, c, d BY (0, 10)", "b c d")));
            _hand.Cancel();
            DragRoad("d", new Vector2(90f, 80f), new Vector2(0f, 10f));
            Assert.That((News.Last(), Selected), Is.EqualTo(("MOVE d BY (0, 10)", "d")));
        }

        [Test]
        public void SelectedRoadsStayWhereTheyDoNotFit()
        {
            Begin();
            Drag(10f, -10f, 70f, 10f);
            var before = Describe(_editor);
            // The next one would turn back over them.
            Assert.That(DragRoad("a", new Vector2(30f, 0f), new Vector2(100f, 0f)), Is.EqualTo(
                ManipulatorResult.Canceled));
            Assert.That((Describe(_editor), Selected, News.Count()), Is.EqualTo((before, "a b", 0)));

            // A branch only moves together with the road that it is on.
            _editor.Run("DEFINE point q ON d AT 180 SIDE 4.5 DEFINE road e FROM q, (240, 30) WITH one");
            _hand.Selection.Select(_colliders.Find(FindRoad("e")));
            Assert.That(DragRoad("e", new Vector2(220f, 40f), new Vector2(0f, 9f)), Is.EqualTo(
                ManipulatorResult.Canceled));
            _hand.Selection.Select(_colliders.Find(FindRoad("d")), SelectType.Additional);
            Assert.That(DragRoad("e", new Vector2(220f, 40f), new Vector2(0f, 9f)), Is.EqualTo(
                ManipulatorResult.Dragged), _hand.Mover.Refusal);
            Assert.That(News.Last(), Is.EqualTo("MOVE d, e BY (0, 9)"));
        }

        // Of the one that is held, also in steps of 45 degrees.
        [Test]
        public void SelectedRoadsKeepTheSlope()
        {
            Begin("DEFINE road a FROM (0, 0), (60, 30) WITH two DEFINE road b FROM p2, (120, 30) WITH two");
            Drag(-10f, -10f, 200f, 100f);
            foreach (var (road, start, expected) in new[]
            {
                ("a", new Vector2(30f, 15f), new Vector2(9f, -3f)), ("b", new Vector2(90f, 30f), new Vector2(10f, 0f)),
            })
            {
                PointRoad(road, start.X, start.Y);
                _hand.Press(start);
                _hand.Drag(start + Vector2.One);
                Assert.That(_hand.Mover.Dragged, Has.Count.EqualTo(2));
                var way = _hand.Align(start + new Vector2(10f, 0f)).Value - start;
                Assert.That(Vector2.Distance(way, expected), Is.LessThan(0.001f), road);
                _hand.Cancel();
            }
        }

        // Deleting --------------------
        [Test]
        public void SelectedRoadsAreDeletedTogether([Values("click", "lane", "key")] string gesture)
        {
            Begin();
            var before = Describe(_editor);
            Drag(70f, 70f, 130f, -10f);
            Assert.That(Selected, Is.EqualTo("b c d"));
            if (gesture == "click") PointRoad("c", 150f, 0f);
            else if (gesture == "lane") PointLane("d", 1);
            if (gesture == "key")
            {
                Assert.That((_hand.DropSelected(), _hand.DropSelected()), Is.EqualTo(
                    (TdlClick.Dropped, TdlClick.None)));
            }
            else
            {
                Assert.That(_hand.MarkedRoads, Is.EqualTo(Array.Empty<Avenue>()));
                _hand.IsDeleting = true;
                Assert.That((Write(_hand.MarkedRoads), _hand.Marked), Is.EqualTo(
                    ("b c d", (object)FindRoad(gesture == "click" ? "c" : "d"))));
                Assert.That((_hand.CanClick, _hand.Click()), Is.EqualTo((true, TdlClick.Dropped)));
            }

            // The point that the first road still needs stays.
            Assert.That(News, Is.EqualTo(new[] { "DROP b, c, d, p3, p4, p5, p6" }));
            Assert.That((Write(_editor.Roads), Selected, _hand.Step), Is.EqualTo(("a", "", TdlStep.Idle)));
            CheckSentences(_editor);
            _editor.Undo();
            Assert.That((Describe(_editor), Selected), Is.EqualTo((before, "")));
        }

        // Any other one goes alone, and the selection stays.
        [Test]
        public void OnlyASelectedRoadTakesTheOthersAlong()
        {
            Begin();
            Drag(10f, -10f, 70f, 10f);
            _hand.IsDeleting = true;
            PointRoad("c", 150f, 0f);
            Assert.That((Write(_hand.MarkedRoads), _hand.Click()), Is.EqualTo(("c", TdlClick.Dropped)));
            Assert.That((News.Last(), Selected), Is.EqualTo(("DROP c, p4", "a b")));
            Point(20f, 30f);
            Assert.That((_hand.CanClick, _hand.Click(), Selected), Is.EqualTo((false, TdlClick.None, "a b")));

            // The key counts when the rectangle ends.
            Drag(-10f, -10f, 30f, 10f, isReleased: false);
            _hand.IsDeleting = false;
            Assert.That((_hand.MarkedRoads.Count, _hand.Release(), Selected), Is.EqualTo(
                (0, ManipulatorResult.Dragged, "a")));
        }

        [Test]
        public void ARectangleDeletesAtOnce()
        {
            Begin(Roads + " DEFINE point q ON d AT 180 SIDE 4.5 DEFINE road e FROM q, (240, 30) WITH one");
            Drag(10f, -10f, 20f, 10f);
            _hand.IsDeleting = true;
            Drag(70f, -10f, 130f, 10f, isReleased: false);
            Assert.That((Write(_hand.MarkedRoads), Selected, News.Count()), Is.EqualTo(("b c", "a", 0)));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That((News.Single(), Selected), Is.EqualTo(("DROP b, c, p3, p4", "a")), "the selection stays");

            // Nothing lies there, and then a road that another one has branched off, and at last both of them.
            Assert.That((Drag(0f, 20f, 30f, 40f), News.Count()), Is.EqualTo((ManipulatorResult.Dragged, 1)));
            Drag(80f, 40f, 90f, 80f);
            Assert.That(News.Last(), Does.StartWith("SINGLE DROP d, p5, p6"));
            Assert.That(Write(_editor.Roads), Is.EqualTo("a e"));
            CheckSentences(_editor);
            _editor.Undo();
            Drag(80f, 80f, 230f, 20f);
            Assert.That(News.Last(), Is.EqualTo("DROP d, e, p5, p6, q, p7"));
            Assert.That(Write(_editor.Roads), Is.EqualTo("a"));
            CheckSentences(_editor);

            // What has left the rectangle in the meantime stays.
            _editor.Undo();
            Drag(-10f, -10f, 30f, 70f, isReleased: false);
            Assert.That(Write(_hand.MarkedRoads), Is.EqualTo("a d"));
            _editor.Run("MOVE d BY (0, 100)");
            Assert.That((_hand.Release(), News.Last()), Is.EqualTo((ManipulatorResult.Dragged, "DROP a, p1, p2")));
        }

        [Test]
        public void WhatCannotBeDeletedStays()
        {
            Begin();
            var point = (Node)FindPoint("p1");
            point.IsLocked = true;
            var before = Describe(_editor);
            Drag(10f, -10f, 20f, 70f);
            Assert.That((_hand.DropSelected(), _hand.Refusal != null), Is.EqualTo((TdlClick.Refused, true)));
            _hand.IsDeleting = true;
            Assert.That((Drag(10f, -10f, 20f, 70f), _hand.Refusal != null), Is.EqualTo(
                (ManipulatorResult.Canceled, true)));
            Assert.That((Describe(_editor), Selected, _hand.Step), Is.EqualTo((before, "a d", TdlStep.Idle)));
            point.IsLocked = false;
        }

        // Junctions --------------------
        // A corner, and a crossing of three roads.
        private const string Corners = "DEFINE road a FROM (0, 0), (60, 0) WITH two DEFINE road b FROM p2, (60, 60) "
            + "WITH two DEFINE road c FROM p3, (120, 60) WITH two DEFINE road d FROM p3, (60, 120) WITH two";
        private string SelectedPoints => string.Join(" ", _hand.SelectedJunctions
            .Select(junction => _editor.GetName(_editor.FindPoints(junction)[0])).OrderBy(name => name));

        [Test]
        public void AClickSelectsAJunction()
        {
            Begin(Corners);
            var changes = new[]
            {
                ("p2", SelectType.Clean, TdlClick.Selected, "", "p2"),
                ("p2", SelectType.Clean, TdlClick.None, "", "p2"),
                ("p3", SelectType.Additional, TdlClick.Selected, "", "p2 p3"),
                ("a", SelectType.Additional, TdlClick.Selected, "a", "p2 p3"),
                ("p2", SelectType.Subtractive, TdlClick.Selected, "a", "p3"),
                ("p2", SelectType.Subtractive, TdlClick.None, "a", "p3"),
                ("p3", SelectType.Clean, TdlClick.Selected, "", "p3"),
                ("a", SelectType.Clean, TdlClick.Selected, "a", ""),
                ("p2", SelectType.Additional, TdlClick.Selected, "a", "p2"),
                // The end of a road is only ground.
                ("p1", SelectType.Clean, TdlClick.Selected, "", ""),
            };
            foreach (var (thing, type, click, roads, points) in changes)
            {
                if (thing == "a") PointRoad("a", 30f, 0f);
                else PointAt(thing);
                _hand.SelectType = type;
                Assert.That(_hand.PointedJunction != null, Is.EqualTo(thing is "p2" or "p3"), thing);
                Assert.That((_hand.CanClick, _hand.Click(), Selected, SelectedPoints), Is.EqualTo(
                    (click != TdlClick.None, click, roads, points)), $"{thing}, {type}");
            }
            Assert.That(News, Is.Empty);
        }

        [Test]
        public void ASelectedJunctionIsLetGoOf([Values("cancel", "mode", "ground", "rectangle", "drag")] string way)
        {
            Begin(Corners);
            PointAt("p2");
            _hand.Click();
            if (way == "cancel") _hand.Cancel();
            else if (way == "mode") _hand.Mode = TdlMode.Craft;
            else if (way == "rectangle") Drag(10f, -10f, 20f, 10f);
            else if (way == "drag") DragRoad("d", new Vector2(60f, 90f), new Vector2(5f, 0f));
            else
            {
                Point(20f, 40f);
                _hand.Click();
            }
            Assert.That(SelectedPoints, Is.Empty);
        }

        // It is another one after each change, but lies at the same point.
        [Test]
        public void ASelectedJunctionStaysWhenItsRoadsChange()
        {
            Begin(Corners);
            PointAt("p2");
            _hand.Click();
            _editor.Run("MOVE p2 TO (70, 0)");
            Assert.That(SelectedPoints, Is.EqualTo("p2"));
            _editor.Run("SINGLE DROP p2");
            Assert.That(SelectedPoints, Is.Empty);
            _editor.Undo();
            Assert.That((SelectedPoints, _editor.Junctions.Count), Is.EqualTo(("", 2)));
        }

        [Test]
        public void AJunctionIsDeletedWithoutItsRoads([Values("click", "key")] string gesture)
        {
            Begin(Corners);
            var before = Describe(_editor);
            PointAt("p2");
            if (gesture == "key") _hand.Click();
            else
            {
                _hand.IsDeleting = true;
                Assert.That((_hand.Marked, _hand.MarkedJunctions.Count, _hand.MarkedRoads.Count, _hand.CanClick),
                    Is.EqualTo(((object)_hand.PointedJunction, 1, 0, true)));
            }
            Assert.That(gesture == "key" ? _hand.DropSelected() : _hand.Click(), Is.EqualTo(TdlClick.Dropped));
            // The new ends of both roads are told behind it.
            Assert.That(News.Single(), Is.EqualTo("SINGLE DROP p2  -- p6, p7"));
            Assert.That((Write(_editor.Roads), _editor.Junctions.Count, SelectedPoints), Is.EqualTo(("a b c d", 1, "")));
            CheckSentences(_editor);
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(before));
        }

        // All of it is one Undo. A Junction that has no roads left between which it would lie is gone anyway.
        [Test]
        public void SelectedJunctionsAndRoadsAreDeletedTogether([Values("road", "junction", "key")] string gesture)
        {
            foreach (var (road, text) in new[]
            {
                ("a", "DROP a, p1 SINGLE DROP p3  -- p6, p7, p8"), ("d", "DROP d, p5 SINGLE DROP p2, p3  -- p6, p7, p8, p9"),
            })
            {
                Begin(Corners);
                var before = Describe(_editor);
                PointRoad(road, road == "a" ? 30f : 60f, road == "a" ? 0f : 90f);
                _hand.Click();
                _hand.SelectType = SelectType.Additional;
                foreach (var point in new[] { "p2", "p3" })
                {
                    PointAt(point);
                    _hand.Click();
                }
                if (gesture == "road") PointRoad(road, road == "a" ? 30f : 60f, road == "a" ? 0f : 90f);
                _hand.IsDeleting = gesture != "key";
                Assert.That((_hand.MarkedRoads.Count, _hand.MarkedJunctions.Count), Is.EqualTo(
                    gesture == "key" ? (0, 0) : (1, 2)));
                Assert.That(gesture == "key" ? _hand.DropSelected() : _hand.Click(), Is.EqualTo(TdlClick.Dropped),
                    _hand.Refusal);
                Assert.That(string.Join(" ", News), Is.EqualTo(text));
                Assert.That((_editor.Roads.Count, _editor.Junctions.Count, SelectedPoints), Is.EqualTo((3, 0, "")));
                CheckSentences(_editor);
                _editor.Undo();
                Assert.That(Describe(_editor), Is.EqualTo(before));
                TearDown();
            }
        }

        // Letting go --------------------
        [Test]
        public void ACancelEndsTheRectangleFirst()
        {
            Begin();
            Drag(10f, -10f, 20f, 10f);
            Drag(100f, 10f, 200f, -10f, isReleased: false);
            _hand.Cancel();
            Assert.That((_hand.Step, _hand.Area.HasValue, Selected, _hand.Release()), Is.EqualTo(
                (TdlStep.Idle, false, "a", ManipulatorResult.None)));
            PointRoad("a", 30f, 0f);
            _hand.Press(new Vector2(30f, 0f));
            _hand.Drag(new Vector2(30f, 20f));
            _hand.Cancel();
            Assert.That((Selected, News.Count()), Is.EqualTo(("a", 0)));
            _hand.Cancel();
            Assert.That(Selected, Is.Empty);
        }

        // Texts of someone else, and a selection of someone else.
        [Test]
        public void TheSelectionFollowsTheRoads()
        {
            Begin();
            var changes = new List<(int Added, int Removed)>();
            _hand.Selection.Changed += change => changes.Add((change.Added.Count, change.Removed.Count));
            _hand.Selection.Select(new[] { "a", "c" }.SelectMany(name => _colliders.Find(FindRoad(name))));
            _editor.Run("MOVE a BY (0, -10)");
            Assert.That(Selected, Is.EqualTo("a c"));
            _editor.Run("DROP a");
            Assert.That(Selected, Is.EqualTo("c"));
            Drag(100f, 10f, 200f, -10f);
            Assert.That(changes, Is.EqualTo(new[] { (2, 0), (0, 1), (1, 0) }));

            // A text can also come while the rectangle is dragged.
            Drag(70f, 10f, 200f, -20f, isReleased: false);
            _editor.Run("DROP b");
            Assert.That(Write(_hand.Area.Value.Roads), Is.EqualTo("c"));
            Assert.That((_hand.Release(), Selected), Is.EqualTo((ManipulatorResult.Dragged, "c")));
            _hand.Dispose();
            Assert.That((_hand.Selection.IsDisposed, _colliders.Find(FindRoad("c")).Count), Is.EqualTo((true, 1)));
        }
    }
}
