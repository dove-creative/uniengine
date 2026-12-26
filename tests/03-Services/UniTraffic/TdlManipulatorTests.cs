using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.TdlFixture;
using StateNode = BlackThunder.UniEngine.StateMachines.Usm.Node;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    // What a click and a drag do at each place, from what they take hold of to what they make.
    [TestFixture, Category("UniTraffic"), Category("TdlManipulator")]
    public class TdlManipulatorTests
    {
        // Two lanes each way from p1 to p2.
        private const string Road = "DEFINE road a FROM (0, 0), (100, 0) WITH four";

        private TdlEditor _editor;
        private TdlManipulator _hand;
        private int _count;


        // Content --------------------
        private IEnumerable<string> News => _editor.Sentences.Skip(_count);

        private void Begin(string text = "")
        {
            _editor = CreateEditor(text);
            _hand = new TdlManipulator(_editor, BrushHand.TwoWay);
            _hand.Mover.DragDistance = 0.5f;
            _count = _editor.Sentences.Count;
        }

        [TearDown]
        public void TearDown()
        {
            _hand?.Dispose();
            _editor?.Dispose();
            (_hand, _editor) = (null, null);
        }

        private Avenue FindRoad(string name) => _editor.FindRoads(name).Single();
        private INode<Vector2> FindPoint(string name) => (INode<Vector2>)_editor.Find(name).Single();

        private TdlClick Click(float x, float y) => Click(new Detection<Vector2>(new Vector2(x, y)));
        // At a point, or beside a line.
        private TdlClick Click(string name, float x = 0f, float y = 0f) =>
            Click(_editor.Find(name).Single() is Segment line
                ? new Detection<Vector2>(new Vector2(x, y), segment: line)
                : new Detection<Vector2>(FindPoint(name).Position, FindPoint(name)));
        private TdlClick Click(Detection<Vector2> detection, RoadHandle handle = null)
        {
            _hand.Point(detection, handle);
            // What would be done is known before the click.
            var (canClick, count) = (_hand.CanClick, _editor.Sentences.Count);
            var click = _hand.Click();
            Assert.That(click is TdlClick.None or TdlClick.Refused, Is.EqualTo(!canClick));
            Assert.That(_editor.Sentences.Count > count, Is.EqualTo(click >= TdlClick.Drawn
                || click == TdlClick.Started && detection.Node == null));
            return click;
        }

        // One lane, counted from the left.
        private TdlClick ClickLane(string road, float along, int lane)
        {
            var place = FindLane(road, along, lane);
            return Click(new Detection<Vector2>(place.Position), RoadHandle.OfLane(place));
        }

        private void PointLane(string road, float along, int lane)
        {
            var place = FindLane(road, along, lane);
            _hand.Point(new Detection<Vector2>(place.Position), RoadHandle.OfLane(place));
        }

        private LanePick FindLane(string road, float along, int lane) =>
            new(FindRoad(road), along, FindRoad(road).Lanes[lane]);

        private TdlClick ClickNewLane(string road, bool isRight) =>
            Click(default, RoadHandle.OfNewLane(FindRoad(road), isRight));

        // The edge on one side, pulled away from the Spine.
        private ManipulatorResult Pull(string road, bool isRight, float way, bool isReleased = true)
        {
            var avenue = FindRoad(road);
            var start = avenue.Spine.GetPosition((3f, 0f));
            var right = TrafficFixture.GetRight(avenue.Spine.GetDirection(0f));
            _hand.Point(new Detection<Vector2>(start), RoadHandle.OfShoulder(avenue, isRight));
            Assert.That(_hand.Press(start), Is.True);
            foreach (var part in new[] { 2f, 1f }) _hand.Drag(start + right * (isRight ? way : -way) * part);
            return isReleased ? _hand.Release() : ManipulatorResult.None;
        }

        private static string Write(Template template) => template.ToString();
        private string WriteRoad(string road) => BrushHand.GetLine(FindRoad(road)) is RoadLine line
            ? Write(line.GetTemplate()) : null;

        private bool Press(string point)
        {
            _hand.Point(new Detection<Vector2>(FindPoint(point).Position, FindPoint(point)));
            return _hand.Press(FindPoint(point).Position);
        }

        private bool PressRoad(string road, Vector2 place)
        {
            _hand.Point(new Detection<Vector2>(place, segment: BrushHand.GetLine(FindRoad(road))));
            return _hand.Press(place);
        }


        // Machine --------------------
        // It is the tree of the diagram, in which three nodes come to the same one that draws.
        [Test]
        public void TheStatesAreThoseOfTheDiagram()
        {
            Begin();
            var nodes = new List<StateNode>();
            const string create = "Create/MatrixTransitioner(Draw Spine, Construct/Selector(Joint, Normal))";
            Assert.That(Write(_hand.Root), Is.EqualTo("Select/DirectTransitioner(Build/Selector("
                + $"From Ground/MatrixTransitioner({create}), From Spine/MatrixTransitioner({create}), "
                + $"From Lanes/MatrixTransitioner(Select Lanes, {create})), "
                + "Modify/Selector(Add Lane, Delete Lane, Modify Shoulder), Move, Delete)"));
            Assert.That(nodes.Distinct().GroupBy(node => node.Id).Select(group => group.Count()), Is.All.EqualTo(1));

            string Write(StateNode node)
            {
                nodes.Add(node);
                return node.Children.Count == 0 ? node.Id : $"{node.Id}/{node.Transitioner.GetType().Name}("
                    + string.Join(", ", node.Children.Cast<StateNode>().Select(Write)) + ")";
            }
        }

        // Whoever leaves out a job gets none of its gestures, and all others as before.
        [Test]
        public void OnlyTheJobsThatAreWantedAreDone([Values(
            TdlJobs.None, TdlJobs.Build, TdlJobs.Modify, TdlJobs.Move, TdlJobs.Delete, TdlJobs.All)] TdlJobs jobs)
        {
            foreach (var job in new[] { TdlJobs.Build, TdlJobs.Modify, TdlJobs.Move, TdlJobs.Delete })
            {
                var isWanted = jobs.HasFlag(job);
                Begin(Road + " DEFINE road b FROM (0, 60), (90, 60) WITH four");
                _hand.Jobs = jobs;
                if (job == TdlJobs.Build)
                {
                    Assert.That(Click(10f, 40f), Is.EqualTo(isWanted ? TdlClick.Started : TdlClick.None));
                    _hand.Cancel();
                    Assert.That(ClickLane("a", 50f, 3), Is.EqualTo(isWanted ? TdlClick.Selected : TdlClick.None));
                }
                else if (job == TdlJobs.Modify)
                {
                    Assert.That(ClickNewLane("a", true), Is.EqualTo(isWanted ? TdlClick.Added : TdlClick.None));
                    _hand.Point(default, RoadHandle.OfShoulder(FindRoad("a"), true));
                    Assert.That(_hand.Press(Vector2.Zero), Is.EqualTo(isWanted));
                    _hand.Cancel();
                    _hand.IsDeleting = true;
                    Assert.That(ClickLane("a", 50f, 3), Is.EqualTo(isWanted ? TdlClick.Dropped : TdlClick.None));
                }
                else if (job == TdlJobs.Move)
                    Assert.That((Press("p1"), _hand.Step), Is.EqualTo(
                        (isWanted, isWanted ? TdlStep.Move : TdlStep.Select)));
                else
                {
                    _hand.IsDeleting = true;
                    Assert.That(Click("a", 50f), Is.EqualTo(isWanted ? TdlClick.Dropped : TdlClick.None));
                }
                TearDown();
            }
        }

        [Test]
        public void ACancelTakesBackWhatIsBegun()
        {
            foreach (var step in new[]
            {
                TdlStep.Select, TdlStep.DrawSpine, TdlStep.SelectLanes, TdlStep.ModifyShoulder, TdlStep.Move,
            })
            {
                Begin(Road);
                if (step == TdlStep.DrawSpine) Click(10f, 40f);
                else if (step == TdlStep.SelectLanes) ClickLane("a", 50f, 3);
                else if (step == TdlStep.ModifyShoulder) Pull("a", true, 2f, isReleased: false);
                else if (step == TdlStep.Move)
                {
                    Assert.That(Press("p1"), Is.True);
                    _hand.Drag(new Vector2(0f, 20f));
                }
                Assert.That(_hand.Step, Is.EqualTo(step));

                _hand.Cancel();
                Assert.That(_hand.Step, Is.EqualTo(TdlStep.Select));
                // The place where the pointer still is can be asked for at once.
                if (step == TdlStep.DrawSpine) Assert.That(_hand.CanClick, Is.True);
                Assert.That((_hand.Lanes, _hand.Next.HasValue), Is.EqualTo(((LanePick)null, false)));
                Assert.That(_hand.Mover.State, Is.EqualTo(ManipulatorState.Idle));
                Assert.That((FindPoint("p1").Position, _hand.Release()), Is.EqualTo(
                    (Vector2.Zero, ManipulatorResult.None)));
                Assert.That(News, Is.Empty);
                // The next thing can begin at once.
                Assert.That(Click(10f, 40f), Is.EqualTo(TdlClick.Started));
                TearDown();
            }
        }

        // What lies under the pointer decides, and nothing else, as long as nothing is begun.
        [Test]
        public void ThePlaceDecidesWhatIsDone()
        {
            Begin(Road + " DEFINE point free AS (50, 60)");
            var road = FindRoad("a");
            Assert.That(FindHandle(new Detection<Vector2>(new Vector2(10f, 40f))), Is.EqualTo(TdlHandle.Ground));
            Assert.That(FindHandle(new Detection<Vector2>(new Vector2(50f, 60f), FindPoint("free"))),
                Is.EqualTo(TdlHandle.Ground));
            Assert.That(FindHandle(new Detection<Vector2>(new Vector2(100f, 0f), FindPoint("p2"))),
                Is.EqualTo(TdlHandle.Spine));
            var spine = new Detection<Vector2>(new Vector2(50f, 0f), segment: BrushHand.GetLine(road));
            Assert.That(FindHandle(spine), Is.EqualTo(TdlHandle.Spine));
            var handles = new[]
            {
                RoadHandle.OfLane(new LanePick(road, 50f, road.Lanes[3])), RoadHandle.OfNewLane(road, true),
                RoadHandle.OfShoulder(road, false),
            };
            foreach (var handle in handles) Assert.That(FindHandle(spine, handle), Is.EqualTo(handle.Kind));

            // While a road is drawn there is only a place where it can end.
            Click(50f, 100f);
            foreach (var handle in handles) Assert.That(FindHandle(spine, handle), Is.EqualTo(TdlHandle.None));
            Assert.That(Click(spine, handles[0]), Is.EqualTo(TdlClick.Joined));
            // The first half is still the road that they are at.
            Assert.That(_hand.Handle, Is.EqualTo(TdlHandle.Spine));
            Assert.That(FindHandle(spine, handles[1]), Is.EqualTo(TdlHandle.NewLane));
            _editor.Run("DROP a");
            Assert.That(_hand.Handle, Is.EqualTo(TdlHandle.Spine), "the other half ends there");
            var rest = _editor.Roads.Select(each => _editor.GetName(BrushHand.GetLine(each))).ToArray();
            _editor.Run($"DROP {string.Join(", ", rest)}");
            Assert.That(_hand.Handle, Is.EqualTo(TdlHandle.Ground));

            // Also in the middle of the one that goes.
            Assert.That(_editor.Undo(), Is.True);
            Assert.That(FindHandle(new Detection<Vector2>(new Vector2(75f, 0f), segment: BrushHand.GetLine(
                _editor.Roads.Single(each => each.Spine.GetPosition((0f, 0f)).X > 50f)))), Is.EqualTo(TdlHandle.Spine));
            _editor.Run($"DROP {string.Join(", ", rest)}");
            Assert.That(_hand.Handle, Is.EqualTo(TdlHandle.Ground));

            TdlHandle FindHandle(Detection<Vector2> detection, RoadHandle handle = null)
            {
                _hand.Point(detection, handle);
                return _hand.Handle;
            }
        }

        // From the ground and from a road --------------------
        [Test]
        public void RoadsAreDrawnFromPointToPoint()
        {
            Begin();
            Assert.That(Click(0f, 0f), Is.EqualTo(TdlClick.Started));
            Assert.That(_hand.Next, Is.EqualTo((Vector2.Zero, BrushHand.TwoWay)));
            Assert.That(Click(60f, 0f), Is.EqualTo(TdlClick.Drawn));
            _hand.Template = BrushHand.Wide;
            Assert.That(Click(90f, 40f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(_hand.Step, Is.EqualTo(TdlStep.DrawSpine));
            Assert.That(_hand.Next, Is.EqualTo((new Vector2(90f, 40f), BrushHand.Wide)));
            Assert.That(News, Is.EqualTo(new[]
            {
                "DEFINE point p1 AS (0, 0)",
                "DEFINE point p2 AS (60, 0)", "DEFINE template t1 AS (-1.5b, 1.5f) WIDTH 3 SHOULDER 1",
                "DEFINE road r1 FROM p1, p2 WITH t1",
                "DEFINE point p3 AS (90, 40)", "DEFINE template t2 AS (-4.5b, -1.5b, 1.5f, 4.5f) WIDTH 3 SHOULDER 1",
                "DEFINE road r2 FROM p2, p3 WITH t2",
            }));
            CheckSentences(_editor);
        }

        // Joint comes first, and Normal takes all that is left.
        [TestCase("the ground", TdlClick.Drawn)]
        [TestCase("a free point", TdlClick.Drawn)]
        [TestCase("a line without lanes", TdlClick.Drawn)]
        [TestCase("the end of a road", TdlClick.Joined)]
        [TestCase("the middle of a road", TdlClick.Joined)]
        [TestCase("a Junction", TdlClick.Joined)]
        public void ARoadEndsAtAnotherOne(string place, TdlClick expected)
        {
            Begin(Road + " DEFINE road b FROM (200, 0), (300, 0), (300, 80) WITH two "
                + "DEFINE point free AS (50, 60) DEFINE line guide FROM (0, 90), (100, 90)");
            Assert.That(Click(150f, 140f), Is.EqualTo(TdlClick.Started));
            var roads = _editor.Roads.Count;
            var click = place switch
            {
                "the ground" => Click(200f, 60f),
                "a free point" => Click("free"),
                "a line without lanes" => Click("guide", 60f, 90f),
                "the end of a road" => Click("p2"),
                "the middle of a road" => Click("a", 50f, 3f),
                _ => Click("p4"),
            };

            Assert.That(click, Is.EqualTo(expected));
            Assert.That(_hand.Step, Is.EqualTo(
                expected == TdlClick.Joined ? TdlStep.Select : TdlStep.DrawSpine));
            Assert.That(_editor.Roads.Count, Is.EqualTo(roads + (place == "the middle of a road" ? 2 : 1)));
            // The next click goes on from the end, or starts somewhere else.
            var next = (_hand.Next?.Start ?? new Vector2(230f, 150f)) - new Vector2(60f, 20f);
            Assert.That(_hand.Next.HasValue, Is.EqualTo(expected == TdlClick.Drawn));
            Assert.That(
                Click(next.X, next.Y), Is.EqualTo(expected == TdlClick.Drawn ? TdlClick.Drawn : TdlClick.Started));
            CheckSentences(_editor);
        }

        [Test]
        public void ARefusedClickChangesNothing()
        {
            Begin(Road);
            // Too near to the end to split the road there.
            Assert.That(Click("a", 0.4f, 1f), Is.EqualTo(TdlClick.Refused));
            Click(50f, 60f);
            var (before, count) = (Describe(_editor), News.Count());
            // The same place, too near, and in the middle of the road without a way to turn.
            foreach (var (x, y) in new[] { (50f, 60f), (50.5f, 60f) })
                Assert.That(Click(x, y), Is.EqualTo(TdlClick.Refused));
            Assert.That(Click("a", 99.5f, 0f), Is.EqualTo(TdlClick.Refused));
            Assert.That((Describe(_editor), News.Count()), Is.EqualTo((before, count)));
            Assert.That(_hand.Next?.Start, Is.EqualTo(new Vector2(50f, 60f)));
            Assert.That(Click(50f, 100f), Is.EqualTo(TdlClick.Drawn));
        }

        // As if the road that is there went on: with its lanes in their directions, seen from either end of it.
        [TestCase("p2", 160f, 10f, "(-1.5f, 1.5f, 4.5b) WIDTH 3, 3, 2.5 SHOULDER 0.5", "gate")]
        [TestCase("p1", -60f, 10f, "(-4.5f, -1.5b, 1.5b) WIDTH 2.5, 3, 3 SHOULDER 0.5", "t1")]
        [TestCase("a", 50f, 60f, "(-1.5f, 1.5f, 4.5b) WIDTH 3, 3, 2.5 SHOULDER 0.5", "gate")]
        [TestCase("a", 20f, 60f, "(-4.5f, -1.5b, 1.5b) WIDTH 2.5, 3, 3 SHOULDER 0.5", "t1")]
        public void ARoadCanGoOnLikeTheOneBefore(string start, float x, float y, string expected, string name)
        {
            Begin("DEFINE template gate AS (-1.5f, 1.5f, 4.5b) WIDTH 3, 3, 2.5 SHOULDER 0.5\n"
                + "DEFINE road a FROM (0, 0), (100, 0) WITH gate");
            _hand.KeepsTemplate = true;
            Assert.That(Click(start, 50f), Is.EqualTo(TdlClick.Started));
            _hand.Point(new Detection<Vector2>(new Vector2(x, y)));
            Assert.That(Write(_hand.Next?.Template), Is.EqualTo(expected));
            // It counts with the click.
            _hand.KeepsTemplate = false;
            Assert.That(_hand.Next?.Template, Is.SameAs(BrushHand.TwoWay));
            _hand.KeepsTemplate = true;

            Assert.That(Click(x, y), Is.EqualTo(TdlClick.Drawn));
            Assert.That(News.Last(), Does.EndWith($" WITH {name}"));
            var lanes = _editor.Roads[^1].Lanes.Count;
            Assert.That(lanes, Is.EqualTo(3));

            // The next one goes on in the same way, and nothing gets another name.
            Assert.That(Click(x + (x < 0f ? -60f : 60f), y + 20f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(News.Last(), Does.EndWith($" WITH {name}"));
            _hand.KeepsTemplate = false;
            Assert.That(Click(x + (x < 0f ? -60f : 60f), y + 90f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(_editor.Roads[^1].Lanes, Has.Count.EqualTo(2));
            CheckSentences(_editor);
        }

        // Of several roads at a point, the one that leads there most nearly straight on. From the ground there is none.
        [Test]
        public void ARoadGoesOnLikeTheStraightestOne()
        {
            Begin("DEFINE road a FROM (0, 0), (100, 0) WITH four DEFINE road b FROM p2, (100, -80) WITH two "
                + "DEFINE template one AS (0f) WIDTH 3 SHOULDER 1");
            _hand.Template = BrushHand.OneWay;
            _hand.KeepsTemplate = true;
            Click("p2");
            foreach (var (x, y, lanes) in new[] { (180f, 10f, 4), (110f, 80f, 2), (180f, 60f, 4), (140f, 80f, 2) })
            {
                _hand.Point(new Detection<Vector2>(new Vector2(x, y)));
                Assert.That(_hand.Next?.Template.Lanes, Has.Count.EqualTo(lanes));
            }

            _hand.Cancel();
            Click(0f, 100f);
            Assert.That(_hand.Next?.Template, Is.SameAs(BrushHand.OneWay));
        }

        // First point --------------------
        [TestCase("Cancel"), TestCase("Dispose")]
        public void AFirstPointIsTakenBackWhenNothingCameOfIt(string end)
        {
            foreach (var isOnRoad in new[] { false, true })
            {
                Begin(Road);
                var before = Describe(_editor);
                Assert.That(isOnRoad ? Click("a", 40f, 2f) : Click(10f, 40f), Is.EqualTo(TdlClick.Started));
                Assert.That(News, Is.Not.Empty);
                if (end == "Cancel") _hand.Cancel();
                else _hand.Dispose();
                Assert.That((Describe(_editor), News.Count()), Is.EqualTo((before, 0)));
                TearDown();
            }
        }

        // Its text is not the last one any more, or somebody else has put it.
        [TestCase("a road"), TestCase("a text"), TestCase("another point")]
        public void AFirstPointStaysWhenItIsNeeded(string reason)
        {
            Begin("DEFINE point free AS (50, 60)");
            if (reason == "another point") Click("free");
            else Click(10f, 40f);
            if (reason == "a road") Click(60f, 40f);
            else if (reason == "a text") _editor.Run("DEFINE point x AS (90, 90)");
            var count = _editor.Sentences.Count;
            _hand.Cancel();
            Assert.That(_editor.Sentences, Has.Count.EqualTo(count));
        }

        // The road that came of it is undone, so that it is alone again.
        [Test]
        public void AFirstPointIsAloneAgainAfterAnUndo()
        {
            Begin();
            Click(10f, 40f);
            Click(60f, 40f);
            Assert.That(_editor.Undo(), Is.True);
            Assert.That(_hand.Next?.Start, Is.EqualTo(new Vector2(10f, 40f)));
            _hand.Cancel();
            Assert.That(News, Is.Empty);
        }

        [Test]
        public void AFirstPointStaysWhenNothingCanBeUndone()
        {
            Begin();
            _editor.HistoryLimit = 0;
            Click(10f, 40f);
            _hand.Cancel();
            Assert.That((News.Count(), _hand.Step), Is.EqualTo((1, TdlStep.Select)));
        }

        // From lanes --------------------
        [Test]
        public void RoadsAreDrawnFromSelectedLanes()
        {
            Begin(Road);
            // It has no meaning for these.
            _hand.KeepsTemplate = true;
            var before = Describe(_editor);
            Assert.That(ClickLane("a", 40f, 3), Is.EqualTo(TdlClick.Selected));
            Assert.That((_hand.Step, News.Count()), Is.EqualTo((TdlStep.SelectLanes, 0)));
            Assert.That(Describe(_editor), Is.EqualTo(before));
            _hand.Point(new Detection<Vector2>(new Vector2(80f, -40f)));
            Assert.That(_hand.Next?.Start, Is.EqualTo(new Vector2(40f, -4.5f)));

            // One click draws the road, and the next one goes on with the same lane.
            Assert.That(Click(80f, -40f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(_hand.Step, Is.EqualTo(TdlStep.DrawSpine));
            Assert.That(News, Is.EqualTo(new[]
            {
                "DEFINE point p3 ON a AT 40", "SPLIT a AT p3 INTO a, r1",
                "DEFINE point p4 ON a AT 0 FROM last SIDE 4.5",
                "DEFINE template t1 AS (0f) WIDTH 3 SHOULDER 1", "DEFINE road r2 FROM p4, (80, -40) WITH t1  -- p5",
            }));
            Assert.That(Click(130f, -40f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(_editor.Roads[^1].Lanes, Has.Count.EqualTo(1));

            // Another road is the end, and the next one is a new one.
            Assert.That(Click("p2"), Is.EqualTo(TdlClick.Joined));
            Assert.That(_hand.Step, Is.EqualTo(TdlStep.Select));
            Assert.That((_hand.Lanes, _hand.Next.HasValue), Is.EqualTo(((LanePick)null, false)));
            Assert.That(Click(130f, 60f), Is.EqualTo(TdlClick.Started));
            Assert.That(_hand.Next?.Template, Is.SameAs(BrushHand.TwoWay));
            CheckSentences(_editor);
        }

        // The clicked lanes, and those that are selected in the end.
        [TestCase("3", "3")]
        [TestCase("3 0", "0123")]
        [TestCase("3 0 0", "123")]
        [TestCase("3 0 3", "012")]
        [TestCase("1 2", "12")]
        [TestCase("0 3 1", "0123")]
        [TestCase("2 2", "")]
        [TestCase("0 1 0 1", "")]
        public void LanesAreSelectedBesideEachOther(string clicks, string expected)
        {
            Begin(Road);
            foreach (var lane in clicks.Split(' ').Select(int.Parse))
                Assert.That(ClickLane("a", 50f, lane), Is.EqualTo(TdlClick.Selected));
            Assert.That(_hand.Lanes?.Lanes ?? Array.Empty<Lane>(),
                Is.EqualTo(expected.Select(letter => FindRoad("a").Lanes[letter - '0'])));
            // Without a lane it is as if none had been clicked.
            Assert.That((News.Count(), _hand.Step), Is.EqualTo(
                (0, expected == "" ? TdlStep.Select : TdlStep.SelectLanes)));
        }

        [Test]
        public void ASelectionBeginsAgainFartherAway()
        {
            Begin(Road + " DEFINE road b FROM (0, 60), (100, 60) WITH four");
            ClickLane("a", 40f, 3);
            ClickLane("a", 50f, 2);
            Assert.That((_hand.Lanes.Along, _hand.Lanes.Lanes.Count), Is.EqualTo((40f, 2)));
            ClickLane("a", 50.5f, 2);
            Assert.That((_hand.Lanes.Along, _hand.Lanes.Lanes.Count), Is.EqualTo((50.5f, 1)));
            ClickLane("b", 50.5f, 3);
            Assert.That((_hand.Lanes.Avenue, _hand.Lanes.Lanes.Count), Is.EqualTo((FindRoad("b"), 1)));

            _hand.SelectDistance = 0f;
            ClickLane("b", 50.5f, 2);
            Assert.That(_hand.Lanes.Lanes, Has.Count.EqualTo(2));
            ClickLane("b", 51f, 3);
            Assert.That(_hand.Lanes.Lanes, Has.Count.EqualTo(1));
        }

        // A lane that does not come as far as the selected ones cannot lie beside them.
        [Test]
        public void ALaneThatEndsBeforeBeginsASelection()
        {
            Begin(Road);
            var road = FindRoad("a");
            road.RemoveLane(road.Lanes[3]);
            var lane = road.AddLane((0f, 4.5f), (44f, 4.5f), 3f);
            Assert.That(ClickLane("a", 50f, 2), Is.EqualTo(TdlClick.Selected));
            var place = new LanePick(road, 43f, lane);
            Assert.That(Click(new Detection<Vector2>(place.Position), RoadHandle.OfLane(place)),
                Is.EqualTo(TdlClick.Selected));
            Assert.That((_hand.Lanes.Along, _hand.Lanes.Lanes.Single()), Is.EqualTo((43f, lane)));
        }

        // It would go across the lane beside it.
        [Test]
        public void SelectedLanesStayAfterARefusedClick()
        {
            Begin(Road);
            ClickLane("a", 40f, 2);
            Assert.That(Click(80f, -40f), Is.EqualTo(TdlClick.Refused));
            Assert.That((_hand.Step, _hand.Lanes?.Lanes.Count, News.Count()),
                Is.EqualTo((TdlStep.SelectLanes, (int?)1, 0)));
            // With that lane as well.
            Assert.That(ClickLane("a", 40f, 3), Is.EqualTo(TdlClick.Selected));
            Assert.That(Click(80f, -40f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(_editor.Roads[^1].Lanes, Has.Count.EqualTo(2));
        }

        // Lanes and shoulders --------------------
        // One lane like the outermost one on that side. The road has a name, and so has its new kind.
        [TestCase(true, "(-4.5b, -1.5b, 1.5f, 4.5f, 7.5f) WIDTH 3 SHOULDER 1")]
        [TestCase(false, "(-7.5b, -4.5b, -1.5b, 1.5f, 4.5f) WIDTH 3 SHOULDER 1")]
        public void ARoadGetsAnotherLane(bool isRight, string expected)
        {
            Begin(Road + " DEFINE road b FROM p2, (200, 0) WITH four");
            var (before, other) = (Describe(_editor), FindRoad("b"));
            _hand.Point(default, RoadHandle.OfNewLane(FindRoad("a"), isRight));
            Assert.That((_hand.Change?.Road, Write(_hand.Change?.Template), _hand.CanChange),
                Is.EqualTo((FindRoad("a"), expected, true)));
            Assert.That(Describe(_editor), Is.EqualTo(before));

            Assert.That(ClickNewLane("a", isRight), Is.EqualTo(TdlClick.Added));
            Assert.That(News, Is.EqualTo(new[] { $"DEFINE template t1 AS {expected}", "APPLY t1 TO a" }));
            Assert.That((_hand.Step, WriteRoad("a"), FindRoad("b")), Is.EqualTo(
                (TdlStep.Select, expected, other)));
            // The road that the pointer was at is another one now.
            Assert.That(_hand.Change, Is.Null);
            BrushHand.CheckGround(_editor.Roads.ToArray(), _editor.Junctions.ToArray());

            // The same kind has a name already.
            Assert.That(ClickNewLane("b", isRight), Is.EqualTo(TdlClick.Added));
            Assert.That(News.Last(), Is.EqualTo("APPLY t1 TO b"));
            CheckSentences(_editor);
            Assert.That(_editor.Undo() && _editor.Undo(), Is.True);
            Assert.That(Describe(_editor), Is.EqualTo(before));
        }

        [Test]
        public void ARoadGetsNoLaneWhereNoneFits()
        {
            Begin("DEFINE road a FROM (0, 0), (60, 0) WITH four DEFINE road b FROM p2, (60, 15) WITH two");
            var before = Describe(_editor);
            // The corner would need more of the other road than there is.
            _hand.Point(default, RoadHandle.OfNewLane(FindRoad("a"), false));
            Assert.That((_hand.Handle, _hand.CanChange), Is.EqualTo((TdlHandle.NewLane, false)));
            Assert.That(ClickNewLane("a", false), Is.EqualTo(TdlClick.Refused));
            Assert.That(_hand.Refusal, Does.Contain("b is 15 long, but needs"));

            _hand.MostLanes = 4;
            Assert.That(ClickNewLane("a", true), Is.EqualTo(TdlClick.Refused));
            Assert.That((_hand.Refusal, _hand.Change), Is.EqualTo(
                ("A road gets no more than 4 lanes.", ((Avenue, Template)?)null)));
            Assert.That((Describe(_editor), News.Count()), Is.EqualTo((before, 0)));
            Assert.That(Click(0f, 60f), Is.EqualTo(TdlClick.Started));
            Assert.That(_hand.Refusal, Is.Null);
        }

        // Both shoulders are as wide as the one that is dragged, and the road only changes in the end.
        [TestCase(true, 1.4f, 2.5f)]
        [TestCase(false, 0.3f, 1.25f)]
        [TestCase(true, -0.6f, 0.5f)]
        [TestCase(false, -9f, 0f)]
        [TestCase(true, 90f, 5f)]
        public void AShoulderIsDragged(bool isRight, float way, float expected)
        {
            Begin(Road);
            var before = Describe(_editor);
            Pull("a", isRight, way, isReleased: false);
            Assert.That(_hand.Step, Is.EqualTo(TdlStep.ModifyShoulder));
            Assert.That((_hand.Change?.Road, _hand.Change?.Template.Shoulder, _hand.CanChange),
                Is.EqualTo((FindRoad("a"), (float?)expected, true)));
            Assert.That((Describe(_editor), News.Count(), _hand.CanClick), Is.EqualTo((before, 0, false)));

            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That((_hand.Step, _hand.Change), Is.EqualTo(
                (TdlStep.Select, ((Avenue, Template)?)null)));
            Assert.That((FindRoad("a").Shoulder, FindRoad("a").Lanes.Count), Is.EqualTo((expected, 4)));
            Assert.That(News.Last(), Is.EqualTo("APPLY t1 TO a"));
            Assert.That(_editor.Undo(), Is.True);
            Assert.That(Describe(_editor), Is.EqualTo(before));
        }

        [Test]
        public void AShoulderStaysWhenNothingCameOfIt()
        {
            Begin("DEFINE road a FROM (0, 0), (60, 0) WITH four DEFINE road b FROM p2, (60, 15) WITH two");
            var before = Describe(_editor);
            Assert.That(Pull("a", true, 0.1f), Is.EqualTo(ManipulatorResult.Clicked));
            Assert.That(Pull("a", true, 3f), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That(_hand.Refusal, Does.Contain("b is 15 long, but needs"));

            // A click has no meaning there, and neither has one while it is dragged.
            Assert.That(Click(default, RoadHandle.OfShoulder(FindRoad("a"), true)), Is.EqualTo(TdlClick.None));
            Pull("a", true, 0.5f, isReleased: false);
            Assert.That((_hand.Click(), _hand.Press(default)), Is.EqualTo((TdlClick.None, false)));
            _editor.Run("DROP a");
            Assert.That((_hand.Step, _hand.Change, _hand.Release()), Is.EqualTo(
                (TdlStep.Select, ((Avenue, Template)?)null, ManipulatorResult.None)));
            _editor.Undo();
            Assert.That((Describe(_editor), News.Count()), Is.EqualTo((before, 0)));

            // One that is wider than others can be does not jump.
            _editor.Run("DEFINE template soft AS (0f) WIDTH 3 SHOULDER 7.1 APPLY soft TO b");
            Assert.That(Pull("b", true, 3f), Is.EqualTo(ManipulatorResult.Clicked));
            _hand.ShoulderStep = 0f;
            Pull("b", true, -0.33f);
            Assert.That(FindRoad("b").Shoulder, Is.EqualTo(6.77f).Within(0.001f));
        }

        // One lane goes, and all others stay where they are. Between two of them there is a gap then.
        [TestCase(0, "(-1.5b, 1.5f, 4.5f) WIDTH 3 SHOULDER 1")]
        [TestCase(2, "(-4.5b, -1.5b, 4.5f) WIDTH 3 SHOULDER 1")]
        [TestCase(3, "(-4.5b, -1.5b, 1.5f) WIDTH 3 SHOULDER 1")]
        public void ALaneIsDeleted(int index, string expected)
        {
            Begin(Road + " DEFINE road b FROM p2, (200, 0) WITH four");
            var before = Describe(_editor);
            var places = FindRoad("a").Lanes.Select(lane => lane.Start.Position).ToArray();
            _hand.IsDeleting = true;
            PointLane("a", 50f, index);
            Assert.That(_hand.Marked, Is.SameAs(FindRoad("a").Lanes[index]));
            Assert.That((Write(_hand.Change?.Template), _hand.CanChange), Is.EqualTo((expected, true)));

            Assert.That(ClickLane("a", 50f, index), Is.EqualTo(TdlClick.Dropped));
            Assert.That(News, Is.EqualTo(new[] { $"DEFINE template t1 AS {expected}", "APPLY t1 TO a" }));
            Assert.That(FindRoad("a").Lanes.Select(lane => lane.Start.Position),
                Is.EqualTo(places.Where((_, i) => i != index)));
            Assert.That((_hand.Step, _hand.Marked), Is.EqualTo((TdlStep.Select, (object)null)));
            BrushHand.CheckGround(_editor.Roads.ToArray(), _editor.Junctions.ToArray());
            CheckSentences(_editor);
            Assert.That(_editor.Undo(), Is.True);
            Assert.That(Describe(_editor), Is.EqualTo(before));
        }

        // The lanes outside of it close up to the Spine, and those on its other side stay.
        [TestCase("(-4.5b, -1.5b, 1.5f, 4.5f) WIDTH 3", 0, "(-1.5b, 1.5f, 4.5f) WIDTH 3")]
        [TestCase("(-4.5b, -1.5b, 1.5f, 4.5f) WIDTH 3", 1, "(-1.5b, 1.5f, 4.5f) WIDTH 3")]
        [TestCase("(-4.5b, -1.5b, 1.5f, 4.5f) WIDTH 3", 2, "(-4.5b, -1.5b, 1.5f) WIDTH 3")]
        [TestCase("(-3f, 0f, 3f) WIDTH 3", 1, "(-1.5f, 1.5f) WIDTH 3")]
        [TestCase("(-3f, 0f, 3f) WIDTH 3", 2, "(-3f, 0f) WIDTH 3")]
        [TestCase("(-2f, 1.5f, 5f, 9f) WIDTH 4, 2, 4, 3", 0, "(1.5f, 5f, 9f) WIDTH 2, 4, 3")]
        [TestCase("(-2f, 1.5f, 5f, 9f) WIDTH 4, 2, 4, 3", 1, "(-2f, 3f, 7f) WIDTH 4, 4, 3")]
        [TestCase("(-3b, 0.5f, 4f) WIDTH 3, 4, 3", 1, "(-1.5b, 1.5f) WIDTH 3")]
        public void TheOthersCloseUp(string before, int index, string expected)
        {
            Begin($"DEFINE template kind AS {before} DEFINE road a FROM (0, 0), (100, 0) WITH kind");
            _hand.IsClosing = true;
            PointLane("a", 50f, index);
            Assert.That(_hand.Marked, Is.SameAs(FindRoad("a").Lanes[index]));
            Assert.That((Write(_hand.Change?.Template), _hand.CanClick), Is.EqualTo((expected, true)));
            Assert.That(ClickLane("a", 50f, index), Is.EqualTo(TdlClick.Dropped));
            Assert.That((WriteRoad("a"), _hand.Step), Is.EqualTo((expected, TdlStep.Select)));
            CheckSentences(_editor);
        }

        // Only a lane means something else then, and only as long as nothing is begun.
        [Test]
        public void ClosingOnlyCountsForLanes()
        {
            Begin(Road + " DEFINE road b FROM (0, 60), (100, 60) WITH one");
            (_hand.IsClosing, _hand.KeepsTemplate) = (true, true);
            Assert.That(ClickNewLane("a", true), Is.EqualTo(TdlClick.Added));
            Assert.That(Pull("a", true, 1f), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That((Press("p1"), _hand.Release()), Is.EqualTo((true, ManipulatorResult.Clicked)));
            _hand.Point(new Detection<Vector2>(new Vector2(50f, 0f), segment: BrushHand.GetLine(FindRoad("a"))));
            Assert.That((_hand.Marked, _hand.CanClick), Is.EqualTo(((object)null, true)));
            Assert.That(Click("p2"), Is.EqualTo(TdlClick.Started));
            Assert.That(Click(160f, 10f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(_editor.Roads[^1].Lanes, Has.Count.EqualTo(5));
            PointLane("b", 50f, 0);
            Assert.That((_hand.Marked, _hand.Step), Is.EqualTo(((object)null, TdlStep.DrawSpine)));
            _hand.Cancel();

            // The only lane is the road.
            PointLane("b", 50f, 0);
            Assert.That(_hand.Marked, Is.SameAs(FindRoad("b")));
            Assert.That(ClickLane("b", 50f, 0), Is.EqualTo(TdlClick.Dropped));
            Assert.That(_editor.FindRoads("b"), Is.Empty);

            // One that is selected before is let go of with another click, and stays there.
            _hand.IsClosing = false;
            ClickLane("a", 50f, 3);
            _hand.IsClosing = true;
            Assert.That(ClickLane("a", 50f, 4), Is.EqualTo(TdlClick.Selected));
            Assert.That(FindRoad("a").Lanes, Has.Count.EqualTo(5));
        }

        // A lane between it and the Spine is needed, and so is one that would move away from under a branch.
        [Test]
        public void ALaneUnderABranchDoesNotMove()
        {
            Begin(Road);
            ClickLane("a", 100f, 3);
            Click(150f, -40f);
            _hand.Cancel();
            _hand.IsClosing = true;
            var before = Describe(_editor);
            Assert.That(ClickLane("a", 50f, 2), Is.EqualTo(TdlClick.Refused));
            Assert.That(_hand.Refusal, Does.Contain("has other lanes than"));
            Assert.That(Describe(_editor), Is.EqualTo(before));
            (_hand.IsClosing, _hand.IsDeleting) = (false, true);
            Assert.That(ClickLane("a", 50f, 2), Is.EqualTo(TdlClick.Dropped));
        }

        // A road is there as long as it has a lane.
        [Test]
        public void TheLastLaneIsTheRoad()
        {
            Begin("DEFINE road a FROM (0, 0), (100, 0) WITH two");
            _hand.IsDeleting = true;
            Assert.That(ClickLane("a", 50f, 1), Is.EqualTo(TdlClick.Dropped));
            PointLane("a", 50f, 0);
            Assert.That((_hand.Marked, _hand.Change), Is.EqualTo(((object)FindRoad("a"), ((Avenue, Template)?)null)));
            Assert.That(ClickLane("a", 50f, 0), Is.EqualTo(TdlClick.Dropped));
            Assert.That((News.Last(), _editor.Roads.Count), Is.EqualTo(("DROP a, p1, p2", 0)));
        }

        // Another road has branched off it, and where the lanes do not all go through, none can be taken out.
        [Test]
        public void ALaneThatIsNeededStays()
        {
            Begin(Road);
            ClickLane("a", 100f, 3);
            Click(150f, -40f);
            _hand.Cancel();
            _hand.IsDeleting = true;
            var before = Describe(_editor);
            PointLane("a", 50f, 3);
            Assert.That((_hand.Marked, _hand.CanClick), Is.EqualTo(((object)FindRoad("a").Lanes[3], false)));
            Assert.That(ClickLane("a", 50f, 3), Is.EqualTo(TdlClick.Refused));
            Assert.That(_hand.Refusal, Does.Contain("has other lanes than"));
            Assert.That((Describe(_editor), _hand.Step), Is.EqualTo((before, TdlStep.Select)));
            Assert.That(ClickLane("a", 50f, 0), Is.EqualTo(TdlClick.Dropped));

            TearDown();
            Begin(Road);
            FindRoad("a").Split(FindRoad("a").Lanes[3], 40f);
            _hand.IsDeleting = true;
            Assert.That(ClickLane("a", 20f, 0), Is.EqualTo(TdlClick.Refused));
            Assert.That(_hand.Refusal, Does.Contain("do not all go through"));

            // Its Template has only one of the lanes.
            TearDown();
            Begin("DEFINE road a FROM (0, 0), (100, 0) WITH one");
            FindRoad("a").AddLane((0f, 3f), (40f, 3f), 3f);
            _hand.IsDeleting = true;
            Assert.That(ClickLane("a", 20f, 0), Is.EqualTo(TdlClick.Refused));
        }

        // Delete --------------------
        [Test]
        public void RoadsAndJunctionsAreDeleted()
        {
            Begin(Road + " DEFINE point s ON a AT 50 SPLIT a AT s DEFINE road b FROM s, (50, 60) WITH two "
                + "DEFINE point free AS (90, 90)");
            var before = Describe(_editor);
            _hand.Point(new Detection<Vector2>(new Vector2(50f, 0f), FindPoint("s")));
            Assert.That(_hand.Marked, Is.Null);
            _hand.IsDeleting = true;
            Assert.That(_hand.Marked, Is.SameAs(_editor.Junctions.Single()));
            Assert.That(Click("s"), Is.EqualTo(TdlClick.Dropped));
            Assert.That(News.Last(), Does.StartWith("SINGLE DROP s"));
            Assert.That((_editor.Roads.Count, _editor.Junctions.Count, _hand.Marked), Is.EqualTo((3, 0, (object)null)));
            _editor.Undo();

            // The point at its far end goes with it, and the others join again.
            Assert.That(Click("b", 50f, 40f), Is.EqualTo(TdlClick.Dropped));
            Assert.That(News.Last(), Does.StartWith("DROP b, p"));
            Assert.That((_editor.Roads.Count, _hand.Step), Is.EqualTo((2, TdlStep.Select)));
            Assert.That(_editor.Find("s"), Has.Count.EqualTo(1));
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(before));
        }

        // Nothing else begins meanwhile, and what is begun goes on.
        [Test]
        public void DeletingOnlyTakesAway()
        {
            Begin(Road + " DEFINE point free AS (90, 90)");
            var before = Describe(_editor);
            _hand.IsDeleting = true;
            Assert.That(Click(10f, 90f), Is.EqualTo(TdlClick.None));
            Assert.That(Click("free"), Is.EqualTo(TdlClick.None));
            Assert.That(Click("p1"), Is.EqualTo(TdlClick.None));
            Assert.That((ClickNewLane("a", true), _hand.Change), Is.EqualTo(
                (TdlClick.None, ((Avenue, Template)?)null)));
            Assert.That((Press("p1"), PressRoad("a", new Vector2(50f, 0f))), Is.EqualTo((false, false)));
            _hand.Point(default, RoadHandle.OfShoulder(FindRoad("a"), true));
            Assert.That((_hand.Press(Vector2.Zero), _hand.Change), Is.EqualTo((false, ((Avenue, Template)?)null)));
            Assert.That((Describe(_editor), News.Count()), Is.EqualTo((before, 0)));

            _hand.IsDeleting = false;
            Click(50f, 60f);
            _hand.IsDeleting = true;
            _hand.Point(new Detection<Vector2>(new Vector2(50f, 0f), segment: BrushHand.GetLine(FindRoad("a"))));
            Assert.That((_hand.Marked, _hand.CanClick), Is.EqualTo(((object)null, true)));
            Assert.That(Click("a", 50f), Is.EqualTo(TdlClick.Joined));
            Assert.That(_editor.Roads, Has.Count.EqualTo(3));
            _hand.IsDeleting = false;
            Press("p2");
            _hand.IsDeleting = true;
            _hand.Drag(new Vector2(110f, 20f));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
        }

        // The road that has branched off goes on alone.
        [Test]
        public void ABranchStaysWhenItsRoadIsDeleted()
        {
            Begin(Road);
            ClickLane("a", 100f, 3);
            Click(150f, -40f);
            _hand.Cancel();
            _hand.IsDeleting = true;
            Assert.That(Click("a", 50f, 0f), Is.EqualTo(TdlClick.Dropped));
            Assert.That(News.Last(), Does.StartWith("SINGLE DROP a, p1, p2"));
            Assert.That(_editor.Roads.Single().Lanes, Has.Count.EqualTo(1));
            CheckSentences(_editor);
        }

        // Undo and texts --------------------
        // A road goes on from the point before, and without one, or without its lanes, it is not begun any more.
        [Test]
        public void AnUndoTakesTheStartAway()
        {
            Begin(Road);
            Click(0f, 60f);
            Click(50f, 60f);
            Click(100f, 60f);
            foreach (var start in new[] { new Vector2(50f, 60f), new Vector2(0f, 60f), (Vector2?)null })
            {
                Assert.That(_editor.Undo(), Is.True);
                Assert.That((_hand.Step, _hand.Next?.Start), Is.EqualTo(
                    (start == null ? TdlStep.Select : TdlStep.DrawSpine, start)));
            }
            Assert.That(Click(0f, 60f), Is.EqualTo(TdlClick.Started));

            _hand.Cancel();
            ClickLane("a", 40f, 3);
            Click(80f, -40f);
            Assert.That(_editor.Undo(), Is.True);
            Assert.That((_hand.Step, News.Count()), Is.EqualTo((TdlStep.Select, 0)));
            Assert.That(ClickLane("a", 40f, 3), Is.EqualTo(TdlClick.Selected));
        }

        [Test]
        public void ATextTakesTheStartAway()
        {
            Begin(Road);
            ClickLane("a", 40f, 3);
            _hand.Point(new Detection<Vector2>(new Vector2(60f, -4.5f)), RoadHandle.OfLane(new LanePick(
                FindRoad("a"), 60f, FindRoad("a").Lanes[3])));
            _editor.Run("DROP a");
            Assert.That((_hand.Step, _hand.Lanes, _hand.PointedLane), Is.EqualTo(
                (TdlStep.Select, (LanePick)null, (LanePick)null)));
            Assert.That((_hand.Handle, _hand.Click()), Is.EqualTo((TdlHandle.Ground, TdlClick.Started)));

            Assert.That(_editor.Undo() && _editor.Undo(), Is.True);
            ClickLane("a", 40f, 3);
            Click(80f, -40f);
            var line = BrushHand.GetLine(_editor.Roads[^1]);
            _editor.Run($"DROP {_editor.GetName(line)}, {_editor.GetName(line.To)}");
            Assert.That(_hand.Step, Is.EqualTo(TdlStep.Select));

            var point = _editor.FindFreeNames("p", 1)[0];
            Click(0f, 60f);
            _editor.Run($"DROP {point}");
            Assert.That((_hand.Step, _hand.Next.HasValue), Is.EqualTo((TdlStep.Select, false)));
            Assert.That(Click(0f, 60f), Is.EqualTo(TdlClick.Started));
        }

        // Without a text, it is found out with the next move of the pointer.
        [Test]
        public void ADisposedStartIsNotUsed()
        {
            Begin();
            Click(0f, 60f);
            ((Node)FindPoint("p1")).Dispose();
            Assert.That(Click(50f, 60f), Is.EqualTo(TdlClick.Started));
            Assert.That((_editor.Roads.Count, _hand.Next?.Start), Is.EqualTo((0, (Vector2?)new Vector2(50f, 60f))));
        }

        // Move --------------------
        // The same point is dragged or clicked, and only a drag moves it.
        [Test]
        public void APointIsDraggedOrClicked()
        {
            Begin(Road);
            Assert.That(Press("p2"), Is.True);
            Assert.That((_hand.Step, _hand.Handle), Is.EqualTo((TdlStep.Move, TdlHandle.None)));
            _hand.Drag(new Vector2(100f, 20f));
            Assert.That((FindPoint("p2").Position, News.Count()), Is.EqualTo((new Vector2(100f, 20f), 0)));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That((News.Single(), _hand.Step), Is.EqualTo(("MOVE p2 TO (100, 20)", TdlStep.Select)));

            // A road goes on from there.
            Assert.That(Press("p2"), Is.True);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Clicked));
            Assert.That((_hand.Handle, _hand.CanClick), Is.EqualTo((TdlHandle.Spine, true)));
            Assert.That(_hand.Click(), Is.EqualTo(TdlClick.Started));
            Assert.That(Click(160f, 20f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(_editor.Roads, Has.Count.EqualTo(2));
        }

        // With both of its ends, so that the others come along. It only goes there in the end.
        [Test]
        public void ARoadIsDraggedByItsSpine()
        {
            Begin(Road + " DEFINE road b FROM p2, (180, 60) WITH two");
            var before = Describe(_editor);
            Assert.That(PressRoad("a", new Vector2(50f, 0f)), Is.True);
            _hand.Drag(new Vector2(52f, -12f));
            Assert.That((_hand.Mover.Target - _hand.Mover.Origin, _hand.Mover.Dragged.Single()),
                Is.EqualTo((new Vector2(2f, -12f), (object)BrushHand.GetLine(FindRoad("a")))));
            Assert.That(Describe(_editor), Is.EqualTo(before));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(News, Is.EqualTo(new[] { "MOVE a BY (2, -12)" }));
            Assert.That(FindPoint("p2").Position, Is.EqualTo(new Vector2(102f, -12f)));

            // Where the next one would be too short it stays, and says why.
            before = Describe(_editor);
            PressRoad("a", new Vector2(50f, -12f));
            _hand.Drag(new Vector2(124f, 58f));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That((_hand.Mover.Refusal != null, Describe(_editor), _hand.Step),
                Is.EqualTo((true, before, TdlStep.Select)));
        }

        // Slope --------------------
        // Straight on from the road before, and never back over it.
        [TestCase("p1", -50f, 10f, -50f, -25f)]
        [TestCase("p2", 90f, 80f, 98f, 49f)]
        [TestCase("p2", 0f, 0f, 40f, 20f)]
        public void ARoadGoesStraightOn(string point, float x, float y, float atX, float atY)
        {
            Begin("DEFINE road a FROM (0, 0), (40, 20) WITH two");
            Assert.That(_hand.Align(new Vector2(x, y)), Is.Null);
            Click(point);
            var place = _hand.Align(new Vector2(x, y));
            Assert.That(Vector2.Distance(place.Value, new Vector2(atX, atY)), Is.LessThan(17f));
            var (start, way) = (FindPoint(point).Position, Vector2.Normalize(new Vector2(2f, 1f)));
            Assert.That(MathF.Abs(way.X * (place.Value - start).Y - way.Y * (place.Value - start).X),
                Is.LessThan(0.0001f));
            // No other place on the line is nearer.
            var (gap, outward) = (Vector2.Distance(place.Value, new Vector2(x, y)), point == "p1" ? -way : way);
            foreach (var step in new[] { -1f, 1f })
                if (Vector2.Dot(place.Value + way * step - start, outward) >= 0f)
                    Assert.That(Vector2.Distance(place.Value + way * step, new Vector2(x, y)), Is.GreaterThan(gap));

            if (place == start) return;
            Assert.That(Click(place.Value.X, place.Value.Y), Is.EqualTo(TdlClick.Drawn));
            Assert.That(_editor.Junctions, Is.Empty, "both roads lie in one line");
            // The next one goes on in the same way.
            Assert.That(_hand.Align(place.Value + outward * 30f), Is.EqualTo(place.Value + outward * 30f)
                .Using<Vector2>((one, other) => Vector2.Distance(one, other) < 0.001f));
        }

        // Only where nothing lies already, and otherwise the nearest of several.
        [Test]
        public void TheNearestFreeWayCounts()
        {
            Begin("DEFINE road a FROM (0, 0), (50, 0), (100, 0) WITH two DEFINE road b FROM (50, 60), p2 WITH two "
                + "DEFINE road c FROM (200, 0), (250, 0), (250, 50) WITH two DEFINE point free AS (0, 200)");
            Click("p2");
            // On from b, but not from both halves of a.
            Assert.That(_hand.Align(new Vector2(90f, -20f)), Is.EqualTo(new Vector2(50f, -20f)));
            _hand.Cancel();
            Click("p6");
            Assert.That(_hand.Align(new Vector2(300f, -10f)), Is.EqualTo(new Vector2(300f, 0f)));
            Assert.That(_hand.Align(new Vector2(260f, -40f)), Is.EqualTo(new Vector2(250f, -40f)));
            _hand.Cancel();
            Click("free");
            Assert.That(_hand.Align(new Vector2(30f, 200f)), Is.Null);
            _hand.Cancel();
            // In the middle of a road there is no way on.
            Click("r1", 20f);
            Assert.That(_hand.Align(new Vector2(20f, 30f)), Is.Null);
        }

        [Test]
        public void SelectedLanesGoStraightOnAtAnEnd()
        {
            Begin(Road);
            ClickLane("a", 50f, 3);
            Assert.That(_hand.Align(new Vector2(80f, -40f)), Is.Null);
            _hand.Cancel();
            foreach (var (along, x) in new[] { (100f, 140f), (0f, -40f) })
            {
                ClickLane("a", along, 3);
                Assert.That(_hand.Align(new Vector2(x, 20f)), Is.EqualTo(new Vector2(x, -4.5f)));
                Assert.That(Click(x, -4.5f), Is.EqualTo(TdlClick.Drawn));
                _hand.Cancel();
            }
        }

        // The road gets longer or shorter in its own line, and a road that is dragged glides along it.
        [Test]
        public void ADragKeepsTheSlope()
        {
            Begin("DEFINE road a FROM (0, 0), (40, 20) WITH two DEFINE road b FROM p2, (40, 80) WITH two "
                + "DEFINE point free AS (0, 200)");
            Assert.That(_hand.Align(Vector2.One), Is.Null);
            _hand.Mover.Snap = place => _hand.Align(place) ?? place;
            Press("p1");
            _hand.Drag(new Vector2(-10f, 20f));
            // It does not depend on where the point has been in the meantime.
            foreach (var place in new[] { new Vector2(-30f, 5f), new Vector2(10f, -20f), new Vector2(-20f, -10f) })
                _hand.Drag(place);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(Vector2.Distance(FindPoint("p1").Position, new Vector2(-20f, -10f)), Is.LessThan(0.001f));

            // At a corner it is the line of the nearer road.
            Press("p2");
            _hand.Drag(new Vector2(43f, 5f));
            Assert.That(Vector2.Distance(FindPoint("p2").Position, new Vector2(40f, 5f)), Is.LessThan(0.001f));
            _hand.Drag(new Vector2(60f, 29f));
            Assert.That(Vector2.Distance(FindPoint("p2").Position, new Vector2(59.6f, 29.8f)), Is.LessThan(0.01f));
            _hand.Cancel();

            PressRoad("b", new Vector2(40f, 50f));
            _hand.Drag(new Vector2(70f, 58f));
            Assert.That(_hand.Mover.Target, Is.EqualTo(new Vector2(40f, 58f)));
            _hand.Cancel();
            Press("free");
            _hand.Drag(new Vector2(3f, 203f));
            Assert.That(FindPoint("free").Position, Is.EqualTo(new Vector2(3f, 203f)));
        }

        [Test]
        public void OnlyWhatCanBeDraggedIsHeld()
        {
            Begin(Road);
            var road = FindRoad("a");
            _hand.Point(new Detection<Vector2>(new Vector2(10f, 40f)));
            Assert.That(_hand.Press(new Vector2(10f, 40f)), Is.False);
            PointLane("a", 50f, 3);
            Assert.That(_hand.Press(_hand.PointedLane.Position), Is.False);
            // Also when the road below it is told.
            var spine = new Detection<Vector2>(new Vector2(50f, 0f), segment: BrushHand.GetLine(road));
            _hand.Point(spine, RoadHandle.OfNewLane(road, true));
            Assert.That((_hand.Press(Vector2.Zero), _hand.Step), Is.EqualTo((false, TdlStep.Select)));

            // While a road is drawn its end can lie at a point, which is not dragged then.
            Click(50f, 60f);
            Assert.That((Press("p2"), _hand.Step), Is.EqualTo((false, TdlStep.DrawSpine)));
            _hand.Drag(new Vector2(100f, 20f));
            Assert.That((_hand.Release(), FindPoint("p2").Position), Is.EqualTo(
                (ManipulatorResult.None, new Vector2(100f, 0f))));
            Assert.That(_hand.Click(), Is.EqualTo(TdlClick.Joined));
        }

        [Test]
        public void ADragEndsWithWhatIsHeld()
        {
            Begin(Road);
            Press("p2");
            _hand.Drag(new Vector2(100f, 20f));
            // The press of another button, and a click.
            Assert.That((Press("p1"), _hand.Click(), _hand.Step), Is.EqualTo((false, TdlClick.None, TdlStep.Move)));
            _editor.Run("DROP p2");
            _hand.Drag(new Vector2(100f, 30f));
            Assert.That((_hand.Step, _hand.Release()), Is.EqualTo((TdlStep.Select, ManipulatorResult.None)));
            _editor.Undo();

            // Somebody has canceled the Mover alone.
            Press("p2");
            _hand.Drag(new Vector2(100f, 20f));
            Assert.That(_hand.Mover.Cancel(), Is.True);
            Assert.That(FindPoint("p2").Position, Is.EqualTo(new Vector2(100f, 0f)));
            Assert.That(Click(10f, 40f), Is.EqualTo(TdlClick.Started));
        }

        // Failures and lifetime --------------------
        [Test]
        public void TheHandIsNotUsedFromItsOwnCalls()
        {
            Begin();
            var calls = new Action[]
            {
                _hand.Cancel, () => _hand.Point(default), () => _hand.Click(), () => _hand.Press(default),
                () => _hand.Drag(default), () => _hand.Release(), _hand.Dispose,
            };
            var count = 0;
            _editor.Changed += () =>
            {
                foreach (var call in calls) Assert.Throws<InvalidOperationException>(() => call());
                // Another text is fine.
                if (++count == 2) _editor.Run("DEFINE point x AS (0, 90)");
            };
            Click(0f, 0f);
            Assert.That(_hand.Click(), Is.EqualTo(TdlClick.Refused));
            _hand.Point(new Detection<Vector2>(new Vector2(50f, 0f)));
            Assert.That(_hand.Click(), Is.EqualTo(TdlClick.Drawn));
            Assert.That((count, _hand.Step), Is.EqualTo((3, TdlStep.DrawSpine)));
        }

        // The road is there by then, and only does not go on. The next one can begin.
        [Test]
        public void AnErrorEndsWhatIsBegun()
        {
            Begin();
            Click(0f, 0f);
            void Fail(Avenue _) => throw new NotSupportedException();
            _editor.Drawn += Fail;
            _hand.Point(new Detection<Vector2>(new Vector2(50f, 0f)));
            Assert.Throws<NotSupportedException>(() => _hand.Click());
            Assert.That((_hand.Step, _editor.Roads.Count, _hand.Next.HasValue),
                Is.EqualTo((TdlStep.Select, 1, false)));

            _editor.Drawn -= Fail;
            Assert.That((Click(0f, 60f), Click(50f, 60f)), Is.EqualTo((TdlClick.Started, TdlClick.Drawn)));
        }

        [Test]
        public void ADisposedOneIsNotUsed()
        {
            Begin(Road);
            Press("p2");
            _hand.Drag(new Vector2(100f, 20f));
            _hand.Dispose();
            _hand.Dispose();
            Assert.That((_hand.IsDisposed, _hand.Mover.IsDisposed, _hand.Step),
                Is.EqualTo((true, true, TdlStep.Select)));
            Assert.That((FindPoint("p2").Position, News.Count()), Is.EqualTo((new Vector2(100f, 0f), 0)));
            Assert.Throws<ObjectDisposedException>(_hand.Cancel);
            Assert.Throws<ObjectDisposedException>(() => _hand.Click());

            // The editor stays, and nobody listens to it any more.
            _editor.Run("MOVE p2 TO (90, 0)");
            Assert.That(FindRoad("a").Lanes, Has.Count.EqualTo(4));
        }

        [Test]
        public void TheEditorCanEndFirst()
        {
            Begin(Road);
            Click(0f, 60f);
            _editor.Dispose();
            _hand.Dispose();
            Assert.That(_hand.IsDisposed, Is.True);
        }

        [Test]
        public void WrongValuesAreRefused()
        {
            Begin();
            Assert.Throws<ArgumentNullException>(() => new TdlManipulator(null, BrushHand.TwoWay));
            Assert.Throws<ArgumentNullException>(() => new TdlManipulator(_editor, null));
            Assert.Throws<ArgumentNullException>(() => _hand.Template = null);
            Assert.Throws<ArgumentOutOfRangeException>(() => _hand.SelectDistance = -1f);
            Assert.Throws<ArgumentOutOfRangeException>(() => _hand.SelectDistance = float.NaN);
            Assert.Throws<ArgumentOutOfRangeException>(() => _hand.MostLanes = -1);
            Assert.Throws<ArgumentOutOfRangeException>(() => _hand.MostShoulder = float.NaN);
            Assert.Throws<ArgumentOutOfRangeException>(() => _hand.ShoulderStep = -1f);
            Assert.Throws<ArgumentNullException>(() => RoadHandle.OfLane(null));
            Assert.Throws<ArgumentNullException>(() => RoadHandle.OfNewLane(null, true));
            Assert.Throws<ArgumentNullException>(() => RoadHandle.OfShoulder(null, true));
            Begin(Road);
            Assert.Throws<ArgumentException>(() => RoadHandle.OfLane(
                new LanePick(FindRoad("a"), 5f, FindRoad("a").Lanes.Take(2).ToArray())));
        }
    }
}
