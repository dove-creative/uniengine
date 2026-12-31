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
        // It is the tree of the diagram, in which three nodes come to the same one that draws, and both modes move and
        // delete with the same ones.
        [Test]
        public void TheStatesAreThoseOfTheDiagram()
        {
            Begin();
            var nodes = new List<StateNode>();
            const string build = "Build/MatrixTransitioner(Draw Spine, Construct/Selector(Joint, Normal))";
            Assert.That(Write(_hand.Root), Is.EqualTo("Mode Selector/DirectTransitioner("
                + "Selection Mode/DirectTransitioner(Select Roads, Move, Delete), "
                + "Craft Mode/DirectTransitioner(Create/Selector("
                + $"From Ground/MatrixTransitioner({build}), From Spine/MatrixTransitioner({build}), "
                + $"From Lanes/MatrixTransitioner(Select Lanes, {build})), "
                + "Modify/Selector(Add Lane, Empty Lane, Delete Lane, Modify Shoulder, Modify Spine), Move, Delete))"));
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
            TdlJobs.None, TdlJobs.Create, TdlJobs.Modify, TdlJobs.Move, TdlJobs.Delete, TdlJobs.All)] TdlJobs jobs)
        {
            foreach (var job in new[] { TdlJobs.Create, TdlJobs.Modify, TdlJobs.Move, TdlJobs.Delete })
            {
                var isWanted = jobs.HasFlag(job);
                Begin(Road + " DEFINE road b FROM (0, 60), (90, 60) WITH four");
                _hand.Jobs = jobs;
                if (job == TdlJobs.Create)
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
                        (isWanted, isWanted ? TdlStep.Move : TdlStep.Idle)));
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
                TdlStep.Idle, TdlStep.DrawSpine, TdlStep.SelectLanes, TdlStep.ModifyShoulder, TdlStep.Move,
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
                Assert.That(_hand.Step, Is.EqualTo(TdlStep.Idle));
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
                expected == TdlClick.Joined ? TdlStep.Idle : TdlStep.DrawSpine));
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
            Assert.That((News.Count(), _hand.Step), Is.EqualTo((1, TdlStep.Idle)));
        }

        // From lanes --------------------
        // The end of the road has come nearer to them than any point could lie to it, or passes them.
        [TestCase(50.2f, true)]
        [TestCase(50.05f, false)]
        [TestCase(49.95f, false)]
        [TestCase(40f, false)]
        public void SelectedLanesNeedAPlaceOnTheirRoad(float length, bool isThere)
        {
            Begin("DEFINE road a FROM (0, 0), (100, 0) WITH four");
            ClickLane("a", 50f, 3);
            _editor.Run(FormattableString.Invariant($"MOVE p2 TO ({length}, 0)"));
            Assert.That((_hand.Lanes != null, _hand.Step), Is.EqualTo(
                (isThere, isThere ? TdlStep.SelectLanes : TdlStep.Idle)));
        }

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
            Assert.That(_hand.Step, Is.EqualTo(TdlStep.Idle));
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
                (0, expected == "" ? TdlStep.Idle : TdlStep.SelectLanes)));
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

        // It would go across the lanes that come the other way.
        [Test]
        public void SelectedLanesStayAfterARefusedClick()
        {
            Begin(Road);
            ClickLane("a", 40f, 2);
            Assert.That(Click(80f, 40f), Is.EqualTo(TdlClick.Refused));
            Assert.That((_hand.Step, _hand.Lanes?.Lanes.Count, News.Count()),
                Is.EqualTo((TdlStep.SelectLanes, (int?)1, 0)));
            // On its own side there is a way, here for the lane beside it as well.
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
                (TdlStep.Idle, expected, other)));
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

        // Both shoulders are as wide as the one that is dragged, at once and with one text in the end.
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
            Assert.That((FindRoad("a").Shoulder, News.Count(), _hand.CanClick), Is.EqualTo((expected, 0, false)));
            var dragged = Describe(_editor);

            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(Describe(_editor), Is.EqualTo(dragged));
            Assert.That((_hand.Step, _hand.Change), Is.EqualTo(
                (TdlStep.Idle, ((Avenue, Template)?)null)));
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

            // It stops where it still fits, and that is what is written.
            Pull("a", true, 0.5f, isReleased: false);
            var road = FindRoad("a");
            _hand.Drag(new Vector2(0f, -90f));
            Assert.That((road.Shoulder, _hand.Change?.Template.Shoulder, _hand.CanChange), Is.EqualTo(
                (1.5f, (float?)5f, false)));
            Assert.That((_hand.Release(), FindRoad("a").Shoulder), Is.EqualTo((ManipulatorResult.Dragged, 1.5f)));
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(before));

            // A click has no meaning there, and neither has one while it is dragged.
            Assert.That(Click(default, RoadHandle.OfShoulder(FindRoad("a"), true)), Is.EqualTo(TdlClick.None));
            Pull("a", true, 0.5f, isReleased: false);
            Assert.That((_hand.Click(), _hand.Press(default)), Is.EqualTo((TdlClick.None, false)));
            _editor.Run("DROP a");
            Assert.That((_hand.Step, _hand.Change, _hand.Release()), Is.EqualTo(
                (TdlStep.Idle, ((Avenue, Template)?)null, ManipulatorResult.None)));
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
            Assert.That((_hand.Step, _hand.Marked), Is.EqualTo((TdlStep.Idle, (object)null)));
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
            Assert.That((WriteRoad("a"), _hand.Step), Is.EqualTo((expected, TdlStep.Idle)));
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
            Assert.That((Describe(_editor), _hand.Step), Is.EqualTo((before, TdlStep.Idle)));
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

        // Both are states of their own, like in the diagram.
        [TestCase(false, "Empty Lane")]
        [TestCase(true, "Delete Lane")]
        public void AGapIsNotTheSameAsClosingUp(bool isClosing, string expected)
        {
            Begin(Road);
            (_hand.IsDeleting, _hand.IsClosing) = (!isClosing, isClosing);
            Assert.That(ClickLane("a", 50f, 1), Is.EqualTo(TdlClick.Dropped));
            Assert.That(FindLeaves(_hand.Root).Where(node => node.LastResult.Result is TdlClick.Dropped)
                .Select(node => node.Id).Distinct(), Is.EqualTo(new[] { expected }));

            static IEnumerable<StateNode> FindLeaves(StateNode node) => node.Children.Count == 0
                ? new[] { node } : node.Children.Cast<StateNode>().SelectMany(FindLeaves);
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
            Assert.That((_editor.Roads.Count, _hand.Step), Is.EqualTo((2, TdlStep.Idle)));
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
                    (start == null ? TdlStep.Idle : TdlStep.DrawSpine, start)));
            }
            Assert.That(Click(0f, 60f), Is.EqualTo(TdlClick.Started));

            _hand.Cancel();
            ClickLane("a", 40f, 3);
            Click(80f, -40f);
            Assert.That(_editor.Undo(), Is.True);
            Assert.That((_hand.Step, News.Count()), Is.EqualTo((TdlStep.Idle, 0)));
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
                (TdlStep.Idle, (LanePick)null, (LanePick)null)));
            Assert.That((_hand.Handle, _hand.Click()), Is.EqualTo((TdlHandle.Ground, TdlClick.Started)));

            Assert.That(_editor.Undo() && _editor.Undo(), Is.True);
            ClickLane("a", 40f, 3);
            Click(80f, -40f);
            var line = BrushHand.GetLine(_editor.Roads[^1]);
            _editor.Run($"DROP {_editor.GetName(line)}, {_editor.GetName(line.To)}");
            Assert.That(_hand.Step, Is.EqualTo(TdlStep.Idle));

            var point = _editor.FindFreeNames("p", 1)[0];
            Click(0f, 60f);
            _editor.Run($"DROP {point}");
            Assert.That((_hand.Step, _hand.Next.HasValue), Is.EqualTo((TdlStep.Idle, false)));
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
            Assert.That((News.Single(), _hand.Step), Is.EqualTo(("MOVE p2 TO (100, 20)", TdlStep.Idle)));

            // A road goes on from there.
            Assert.That(Press("p2"), Is.True);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Clicked));
            Assert.That((_hand.Handle, _hand.CanClick), Is.EqualTo((TdlHandle.Spine, true)));
            Assert.That(_hand.Click(), Is.EqualTo(TdlClick.Started));
            Assert.That(Click(160f, 20f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(_editor.Roads, Has.Count.EqualTo(2));
        }

        // With both of its ends, so that the others come along.
        [Test]
        public void ARoadIsDraggedByItsSpine()
        {
            Begin(Road + " DEFINE road b FROM p2, (180, 60) WITH two");
            var before = Describe(_editor);
            Assert.That(PressRoad("a", new Vector2(50f, 0f)), Is.True);
            _hand.Drag(new Vector2(52f, -12f));
            Assert.That((_hand.Mover.Target - _hand.Mover.Origin, _hand.Mover.Dragged.Single()),
                Is.EqualTo((new Vector2(2f, -12f), (object)BrushHand.GetLine(FindRoad("a")))));
            Assert.That((FindPoint("p2").Position, News.Count()), Is.EqualTo((new Vector2(102f, -12f), 0)));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(News, Is.EqualTo(new[] { "MOVE a BY (2, -12)" }));
            Assert.That(FindPoint("p2").Position, Is.EqualTo(new Vector2(102f, -12f)));
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(before));
            _editor.Run("MOVE a BY (2, -12)");

            // Where the next one would be too short it stays.
            before = Describe(_editor);
            PressRoad("a", new Vector2(50f, -12f));
            _hand.Drag(new Vector2(124f, 58f));
            Assert.That(Describe(_editor), Is.EqualTo(before));
            Assert.That((_hand.Release(), _hand.Step), Is.EqualTo((ManipulatorResult.Canceled, TdlStep.Idle)));
        }

        // Slope --------------------
        // From the road before, in steps of 45 degrees, but never back over it.
        [TestCase("p1", -50f, -10f, 0f)]
        [TestCase("p2", 90f, 60f, 0f)]
        [TestCase("p2", 70f, 90f, 45f)]
        [TestCase("p2", 90f, 10f, -45f)]
        [TestCase("p2", 20f, 50f, 90f)]
        [TestCase("p2", 60f, -30f, -90f)]
        [TestCase("p1", 20f, -42f, 90f)]
        [TestCase("p2", 0f, 30f, 135f)]
        [TestCase("p2", 10f, -30f, -135f)]
        [TestCase("p2", 10f, 6f, 135f, TestName = "NotBackOverTheRoad")]
        public void ARoadTurnsInSteps(string point, float x, float y, float turn)
        {
            Begin("DEFINE road a FROM (0, 0), (40, 20) WITH two");
            var pointer = new Vector2(x, y);
            Assert.That(_hand.Align(pointer), Is.Null);
            Click(point);
            var (start, ahead) = (FindPoint(point).Position, new Vector2(2f, 1f) * (point == "p1" ? -1f : 1f));
            var way = _hand.Align(pointer).Value - start;
            Assert.That(MathF.Atan2(ahead.X * way.Y - ahead.Y * way.X, Vector2.Dot(ahead, way)) * 180f / MathF.PI,
                Is.EqualTo(turn).Within(0.001f));
            // No other place on the way is nearer.
            Assert.That(Vector2.Dot(pointer - start - way, way), Is.EqualTo(0f).Within(0.01f));

            var place = start + way;
            Assert.That(Click(place.X, place.Y), Is.EqualTo(TdlClick.Drawn));
            Assert.That(_editor.Junctions, Has.Count.EqualTo(turn == 0f ? 0 : 1), "in one line there is no Junction");
            // The next one goes on in the same way.
            var next = place + Vector2.Normalize(way) * 30f;
            Assert.That(Vector2.Distance(_hand.Align(next).Value, next), Is.LessThan(0.001f));
        }

        // Of every road at a point, as long as nothing lies there already.
        [Test]
        public void TheNearestFreeWayCounts()
        {
            Begin("DEFINE road a FROM (0, 0), (50, 0), (100, 0) WITH two DEFINE road b FROM (90, 60), p2 WITH two "
                + "DEFINE road c FROM (200, 0), (250, 0), (250, 50) WITH two DEFINE point free AS (0, 200)");
            Click("p2");
            // Straight on from b, and straight across a, but not along either half of a.
            CheckAlign(23f, -40f, (23.23f, -40.15f), 0.01f);
            CheckAlign(50f, -30f, (50f, -30f));
            CheckAlign(95f, 1f, (80.69f, -20.46f), 0.01f);
            _hand.Cancel();
            Click("p6");
            CheckAlign(300f, -3f, (300f, 0f));
            CheckAlign(253f, -40f, (250f, -40f));
            CheckAlign(290f, 38f, (289f, 39f));
            _hand.Cancel();
            Click("free");
            Assert.That(_hand.Align(new Vector2(30f, 200f)), Is.Null);
            _hand.Cancel();
            // In the middle of a road it goes to both sides.
            Click("r1", 20f);
            CheckAlign(22f, 30f, (20f, 30f));
            CheckAlign(-5f, -28f, (-6.5f, -26.5f));
        }

        private void CheckAlign(float x, float y, (float X, float Y) expected, float tolerance = 0.1f)
        {
            var place = _hand.Align(new Vector2(x, y));
            Assert.That(place.HasValue, Is.True);
            TrafficFixture.CheckNear(place.Value, new Vector2(expected.X, expected.Y), tolerance);
        }

        [Test]
        public void SelectedLanesTurnInSteps()
        {
            Begin(Road);
            // In the middle no way leads along the road.
            ClickLane("a", 50f, 3);
            CheckAlign(80f, -40f, (82.75f, -37.25f));
            CheckAlign(52f, -40f, (50f, -40f));
            CheckAlign(90f, -6f, (70.75f, -25.25f), 0.01f);
            Assert.That(Click(82.75f, -37.25f), Is.EqualTo(TdlClick.Drawn));
            _hand.Cancel();
            _editor.Undo();
            foreach (var (along, x) in new[] { (100f, 140f), (0f, -40f) })
            {
                ClickLane("a", along, 3);
                CheckAlign(x, -9f, (x, -4.5f), 0.001f);
                CheckAlign(x < 0f ? -30f : 130f, -40f, (x < 0f ? -32.75f : 132.75f, -37.25f), 0.001f);
                Assert.That(Click(x, -4.5f), Is.EqualTo(TdlClick.Drawn));
                _hand.Cancel();
            }
        }

        // The road gets longer or shorter in its own line or turns in steps, and one that is dragged glides along it.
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
            foreach (var place in new[] { new Vector2(-30f, 5f), new Vector2(10f, -20f), new Vector2(-21f, -8f) })
                _hand.Drag(place);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            TrafficFixture.CheckNear(FindPoint("p1").Position, new Vector2(-20f, -10f), 0.001f);

            // At a corner it is the line of the nearer road, or of one that turns from it.
            Press("p2");
            foreach (var (pointer, expected) in new[]
            {
                ((43f, 5f), (40f, 5f)), ((60f, 29f), (59.6f, 29.8f)), ((14f, 52f), (13f, 53f)),
                // Half a turn from a, as it lies now.
                ((30f, -32f), (31.6f, -27.2f)),
            })
            {
                _hand.Drag(new Vector2(pointer.Item1, pointer.Item2));
                TrafficFixture.CheckNear(
                    FindPoint("p2").Position, new Vector2(expected.Item1, expected.Item2), 3f);
                Assert.That(IsKept(FindPoint("p2").Position), Is.True, $"{FindPoint("p2").Position}");
            }
            _hand.Cancel();

            PressRoad("b", new Vector2(40f, 50f));
            foreach (var (pointer, expected) in new[] { ((44f, 61f), (40f, 61f)), ((70f, 55f), (70f, 50f)) })
            {
                _hand.Drag(new Vector2(pointer.Item1, pointer.Item2));
                TrafficFixture.CheckNear(_hand.Mover.Target, new Vector2(expected.Item1, expected.Item2), 1e-4f);
            }
            _hand.Cancel();
            Press("free");
            _hand.Drag(new Vector2(3f, 203f));
            Assert.That(FindPoint("free").Position, Is.EqualTo(new Vector2(3f, 203f)));

            // From p1 as a lies now, or from p3 as b does, turned by any number of steps.
            static bool IsKept(Vector2 place) => IsStep(place - new Vector2(-20f, -10f), new Vector2(2f, 1f))
                || IsStep(place - new Vector2(40f, 80f), Vector2.UnitY);
            static bool IsStep(Vector2 way, Vector2 other)
            {
                var angle = (MathF.Atan2(way.Y, way.X) - MathF.Atan2(other.Y, other.X)) * 4f / MathF.PI;
                return MathF.Abs(angle - MathF.Round(angle)) < 0.001f;
            }
        }

        // Curves --------------------
        // The first click after the start tells where the road is pulled to, and is no text yet.
        [Test]
        public void ACurveNeedsAThirdClick()
        {
            Begin();
            _hand.SpineType = SpineType.Quadratic;
            Assert.That((_hand.AwaitsBend, _hand.NextSpine.Count), Is.EqualTo((false, 0)));
            Assert.That(Click(0f, 0f), Is.EqualTo(TdlClick.Started));
            Assert.That((_hand.AwaitsBend, _hand.Bend), Is.EqualTo((true, (Vector2?)null)));
            Assert.That(Click(0.5f, 0.5f), Is.EqualTo(TdlClick.Refused), "too near to tell a direction");
            Assert.That(Click(40f, 0f), Is.EqualTo(TdlClick.Bent));
            Assert.That((_hand.Step, _hand.AwaitsBend, _hand.Bend), Is.EqualTo(
                (TdlStep.DrawSpine, false, (Vector2?)new Vector2(40f, 0f))));
            Assert.That(News.Count(), Is.EqualTo(1));

            // It is known before how the road will go. One that is refused can still end somewhere else.
            Assert.That(Click(2f, 3f), Is.EqualTo(TdlClick.Refused));
            _hand.Point(new Detection<Vector2>(new Vector2(40f, 40f)));
            var way = _hand.NextSpine;
            Assert.That((way[0], way[^1], way.Count > 10), Is.EqualTo((Vector2.Zero, new Vector2(40f, 40f), true)));
            Assert.That(_hand.Click(), Is.EqualTo(TdlClick.Drawn));
            Assert.That(News.Last(), Is.EqualTo("DEFINE road r1 FROM p1, p2 WITH t1, quadratic((40, 0))"));
            Assert.That(BrushHand.GetLine(FindRoad("r1")).Hinges.Select(hinge => hinge.Position), Is.EqualTo(way));

            // The next one is pulled to another place, which cannot lie back over the road.
            Assert.That((_hand.AwaitsBend, Click(40f, 20f)), Is.EqualTo((true, TdlClick.Refused)));
            Assert.That(Click(40f, 80f), Is.EqualTo(TdlClick.Bent));
            Assert.That(Click("r1", 12f, 5f), Is.EqualTo(TdlClick.Refused).Or.EqualTo(TdlClick.Joined));
            _hand.Cancel();
            Assert.That((_hand.Step, _hand.Bend, _hand.AwaitsBend), Is.EqualTo(
                (TdlStep.Idle, (Vector2?)null, false)));
            CheckSentences(_editor);
        }

        [Test]
        public void TheSpineTypeChangesOnTheWay()
        {
            Begin();
            Assert.That(() => _hand.SpineType = (SpineType)7, Throws.InstanceOf<ArgumentOutOfRangeException>());
            Click(0f, 0f);
            _hand.SpineType = SpineType.Quadratic;
            Assert.That(Click(30f, 20f), Is.EqualTo(TdlClick.Bent));
            _hand.SpineType = SpineType.Straight;
            Assert.That((_hand.Bend, _hand.NextSpine.Count), Is.EqualTo(((Vector2?)null, 2)));
            Assert.That(Click(60f, 0f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(News.Last(), Is.EqualTo("DEFINE road r1 FROM p1, p2 WITH t1"));

            // A bend goes with its start, and does not come back with it.
            _hand.SpineType = SpineType.Quadratic;
            Assert.That(Click(90f, 10f), Is.EqualTo(TdlClick.Bent));
            _editor.Run("DROP p2");
            Assert.That((_hand.Step, _hand.Bend), Is.EqualTo((TdlStep.Idle, (Vector2?)null)));
            _editor.Undo();
            Click("p2");
            Assert.That((_hand.AwaitsBend, _hand.Bend), Is.EqualTo((true, (Vector2?)null)));

            // Neither does it with lanes.
            _hand.Cancel();
            ClickLane("r1", 60f, 1);
            Assert.That(Click(90f, -20f), Is.EqualTo(TdlClick.Bent));
            _editor.Run("DROP r1");
            Assert.That((_hand.Step, _hand.Bend), Is.EqualTo((TdlStep.Idle, (Vector2?)null)));
            Click(200f, 0f);
            Assert.That((_hand.AwaitsBend, _hand.Bend), Is.EqualTo((true, (Vector2?)null)));
        }

        // The click after the lanes is the bend, and the road leaves in the direction of it.
        [TestCase(50f), TestCase(100f), TestCase(0f)]
        public void ACurveBranchesOffLanes(float along)
        {
            Begin(Road);
            _hand.SpineType = SpineType.Quadratic;
            var sign = along == 0f ? -1f : 1f;
            Assert.That(ClickLane("a", along, 3), Is.EqualTo(TdlClick.Selected));
            Assert.That((_hand.Step, _hand.AwaitsBend), Is.EqualTo((TdlStep.SelectLanes, true)));
            Assert.That(Click(along + 0.2f, -4.6f), Is.EqualTo(TdlClick.Refused));
            Assert.That(Click(along + 40f * sign, -20f), Is.EqualTo(TdlClick.Bent));
            Assert.That((_hand.Step, _hand.Lanes != null), Is.EqualTo((TdlStep.DrawSpine, true)));
            // Where it ends does not matter for that any more.
            Assert.That(Click(along + 30f * sign, -70f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(News.Last(), Does.EndWith(
                $", quadratic(({along + 40f * sign}, -20))  -- p{(along == 50f ? 5 : 4)}"));
            var ramp = _editor.Roads[^1];
            TrafficFixture.CheckNear(BrushHand.GetLine(ramp).From.Position, new Vector2(along, -4.5f));
            Assert.That(ramp.Lanes.Single().Previous.Concat(ramp.Lanes.Single().Next).Count(), Is.EqualTo(1));
            Assert.That((_hand.AwaitsBend, _hand.Bend), Is.EqualTo((true, (Vector2?)null)));
            BrushHand.CheckGround(_editor.Roads.ToArray(), _editor.Junctions.ToArray());
            CheckSentences(_editor);
        }

        // The place where it is taken stays under the pointer, also near an end and on a curve.
        [TestCase("", 50f, 10f), TestCase("", 30f, -8f), TestCase("", 80f, 6f)]
        [TestCase(", quadratic((50, 40))", 50f, 12f), TestCase(", quadratic((50, 40))", 40f, -25f)]
        [TestCase(", cubic((30, 20), (70, -20))", 60f, 7f)]
        public void ARoadIsBentByItsSpine(string curve, float along, float way)
        {
            Begin(Road + curve);
            var (road, before) = (FindRoad("a"), Describe(_editor));
            var start = road.Spine.GetPosition((along, 0f));
            _hand.IsBending = true;
            Assert.That(PressRoad("a", start), Is.True);
            Assert.That((_hand.Step, _hand.Change, _hand.Marked),
                Is.EqualTo((TdlStep.ModifySpine, ((Avenue, Template)?)null, (object)null)));
            _hand.Drag(start + new Vector2(0.1f, 0.1f));
            Assert.That(_hand.Bending?.Spine.Count ?? 2, Is.EqualTo(BrushHand.GetLine(road).Hinges.Count));

            foreach (var part in new[] { 0.5f, 1f }) _hand.Drag(start + new Vector2(0f, way * part));
            var bending = _hand.Bending.Value;
            Assert.That((bending.Road, _hand.CanChange, News.Count()), Is.EqualTo((road, true, 0)));
            Assert.That(BrushHand.GetLine(road).Hinges.Select(hinge => hinge.Position), Is.EqualTo(bending.Spine));
            var dragged = Describe(_editor);
            Assert.That(bending.Spine.Min(place => Vector2.Distance(place, start + new Vector2(0f, way))),
                Is.LessThan(0.6f));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That((News.Count(), _hand.Step, Describe(_editor)), Is.EqualTo((1, TdlStep.Idle, dragged)));
            Assert.That(News.Single(), curve == "" ? Does.Match(@"^APPLY quadratic\(.*\) TO a$")
                : Does.Match($@"^MOVE a\.handles\[{(curve.Contains("cubic") ? 1 : 0)}\] TO \(.*\)$"));
            Assert.That(BrushHand.GetLine(road).Hinges.Select(hinge => hinge.Position), Is.EqualTo(bending.Spine));
            CheckSentences(_editor);
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(before));
        }

        // A click with the same key goes on from there, and a point is still moved.
        [Test]
        public void OnlyADragBends()
        {
            Begin(Road);
            _hand.IsBending = true;
            Assert.That(PressRoad("a", new Vector2(50f, 0f)), Is.True);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Clicked));
            Assert.That((_hand.Step, _hand.Click()), Is.EqualTo((TdlStep.Idle, TdlClick.Started)));
            _hand.Cancel();
            Press("p2");
            Assert.That(_hand.Step, Is.EqualTo(TdlStep.Move));
            _hand.Cancel();

            // Whoever only wants to move roads gets nothing else.
            _hand.Jobs = TdlJobs.All & ~TdlJobs.Modify;
            Assert.That((PressRoad("a", new Vector2(50f, 0f)), _hand.Step), Is.EqualTo((false, TdlStep.Idle)));
            _hand.IsBending = false;
            Assert.That((PressRoad("a", new Vector2(50f, 0f)), _hand.Step), Is.EqualTo((true, TdlStep.Move)));
        }

        [Test]
        public void ABendIsDragged()
        {
            Begin("DEFINE road a FROM (0, 0), (100, 0) WITH two, quadratic((50, 60)) "
                + "DEFINE road b FROM p2, (180, 0) WITH two");
            var (road, before) = (FindRoad("a"), Describe(_editor));
            Assert.That(PressBend("a"), Is.True);
            Assert.That((_hand.Step, _hand.CanClick), Is.EqualTo((TdlStep.ModifySpine, false)));
            _hand.Drag(new Vector2(60f, 34f));
            Assert.That((_hand.Bending?.Bend, _hand.Bending?.Road), Is.EqualTo((new Vector2(60f, 34f), road)));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(News, Is.EqualTo(new[] { "MOVE a.handles[0] TO (60, 34)" }));

            // Nothing is there to click, and a handle that the curve does not have is none.
            PressBend("a");
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Clicked));
            Assert.That((_hand.Handle, _hand.Click()), Is.EqualTo((TdlHandle.Bend, TdlClick.None)));
            _hand.IsDeleting = true;
            Assert.That((_hand.Marked, _hand.CanClick, _hand.Click()),
                Is.EqualTo(((object)null, false, TdlClick.None)));
            _hand.IsDeleting = false;
            _hand.Point(new Detection<Vector2>(Vector2.Zero), RoadHandle.OfBend(road, 1));
            Assert.That(_hand.Handle, Is.EqualTo(TdlHandle.Ground));
            _hand.Point(new Detection<Vector2>(Vector2.Zero), RoadHandle.OfBend(FindRoad("b")));
            Assert.That(_hand.Handle, Is.EqualTo(TdlHandle.Ground));
            Assert.That(() => RoadHandle.OfBend(road, -1), Throws.InstanceOf<ArgumentOutOfRangeException>());

            // Where it does not fit it stays, and says why.
            before = Describe(_editor);
            PressBend("a");
            _hand.Drag(new Vector2(101f, 12f));
            Assert.That(_hand.CanChange, Is.False);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That((_hand.Refusal != null, Describe(_editor), _hand.Step),
                Is.EqualTo((true, before, TdlStep.Idle)));
            // It stops where it did fit the last time.
            PressBend("a");
            foreach (var place in new Vector2[] { new(60f, 30f), new(101f, 12f) }) _hand.Drag(place);
            Assert.That((GetBend("a"), _hand.Bending?.Bend, _hand.CanChange), Is.EqualTo(
                (new Vector2(60f, 30f), (Vector2?)new Vector2(101f, 12f), false)));
            Assert.That((_hand.Release(), News.Last()), Is.EqualTo(
                (ManipulatorResult.Dragged, "MOVE a.handles[0] TO (60, 30)")));
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(before));
            // And back again, there is nothing to write.
            PressBend("a");
            foreach (var place in new Vector2[] { new(60f, 30f), new(60f, 34f) }) _hand.Drag(place);
            Assert.That((_hand.Release(), Describe(_editor)), Is.EqualTo((ManipulatorResult.Clicked, before)));

            PressBend("a");
            _hand.Drag(new Vector2(60f, 30f));
            _hand.Cancel();
            Assert.That((Describe(_editor), _hand.Bending), Is.EqualTo((before,
                ((Avenue, IReadOnlyList<Vector2>, Vector2)?)null)));
        }

        private Vector2 GetBend(string road) => BrushHand.GetLine(FindRoad(road)).ShaperEntry.Handles[0].Position;

        // A road that went straight on into the next one gets a Junction as soon as it does not any more, and loses it.
        [TestCase("Cancel"), TestCase("Dispose"), TestCase("Undo"), TestCase("Release")]
        public void ABendOnItsWayIsPutBack(string end)
        {
            Begin("DEFINE road a FROM (0, 0), (60, 0) WITH two DEFINE road b FROM p2, (120, 0) WITH two");
            var (before, count) = (Describe(_editor), 0);
            _editor.Joined += _ => count++;
            _hand.IsBending = true;
            PressRoad("a", new Vector2(30f, 0f));
            _hand.Drag(new Vector2(30f, 8f));
            Assert.That((_editor.Junctions.Count, count, GetBend("a")), Is.EqualTo((1, 1, new Vector2(30f, 16f))));
            var junction = _editor.Junctions.Single();
            _hand.Drag(new Vector2(30f, 9f));
            Assert.That((_editor.Junctions.Single(), count), Is.EqualTo((junction, 1)));
            var dragged = Describe(_editor);

            // The next text finds everything as it was, and the drag goes on.
            _editor.Run("DEFINE point free AS (0, 90)");
            Assert.That((Describe(_editor), junction.IsDisposed), Is.EqualTo((before, true)));
            Assert.That(BrushHand.GetLine(FindRoad("a")).ShaperEntry, Is.Null);
            _hand.Drag(new Vector2(30f, 9f));
            Assert.That((_hand.Step, Describe(_editor)), Is.EqualTo((TdlStep.ModifySpine, dragged)));
            if (end == "Release")
            {
                Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
                Assert.That((News.Last(), Describe(_editor)), Is.EqualTo(("APPLY quadratic((30, 18)) TO a", dragged)));
                return;
            }

            if (end == "Cancel") _hand.Cancel();
            else if (end == "Dispose") _hand.Dispose();
            else
            {
                _editor.Undo();
                Assert.That(Describe(_editor), Is.EqualTo(before));
                return;
            }
            Assert.That((Describe(_editor), News.Count()), Is.EqualTo((before, 1)));
        }

        // The same for shoulders. Someone else can end the road meanwhile, or lock a part of it.
        [Test]
        public void AShoulderOnItsWayIsPutBack()
        {
            Begin("DEFINE road a FROM (0, 0), (60, 0) WITH four DEFINE road b FROM p2, (60, 60) WITH two");
            var (before, road) = (Describe(_editor), FindRoad("a"));
            Pull("a", true, 2f, isReleased: false);
            Assert.That((road.Shoulder, Describe(_editor) == before), Is.EqualTo((3f, false)));
            _editor.Run("DEFINE point free AS (0, 90)");
            Assert.That((Describe(_editor), _hand.Step), Is.EqualTo((before, TdlStep.ModifyShoulder)));
            _hand.Drag(new Vector2(0f, -30f));
            Assert.That(road.Shoulder, Is.EqualTo(5f));
            _hand.Cancel();
            Assert.That(Describe(_editor), Is.EqualTo(before));

            ((Node)FindPoint("p2")).IsLocked = true;
            Pull("a", true, 2f, isReleased: false);
            Assert.That(Describe(_editor), Is.EqualTo(before), "only the text can tell whether that goes");
            _hand.Cancel();
            ((Node)FindPoint("p2")).IsLocked = false;

            Pull("a", true, 2f, isReleased: false);
            road.Dispose();
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That((_hand.Step, _editor.Roads.Count), Is.EqualTo((TdlStep.Idle, 1)));
        }

        // A curve starts somewhere else as it gets wider, but the pointer means the same as before.
        [Test]
        public void AShoulderOfACurveFollowsThePointer()
        {
            Begin("DEFINE road b FROM (-60, 0), (0, 0) WITH four DEFINE road c FROM p2, (60, 0) WITH four "
                + "DEFINE road a FROM p2, (-20, 60) WITH two, quadratic((40, 30))");
            _hand.ShoulderStep = 0f;
            var road = FindRoad("a");
            var start = road.Spine.GetPosition((0f, 0f));
            Pull("a", true, 1.5f, isReleased: false);
            Assert.That(Vector2.Distance(road.Spine.GetPosition((0f, 0f)), start), Is.GreaterThan(1f));
            Assert.That(road.Shoulder, Is.EqualTo(2.5f).Within(0.001f));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(FindRoad("a").Shoulder, Is.EqualTo(2.5f).Within(0.001f));
        }

        // Its line stays, and is straight again, unless it has ended as well.
        [TestCase(true), TestCase(false)]
        public void ARoadCanEndOnItsWay(bool isLineEnding)
        {
            Begin(Road);
            var (road, line) = (FindRoad("a"), BrushHand.GetLine(FindRoad("a")));
            _hand.IsBending = true;
            PressRoad("a", new Vector2(50f, 0f));
            _hand.Drag(new Vector2(50f, 8f));
            Assert.That(line.ShaperEntry, Is.Not.Null);
            road.Dispose();
            if (isLineEnding) line.Dispose();
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That((line.IsDisposed || line.ShaperEntry == null, _hand.Step), Is.EqualTo((true, TdlStep.Idle)));
        }

        // Another text that bends the road or takes it away ends the drag.
        [TestCase("MOVE a.handles[0] TO (50, 50)"), TestCase("MOVE p2 TO (100, 5)"), TestCase("DROP a")]
        [TestCase("APPLY four TO a")]
        public void ATextEndsABend(string text)
        {
            Begin("DEFINE road a FROM (0, 0), (100, 0) WITH two, quadratic((50, 60))");
            PressBend("a");
            _hand.Drag(new Vector2(60f, 34f));
            _editor.Run(text);
            var after = Describe(_editor);
            Assert.That((_hand.Step, _hand.Release()), Is.EqualTo((TdlStep.Idle, ManipulatorResult.None)));
            Assert.That(Describe(_editor), Is.EqualTo(after));
        }

        // Of the roads at both of its ends, and of the road itself. A bend and an end can also be put where the road
        // turns by a round angle.
        [Test]
        public void ABendKeepsTheSlope()
        {
            Begin("DEFINE road a FROM (0, 0), (60, 40) WITH two DEFINE road b FROM p2, (60, 120) WITH two "
                + "DEFINE road c FROM (-50, 0), p1 WITH two");
            _hand.Mover.Snap = place => _hand.Align(place) ?? place;
            _hand.IsBending = true;
            PressRoad("a", new Vector2(30f, 20f));
            // Straight on from c, straight on into b, and half a turn from c.
            foreach (var (pointer, expected) in new[]
            {
                ((38f, 11f), (46f, 0f)), ((44f, 10f), (60f, 1f)), ((26f, 24f), (22f, 28f)),
            })
            {
                _hand.Drag(new Vector2(pointer.Item1, pointer.Item2));
                var (place, near) = (_hand.Bending.Value.Bend, new Vector2(expected.Item1, expected.Item2));
                TrafficFixture.CheckNear(place, near, 6f);
                Assert.That(new[] { place.Y, place.X - 60f, place.X - place.Y, place.X + place.Y - 100f, place.X * 2f
                    - place.Y * 3f }.Min(MathF.Abs), Is.LessThan(0.01f), $"{place}");
            }
            // As the road goes now, but not turned from that: the pointer is half as far as the bend.
            _hand.Drag(new Vector2(30.2f, 20.6f));
            var bend = _hand.Bending.Value.Bend;
            Assert.That(bend.X * 2f, Is.EqualTo(bend.Y * 3f).Within(0.01f));
            _hand.Drag(new Vector2(35f, 6f));
            TrafficFixture.CheckNear(_hand.Bending.Value.Bend, new Vector2(40f, 0f));
            _hand.Cancel();

            // Without other roads it only keeps its way.
            _editor.Run("DEFINE road d FROM (200, 0), (260, 0) WITH two");
            PressRoad("d", new Vector2(230f, 0f));
            _hand.Drag(new Vector2(228f, 11f));
            TrafficFixture.CheckNear(_hand.Bending?.Bend ?? new Vector2(226f, 0f), new Vector2(226f, 0f));
            _hand.Cancel();

            // The end of a curve, seen from its bend.
            _hand.SpineType = SpineType.Quadratic;
            _hand.IsBending = false;
            Click("p3");
            CheckAlign(63f, 160f, (60f, 160f), 0.001f);
            Assert.That(Click(60f, 160f), Is.EqualTo(TdlClick.Bent));
            CheckAlign(102f, 157f, (102f, 160f), 0.001f);
            CheckAlign(92f, 190f, (91f, 191f), 0.001f);
            CheckAlign(61f, 100f, (60f, 160f), 60f);
            Assert.That(Click(102f, 160f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(_editor.Junctions.Count, Is.EqualTo(2), "it goes straight on from b");
            _hand.Cancel();
            Press("p7");
            _hand.Drag(new Vector2(130f, 164f));
            TrafficFixture.CheckNear(FindPoint("p7").Position, new Vector2(130f, 160f), 0.001f);
            _hand.Drag(new Vector2(95f, 199f));
            TrafficFixture.CheckNear(FindPoint("p7").Position, new Vector2(97f, 197f), 0.001f);
            _hand.Cancel();
        }

        private bool PressBend(string road)
        {
            var place = BrushHand.GetLine(FindRoad(road)).ShaperEntry.Handles[0].Position;
            _hand.Point(new Detection<Vector2>(place), RoadHandle.OfBend(FindRoad(road)));
            Assert.That(_hand.Handle, Is.EqualTo(TdlHandle.Bend));
            return _hand.Press(place);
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
            Assert.That((_hand.Press(Vector2.Zero), _hand.Step), Is.EqualTo((false, TdlStep.Idle)));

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
            Assert.That((_hand.Step, _hand.Release()), Is.EqualTo((TdlStep.Idle, ManipulatorResult.None)));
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
                Is.EqualTo((TdlStep.Idle, 1, false)));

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
                Is.EqualTo((true, true, TdlStep.Idle)));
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
