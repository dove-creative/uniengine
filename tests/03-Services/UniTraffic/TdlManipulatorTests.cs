using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.TdlFixture;
using static BlackThunder.UniEngine.Tests.TrafficFixture;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic"), Category("NetworkManipulators")]
    public class TdlManipulatorTests
    {
        // Two roads in one line, from p1 over p2 to p3.
        private const string Line = "DEFINE road a FROM (0, 0), (40, 0), (80, 0) WITH two";

        private TdlEditor _editor;
        private TdlManipulator _hand;
        private int _count;


        // Content --------------------
        private IEnumerable<string> News => _editor.Sentences.Skip(_count);

        private void Begin(string text)
        {
            _editor = CreateEditor(text);
            _hand = new TdlManipulator(_editor);
            _count = _editor.Sentences.Count;
        }

        [TearDown]
        public void TearDown()
        {
            _hand?.Dispose();
            _editor?.Dispose();
            (_hand, _editor) = (null, null);
        }

        private Node FindNode(string name) => (Node)_editor.Find(name).Single();
        private Vector2 FindPlace(string name) => ((INode<Vector2>)_editor.Find(name).Single()).Position;

        // A point is taken in its middle, and a line at its start.
        private void Press(string name)
        {
            var thing = _editor.Find(name).Single();
            var detection = thing is INode<Vector2> point ? new Detection<Vector2>(point.Position, point)
                : new Detection<Vector2>(((Segment)thing).From.Position, segment: (Segment)thing);
            Assert.That(_hand.Press(detection.Position, detection), Is.True);
        }

        private void Drag(string name, params (float X, float Y)[] places)
        {
            Press(name);
            foreach (var (x, y) in places) _hand.Move(new Vector2(x, y));
        }


        // Points --------------------
        [Test]
        public void RoadsFollowBeforeTheSentence()
        {
            Begin(Line);
            var (before, lanes) = (Describe(_editor), FindLanes());
            var joined = new List<Junction>();
            _editor.Joined += joined.Add;

            Drag("p2", (40f, 5f), (40f, 15f));
            Assert.That(FindPlace("p2"), Is.EqualTo(new Vector2(40f, 15f)));
            Assert.That((_editor.Junctions.Count, joined.Count, News.Count()), Is.EqualTo((1, 1, 0)));
            var dragged = Describe(_editor);

            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(News, Is.EqualTo(new[] { "MOVE p2 TO (40, 15)" }));
            Assert.That(Describe(_editor), Is.EqualTo(dragged));
            Assert.That(FindLanes(), Is.EqualTo(lanes));
            Assert.That(_hand.Selected.Select(_editor.GetName), Is.EqualTo(new[] { "p2" }));
            CheckSentences(_editor);

            // All of the way at once.
            Assert.That(_editor.Undo(), Is.True);
            Assert.That(Describe(_editor), Is.EqualTo(before));

            Lane[] FindLanes() => _editor.Roads.SelectMany(road => road.Lanes).ToArray();
        }

        [Test]
        public void APointStopsWhereItsRoadsDoNotFit()
        {
            Begin(Line);
            // The second place would turn the roads back into each other.
            Drag("p3", (70f, 20f), (10f, 5f));
            Assert.That(_hand.Target, Is.EqualTo(new Vector2(70f, 20f)));
            Assert.That(FindPlace("p3"), Is.EqualTo(_hand.Target));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(News, Is.EqualTo(new[] { "MOVE p3 TO (70, 20)" }));

            // It has not gone anywhere, so there is nothing to write.
            Drag("p3", (10f, 5f));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That((News.Count(), _hand.Refusal), Is.EqualTo((1, (string)null)));
        }

        [TestCase("Cancel")]
        [TestCase("Dispose")]
        [TestCase("Return")]
        public void NothingIsLeftOfADragWithoutASentence(string end)
        {
            Begin(Line);
            var before = Describe(_editor);
            Drag("p2", (45f, 15f), (30f, -12f));
            Assert.That(Describe(_editor), Is.Not.EqualTo(before));

            if (end == "Cancel") Assert.That(_hand.Cancel(), Is.True);
            else if (end == "Dispose") _hand.Dispose();
            else
            {
                _hand.Move(new Vector2(40f, 0f));
                Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            }

            Assert.That(Describe(_editor), Is.EqualTo(before));
            Assert.That((News.Count(), _hand.Selected.Count, _hand.Dragged.Count), Is.EqualTo((0, 0, 0)));
            // The next text has nothing to put back.
            _editor.Run("MOVE p1 TO (0, 20)");
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(before));
        }

        [Test]
        public void AClickOnlySelects()
        {
            Begin(Line);
            var before = Describe(_editor);
            _hand.DragDistance = 1f;
            Drag("p2", (40.5f, 0.5f));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Clicked));
            Assert.That((Describe(_editor), News.Count()), Is.EqualTo((before, 0)));
            Assert.That(_hand.Selected, Is.EqualTo(new[] { FindNode("p2") }));
        }

        [Test]
        public void APointSnapsOnItsWay()
        {
            Begin(Line);
            _hand.Snap = place => new Vector2(MathF.Round(place.X), MathF.Round(place.Y));
            Drag("p2", (40.4f, 9.7f));
            Assert.That(FindPlace("p2"), Is.EqualTo(new Vector2(40f, 10f)));
            _hand.Release();
            Assert.That(News, Is.EqualTo(new[] { "MOVE p2 TO (40, 10)" }));
        }

        // The places beside a road go along, and so do the roads that branch off there.
        [Test]
        public void ABranchMovesWithItsRoad()
        {
            Begin("DEFINE road a FROM (-100, 0), (0, 0), (100, 0) WITH four "
                + "DEFINE point q ON r1 AT 0 FROM last SIDE 4.5 DEFINE road d FROM q, (80, -50) WITH one");
            var before = Describe(_editor);
            Drag("p1", (-100f, 10f), (-100f, 30f));
            Assert.That(FindPlace("q"), Is.Not.EqualTo(new Vector2(0f, -4.5f)));
            var dragged = Describe(_editor);
            _hand.Release();
            Assert.That(Describe(_editor), Is.EqualTo(dragged));
            CheckSentences(_editor);
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(before));
        }

        // A point without a road goes everywhere, together with its line and what is attached to that.
        [Test]
        public void APointWithoutARoadMovesAsWell()
        {
            Begin("DEFINE point s AS (0, 50) DEFINE line l FROM (0, 0), (60, 0) DEFINE point t ON l AT 30 "
                + "DEFINE road a FROM t, (30, -60) WITH two");
            var before = Describe(_editor);
            Drag("s", (5f, 60f));
            Assert.That(FindPlace("s"), Is.EqualTo(new Vector2(5f, 60f)));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));

            var name = _editor.GetName(((Segment)_editor.Find("l").Single()).To);
            Drag(name, (60f, 20f));
            CheckNear(FindPlace("t"), 30f * Vector2.Normalize(new Vector2(60f, 20f)));
            _hand.Cancel();
            Assert.That(Describe(_editor), Is.EqualTo(before));
            Drag(name, (60f, 20f));
            _hand.Release();
            Assert.That(News, Is.EqualTo(new[] { "MOVE s TO (5, 60)", $"MOVE {name} TO (60, 20)" }));
            CheckSentences(_editor);
        }

        // Without the third road, the others need more room than they have to get from one width to the other. They
        // stay like that until something moves, and a canceled drag has to go back there.
        [Test]
        public void APointGoesBackToWhereItsRoadsDoNotFit()
        {
            Begin("DEFINE template wide AS (-7.5b, -4.5b, -1.5b, 1.5f) WIDTH 3 SHOULDER 1 "
                + "DEFINE road a FROM (0, 0), (9, 0) WITH wide DEFINE road b FROM p2, (47, 14) WITH two "
                + "DEFINE road c FROM p2, (9, 40) WITH one");
            _editor.Run("DROP c");
            var (point, before) = (FindNode("p1"), Describe(_editor));
            Assert.That(_editor.TryMove(point, point.Position), Is.False);

            Drag("p1", (-40f, 0f));
            Assert.That(FindPlace("p1"), Is.EqualTo(new Vector2(-40f, 0f)));
            _hand.Cancel();
            Assert.That(FindPlace("p1"), Is.EqualTo(Vector2.Zero));
            Assert.That(Describe(_editor), Is.EqualTo(before));

            // An Undo of the whole way goes back there as well.
            Drag("p1", (-40f, 0f));
            _hand.Release();
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(before));
        }

        // Others --------------------
        // They only move when the drag has ended.
        [Test]
        public void ARoadMovesInTheEnd()
        {
            Begin(Line + " DEFINE road b FROM p2, (40, 50) WITH two");
            var before = Describe(_editor);
            Drag("b", (45f, 5f));
            Assert.That((Describe(_editor), _hand.Target), Is.EqualTo((before, new Vector2(45f, 5f))));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(News, Is.EqualTo(new[] { "MOVE b BY (5, 5)" }));
            Assert.That(FindPlace("p2"), Is.EqualTo(new Vector2(45f, 5f)));

            // What does not fit is refused only then.
            before = Describe(_editor);
            _hand.Select(FindNode("p1"), FindNode("p4"));
            Drag("p1", (90f, 0f));
            Assert.That((_hand.Dragged.Count, Describe(_editor)), Is.EqualTo((2, before)));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That(_hand.Refusal, Does.Contain("less than 30 degrees"));
            Assert.That((News.Count(), Describe(_editor)), Is.EqualTo((1, before)));
        }

        [Test]
        public void ALockedPointIsRefused()
        {
            Begin(Line);
            var before = Describe(_editor);
            FindNode("p2").IsLocked = true;
            Drag("p2", (40f, 10f));
            Assert.That(Describe(_editor), Is.EqualTo(before));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That(_hand.Refusal, Does.Contain("locked"));
            FindNode("p2").IsLocked = false;
        }

        // Texts during a drag --------------------
        [Test]
        public void AnUndoDuringADragFindsTheRoadsAsTheyWere()
        {
            Begin(Line);
            var first = Describe(_editor);
            _editor.Run("MOVE p2 TO (40, 10)");
            Drag("p2", (40f, 20f));
            Assert.That(_editor.Undo(), Is.True);
            Assert.That(Describe(_editor), Is.EqualTo(first));

            // The drag goes on, from where the point is now.
            _hand.Move(new Vector2(40f, 25f));
            Assert.That(FindPlace("p2"), Is.EqualTo(new Vector2(40f, 25f)));
            _hand.Release();
            Assert.That(News, Is.EqualTo(new[] { "MOVE p2 TO (40, 25)" }));
            CheckSentences(_editor);
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(first));
        }

        [TestCase("MOVE p2 BY (0, -8)")]
        [TestCase("MOVE p1 TO (0, 30)")]
        [TestCase("DEFINE road b FROM p2, (40, -50) WITH two")]
        [TestCase("DEFINE point s ON r1 AT 20 SPLIT r1 AT s")]
        [TestCase("DROP r2")]
        public void ATextDuringADragFindsTheRoadsAsTheyWere(string text)
        {
            Begin(Line);
            using var other = CreateEditor(Line);
            Drag("p2", (45f, 12f));
            _editor.Run(text);
            other.Run(text);
            Assert.That(Describe(_editor), Is.EqualTo(Describe(other)));

            _hand.Move(new Vector2(44f, 14f));
            _hand.Release();
            other.Run("MOVE p2 TO (44, 14)");
            Assert.That(Describe(_editor), Is.EqualTo(Describe(other)));
            for (int i = 0; i < 2; i++)
            {
                Assert.That((_editor.Undo(), other.Undo()), Is.EqualTo((true, true)));
                Assert.That(Describe(_editor), Is.EqualTo(Describe(other)));
            }
        }

        [Test]
        public void ADragGoesOnAfterARefusedText()
        {
            Begin(Line);
            var before = Describe(_editor);
            Drag("p2", (45f, 12f));
            Assert.Throws<GdlException>(() => _editor.Run("MOVE p2 TO (0, 0.5)"));
            Assert.That(Describe(_editor), Is.EqualTo(before));
            _hand.Release();
            Assert.That(News, Is.EqualTo(new[] { "MOVE p2 TO (45, 12)" }));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void APointThatGoesDuringItsDragIsLetGo(bool isMoving)
        {
            Begin(Line);
            var before = Describe(_editor);
            Drag("p2", (45f, 12f));
            _editor.Run("DROP p2");
            if (isMoving) _hand.Move(new Vector2(50f, 12f));
            else Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That((_hand.State, News.Count()), Is.EqualTo((ManipulatorState.Idle, 1)));
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(before));
        }

        // Someone else ends the point and its roads.
        [Test]
        public void ADisposedPointIsLetGo()
        {
            Begin(Line);
            var (point, roads) = (FindNode("p2"), _editor.Roads);
            Drag("p2", (45f, 12f));
            foreach (var road in roads) road.Dispose();
            point.Dispose();
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.DoesNotThrow(() => _editor.Run("DEFINE road z FROM (0, 100), (50, 100) WITH two"));
        }

        // Lifetime --------------------
        // What was moved stays there when a listener fails.
        [Test]
        public void AFailingListenerDoesNotTakeTheMoveBack()
        {
            Begin(Line);
            void Fail() => throw new ArithmeticException();
            _editor.Changed += Fail;
            Drag("p2", (40f, 15f));
            Assert.Throws<ArithmeticException>(() => _hand.Release());
            _editor.Changed -= Fail;

            Assert.That((_hand.State, FindPlace("p2")), Is.EqualTo((ManipulatorState.Idle, new Vector2(40f, 15f))));
            Assert.That(News, Is.EqualTo(new[] { "MOVE p2 TO (40, 15)" }));
            CheckSentences(_editor);
        }

        [Test]
        public void ADisposedHandLetsGoOfTheEditor()
        {
            Assert.Throws<ArgumentNullException>(() => new TdlManipulator(null));
            Begin(Line);
            _hand.Dispose();
            _hand.Dispose();
            Assert.Throws<ObjectDisposedException>(() => Press("p2"));
            Assert.DoesNotThrow(() => _editor.Run("MOVE p2 TO (40, 10)"));
        }
    }
}
