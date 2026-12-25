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
    // One tool at a time, from what it waits for first to what its clicks make.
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
        private (TdlTool, TdlStep) State => (_hand.Tool, _hand.Step);

        private void Begin(string text = "", TdlTool tool = TdlTool.Idle)
        {
            _editor = CreateEditor(text);
            _hand = new TdlManipulator(_editor, BrushHand.TwoWay);
            _hand.Mover.DragDistance = 0.5f;
            _count = _editor.Sentences.Count;
            _hand.Take(tool);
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
        private TdlClick Click(Detection<Vector2> detection, LanePick lane = null)
        {
            _hand.Point(detection, lane);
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
            var avenue = FindRoad(road);
            var place = new LanePick(avenue, along, avenue.Lanes[lane]);
            return Click(new Detection<Vector2>(place.Position), place);
        }

        private bool Press(string point) => _hand.Press(
            FindPoint(point).Position, new Detection<Vector2>(FindPoint(point).Position, FindPoint(point)));


        // Machine --------------------
        // It is the tree of the diagram, in which Create and Extend come to the same nodes.
        [Test]
        public void TheStatesAreThoseOfTheDiagram()
        {
            Begin();
            var nodes = new List<StateNode>();
            Assert.That(Write(_hand.Root), Is.EqualTo(
                "Manipulator/DirectTransitioner(Idle, "
                + "Create/MatrixTransitioner(Draw Spine, Construct/Selector(Joint, Normal)), "
                + "Extend/MatrixTransitioner(Select Lanes, Draw Spine, Construct/Selector(Joint, Normal)), Move)"));
            Assert.That(nodes.Distinct().GroupBy(node => node.Id).Select(group => group.Count()), Is.All.EqualTo(1));

            string Write(StateNode node)
            {
                nodes.Add(node);
                return node.Children.Count == 0 ? node.Id : $"{node.Id}/{node.Transitioner.GetType().Name}("
                    + string.Join(", ", node.Children.Cast<StateNode>().Select(Write)) + ")";
            }
        }

        [Test]
        public void NothingHappensWithoutATool()
        {
            Begin(Road);
            var before = Describe(_editor);
            Assert.That(State, Is.EqualTo((TdlTool.Idle, TdlStep.None)));
            Assert.That(Click(10f, 40f), Is.EqualTo(TdlClick.None));
            Assert.That(ClickLane("a", 50f, 3), Is.EqualTo(TdlClick.None));
            Assert.That((Press("p1"), _hand.Release()), Is.EqualTo((false, ManipulatorResult.None)));
            _hand.Drag(new Vector2(0f, 30f));
            Assert.That((_hand.Lanes, _hand.PointedLane, _hand.Next.HasValue), Is.EqualTo(
                ((LanePick)null, (LanePick)null, false)));
            Assert.That(Describe(_editor), Is.EqualTo(before));
        }

        [TestCase(TdlTool.Idle, TdlStep.None)]
        [TestCase(TdlTool.Create, TdlStep.DrawSpine)]
        [TestCase(TdlTool.Extend, TdlStep.SelectLanes)]
        [TestCase(TdlTool.Move, TdlStep.None)]
        public void EachToolBeginsFromItsStart(TdlTool tool, TdlStep step)
        {
            foreach (var other in Enum.GetValues(typeof(TdlTool)).Cast<TdlTool>())
            {
                Begin(Road, other);
                if (other == TdlTool.Create) Click(10f, 40f);
                else if (other == TdlTool.Extend) ClickLane("a", 50f, 3);
                else if (other == TdlTool.Move)
                {
                    Assert.That(Press("p1"), Is.True);
                    _hand.Drag(new Vector2(0f, 20f));
                }

                // Also when it was there already.
                _hand.Take(tool);
                Assert.That(State, Is.EqualTo((tool, step)));
                Assert.That((_hand.Lanes, _hand.Next.HasValue), Is.EqualTo(((LanePick)null, false)));
                Assert.That(_hand.Mover.State, Is.EqualTo(ManipulatorState.Idle));
                Assert.That(FindPoint("p1").Position, Is.EqualTo(Vector2.Zero));
                Assert.That(News, Is.Empty);
                TearDown();
            }
        }

        // Create --------------------
        [Test]
        public void CreateDrawsFromPointToPoint()
        {
            Begin(tool: TdlTool.Create);
            Assert.That(Click(0f, 0f), Is.EqualTo(TdlClick.Started));
            Assert.That(_hand.Next, Is.EqualTo((Vector2.Zero, BrushHand.TwoWay)));
            Assert.That(Click(60f, 0f), Is.EqualTo(TdlClick.Drawn));
            _hand.Template = BrushHand.Wide;
            Assert.That(Click(90f, 40f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(State, Is.EqualTo((TdlTool.Create, TdlStep.DrawSpine)));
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
                + "DEFINE point free AS (50, 60) DEFINE line guide FROM (0, 90), (100, 90)", TdlTool.Create);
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
            Assert.That(State, Is.EqualTo((TdlTool.Create, TdlStep.DrawSpine)));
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
            Begin(Road, TdlTool.Create);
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

        // First point --------------------
        [TestCase("Cancel"), TestCase("Take the same"), TestCase("Take another"), TestCase("Dispose")]
        public void AFirstPointIsTakenBackWhenNothingCameOfIt(string end)
        {
            foreach (var isOnRoad in new[] { false, true })
            {
                Begin(Road, TdlTool.Create);
                var before = Describe(_editor);
                Assert.That(isOnRoad ? Click("a", 40f, 2f) : Click(10f, 40f), Is.EqualTo(TdlClick.Started));
                Assert.That(News, Is.Not.Empty);
                End(end);
                Assert.That((Describe(_editor), News.Count()), Is.EqualTo((before, 0)));
                TearDown();
            }
        }

        private void End(string end)
        {
            if (end == "Cancel") _hand.Cancel();
            else if (end == "Take the same") _hand.Take(_hand.Tool);
            else if (end == "Take another") _hand.Take(TdlTool.Move);
            else _hand.Dispose();
        }

        // Its text is not the last one any more, or somebody else has put it.
        [TestCase("a road"), TestCase("a text"), TestCase("another point")]
        public void AFirstPointStaysWhenItIsNeeded(string reason)
        {
            Begin("DEFINE point free AS (50, 60)", TdlTool.Create);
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
            Begin(tool: TdlTool.Create);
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
            Begin(tool: TdlTool.Create);
            _editor.HistoryLimit = 0;
            Click(10f, 40f);
            _hand.Cancel();
            Assert.That((News.Count(), State), Is.EqualTo((1, (TdlTool.Idle, TdlStep.None))));
        }

        // Extend --------------------
        [Test]
        public void ExtendDrawsFromSelectedLanes()
        {
            Begin(Road, TdlTool.Extend);
            // Nothing can be drawn before.
            Assert.That(Click(50f, 60f), Is.EqualTo(TdlClick.None));
            Assert.That(Click("p1"), Is.EqualTo(TdlClick.None));

            var before = Describe(_editor);
            Assert.That(ClickLane("a", 40f, 3), Is.EqualTo(TdlClick.Selected));
            Assert.That((State, News.Count()), Is.EqualTo(((TdlTool.Extend, TdlStep.SelectLanes), 0)));
            Assert.That(Describe(_editor), Is.EqualTo(before));
            _hand.Point(new Detection<Vector2>(new Vector2(80f, -40f)));
            Assert.That(_hand.Next?.Start, Is.EqualTo(new Vector2(40f, -4.5f)));

            // One click draws the road, and the next one goes on with the same lane.
            Assert.That(Click(80f, -40f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(State, Is.EqualTo((TdlTool.Extend, TdlStep.DrawSpine)));
            Assert.That(News, Is.EqualTo(new[]
            {
                "DEFINE point p3 ON a AT 40", "SPLIT a AT p3 INTO a, r1",
                "DEFINE point p4 ON a AT 0 FROM last SIDE 4.5",
                "DEFINE template t1 AS (0f) WIDTH 3 SHOULDER 1", "DEFINE road r2 FROM p4, (80, -40) WITH t1  -- p5",
            }));
            Assert.That(Click(130f, -40f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(_editor.Roads[^1].Lanes, Has.Count.EqualTo(1));

            // Another road is the end, and the next one needs lanes again.
            Assert.That(Click("p2"), Is.EqualTo(TdlClick.Joined));
            Assert.That(State, Is.EqualTo((TdlTool.Extend, TdlStep.SelectLanes)));
            Assert.That((_hand.Lanes, _hand.Next.HasValue), Is.EqualTo(((LanePick)null, false)));
            Assert.That(Click(130f, 60f), Is.EqualTo(TdlClick.None));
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
            Begin(Road, TdlTool.Extend);
            foreach (var lane in clicks.Split(' ').Select(int.Parse))
                Assert.That(ClickLane("a", 50f, lane), Is.EqualTo(TdlClick.Selected));
            Assert.That(_hand.Lanes?.Lanes ?? Array.Empty<Lane>(),
                Is.EqualTo(expected.Select(letter => FindRoad("a").Lanes[letter - '0'])));
            Assert.That((News.Count(), _hand.Step), Is.EqualTo((0, TdlStep.SelectLanes)));
        }

        [Test]
        public void ASelectionBeginsAgainFartherAway()
        {
            Begin(Road + " DEFINE road b FROM (0, 60), (100, 60) WITH four", TdlTool.Extend);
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
            Begin(Road, TdlTool.Extend);
            var road = FindRoad("a");
            road.RemoveLane(road.Lanes[3]);
            var lane = road.AddLane((0f, 4.5f), (44f, 4.5f), 3f);
            Assert.That(ClickLane("a", 50f, 2), Is.EqualTo(TdlClick.Selected));
            var place = new LanePick(road, 43f, lane);
            Assert.That(Click(new Detection<Vector2>(place.Position), place), Is.EqualTo(TdlClick.Selected));
            Assert.That((_hand.Lanes.Along, _hand.Lanes.Lanes.Single()), Is.EqualTo((43f, lane)));
        }

        // It would go across the lane beside it.
        [Test]
        public void SelectedLanesStayAfterARefusedClick()
        {
            Begin(Road, TdlTool.Extend);
            ClickLane("a", 40f, 2);
            Assert.That(Click(80f, -40f), Is.EqualTo(TdlClick.Refused));
            Assert.That((State, _hand.Lanes?.Lanes.Count, News.Count()),
                Is.EqualTo(((TdlTool.Extend, TdlStep.SelectLanes), (int?)1, 0)));
            // With that lane as well.
            Assert.That(ClickLane("a", 40f, 3), Is.EqualTo(TdlClick.Selected));
            Assert.That(Click(80f, -40f), Is.EqualTo(TdlClick.Drawn));
            Assert.That(_editor.Roads[^1].Lanes, Has.Count.EqualTo(2));
        }

        // Undo and texts --------------------
        // Create goes on from the point before, and Extend has nothing left to go on from.
        [Test]
        public void AnUndoTakesTheStartAway()
        {
            Begin(Road, TdlTool.Create);
            Click(0f, 60f);
            Click(50f, 60f);
            Click(100f, 60f);
            foreach (var start in new[] { new Vector2(50f, 60f), new Vector2(0f, 60f), (Vector2?)null })
            {
                Assert.That(_editor.Undo(), Is.True);
                Assert.That((State, _hand.Next?.Start), Is.EqualTo(((TdlTool.Create, TdlStep.DrawSpine), start)));
            }
            Assert.That(Click(0f, 60f), Is.EqualTo(TdlClick.Started));

            _hand.Take(TdlTool.Extend);
            ClickLane("a", 40f, 3);
            Click(80f, -40f);
            Assert.That(_editor.Undo(), Is.True);
            Assert.That((State, News.Count()), Is.EqualTo(((TdlTool.Extend, TdlStep.SelectLanes), 0)));
            Assert.That(ClickLane("a", 40f, 3), Is.EqualTo(TdlClick.Selected));
        }

        [Test]
        public void ATextTakesTheStartAway()
        {
            Begin(Road, TdlTool.Extend);
            ClickLane("a", 40f, 3);
            _hand.Point(new Detection<Vector2>(new Vector2(60f, -4.5f)), new LanePick(
                FindRoad("a"), 60f, FindRoad("a").Lanes[3]));
            _editor.Run("DROP a");
            Assert.That((State, _hand.Lanes, _hand.PointedLane), Is.EqualTo(
                ((TdlTool.Extend, TdlStep.SelectLanes), (LanePick)null, (LanePick)null)));
            Assert.That(_hand.Click(), Is.EqualTo(TdlClick.None));

            _editor.Undo();
            ClickLane("a", 40f, 3);
            Click(80f, -40f);
            var line = BrushHand.GetLine(_editor.Roads[^1]);
            _editor.Run($"DROP {_editor.GetName(line)}, {_editor.GetName(line.To)}");
            Assert.That(State, Is.EqualTo((TdlTool.Extend, TdlStep.SelectLanes)));

            _hand.Take(TdlTool.Create);
            var point = _editor.FindFreeNames("p", 1)[0];
            Click(0f, 60f);
            _editor.Run($"DROP {point}");
            Assert.That((State, _hand.Next.HasValue), Is.EqualTo(((TdlTool.Create, TdlStep.DrawSpine), false)));
            Assert.That(Click(0f, 60f), Is.EqualTo(TdlClick.Started));
        }

        // Without a text, it is found out with the next move of the pointer.
        [Test]
        public void ADisposedStartIsNotUsed()
        {
            Begin(tool: TdlTool.Create);
            Click(0f, 60f);
            ((Node)FindPoint("p1")).Dispose();
            Assert.That(Click(50f, 60f), Is.EqualTo(TdlClick.Started));
            Assert.That((_editor.Roads.Count, _hand.Next?.Start), Is.EqualTo((0, (Vector2?)new Vector2(50f, 60f))));
        }

        // Move --------------------
        [Test]
        public void OnlyMoveTakesHold()
        {
            Begin(Road, TdlTool.Create);
            Assert.That(Press("p2"), Is.False);
            _hand.Take(TdlTool.Extend);
            Assert.That(Press("p2"), Is.False);
            _hand.Take(TdlTool.Move);
            Assert.That(ClickLane("a", 50f, 3), Is.EqualTo(TdlClick.None));

            Assert.That(Press("p2"), Is.True);
            _hand.Drag(new Vector2(100f, 20f));
            Assert.That((FindPoint("p2").Position, News.Count()), Is.EqualTo((new Vector2(100f, 20f), 0)));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(News, Is.EqualTo(new[] { "MOVE p2 TO (100, 20)" }));

            Assert.That(Press("p1"), Is.True);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Clicked));
            Assert.That(_hand.Mover.Selected.Select(_editor.GetName), Is.EqualTo(new[] { "p1" }));
            // What is selected stays with another tool.
            _hand.Take(TdlTool.Create);
            Assert.That(_hand.Mover.Selected, Has.Count.EqualTo(1));
        }

        [Test]
        public void ACanceledGestureKeepsTheTool()
        {
            Begin(Road, TdlTool.Move);
            Press("p2");
            _hand.Drag(new Vector2(100f, 20f));
            Assert.That(_hand.Mover.Cancel(), Is.True);
            Assert.That((_hand.Tool, FindPoint("p2").Position), Is.EqualTo((TdlTool.Move, new Vector2(100f, 0f))));

            Press("p2");
            _hand.Drag(new Vector2(100f, 20f));
            _hand.Cancel();
            Assert.That((_hand.Tool, FindPoint("p2").Position), Is.EqualTo((TdlTool.Idle, new Vector2(100f, 0f))));
            Assert.That((_hand.Release(), News.Count()), Is.EqualTo((ManipulatorResult.None, 0)));
        }

        // Failures and lifetime --------------------
        [Test]
        public void AToolIsNotUsedFromItsOwnCalls()
        {
            Begin(tool: TdlTool.Create);
            var calls = new Action[]
            {
                () => _hand.Take(TdlTool.Move), _hand.Cancel, () => _hand.Point(default), () => _hand.Click(),
                () => _hand.Press(default, default), () => _hand.Drag(default), () => _hand.Release(), _hand.Dispose,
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
            Assert.That((count, State), Is.EqualTo((3, (TdlTool.Create, TdlStep.DrawSpine))));
        }

        // The road is there by then, and only the tool is not.
        [Test]
        public void AnErrorPutsTheToolAway()
        {
            Begin(tool: TdlTool.Create);
            Click(0f, 0f);
            void Fail(Avenue _) => throw new NotSupportedException();
            _editor.Drawn += Fail;
            _hand.Point(new Detection<Vector2>(new Vector2(50f, 0f)));
            Assert.Throws<NotSupportedException>(() => _hand.Click());
            Assert.That((State, _editor.Roads.Count, _hand.Next.HasValue),
                Is.EqualTo(((TdlTool.Idle, TdlStep.None), 1, false)));

            _editor.Drawn -= Fail;
            _hand.Take(TdlTool.Create);
            Assert.That((Click(0f, 60f), Click(50f, 60f)), Is.EqualTo((TdlClick.Started, TdlClick.Drawn)));
        }

        [Test]
        public void ADisposedOneIsNotUsed()
        {
            Begin(Road, TdlTool.Move);
            Press("p2");
            _hand.Drag(new Vector2(100f, 20f));
            _hand.Dispose();
            _hand.Dispose();
            Assert.That((_hand.IsDisposed, _hand.Mover.IsDisposed, _hand.Tool), Is.EqualTo((true, true, TdlTool.Idle)));
            Assert.That((FindPoint("p2").Position, News.Count()), Is.EqualTo((new Vector2(100f, 0f), 0)));
            Assert.Throws<ObjectDisposedException>(() => _hand.Take(TdlTool.Create));
            Assert.Throws<ObjectDisposedException>(() => _hand.Click());

            // The editor stays, and nobody listens to it any more.
            _editor.Run("MOVE p2 TO (90, 0)");
            Assert.That(FindRoad("a").Lanes, Has.Count.EqualTo(4));
        }

        [Test]
        public void TheEditorCanEndFirst()
        {
            Begin(Road, TdlTool.Create);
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
            Assert.Throws<ArgumentOutOfRangeException>(() => _hand.Take((TdlTool)9));
            Assert.Throws<ArgumentOutOfRangeException>(() => _hand.SelectDistance = -1f);
            Assert.Throws<ArgumentOutOfRangeException>(() => _hand.SelectDistance = float.NaN);
        }
    }
}
