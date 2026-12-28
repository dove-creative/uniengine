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
    public class TdlMoverTests
    {
        // Two roads in one line, from p1 over p2 to p3.
        private const string Line = "DEFINE road a FROM (0, 0), (40, 0), (80, 0) WITH two";

        private TdlEditor _editor;
        private TdlMover _hand;
        private int _count;


        // Content --------------------
        private IEnumerable<string> News => _editor.Sentences.Skip(_count);

        private void Begin(string text)
        {
            _editor = CreateEditor(text);
            _hand = new TdlMover(_editor);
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
        [Test]
        public void ARoadFollowsBeforeTheSentence()
        {
            Begin(Line + " DEFINE road b FROM p2, (40, 50) WITH two");
            var before = Describe(_editor);
            Drag("b", (45f, 5f));
            Assert.That((_hand.Target, _hand.IsFollowing, News.Count()), Is.EqualTo((new Vector2(45f, 5f), true, 0)));
            Assert.That((FindPlace("p2"), FindPlace("p4")), Is.EqualTo((new Vector2(45f, 5f), new Vector2(45f, 55f))));
            var dragged = Describe(_editor);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That((News.Single(), _hand.IsFollowing), Is.EqualTo(("MOVE b BY (5, 5)", false)));
            Assert.That(Describe(_editor), Is.EqualTo(dragged), "it does not jump");
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(before));

            Drag("b", (45f, 5f), (48f, -9f));
            _hand.Cancel();
            Assert.That((Describe(_editor), News.Count()), Is.EqualTo((before, 0)));
        }

        // They stay where they did fit the last time, and all of them together.
        [Test]
        public void SeveralThingsStopWhereTheirRoadsDoNotFit()
        {
            Begin(Line + " DEFINE road b FROM p2, (40, 50) WITH two DEFINE point free AS (0, 90)");
            var before = Describe(_editor);
            _hand.Select(FindNode("p1"), FindNode("p4"), FindNode("free"));
            Drag("p1", (-5f, 5f), (90f, 0f));
            Assert.That((_hand.Dragged.Count, _hand.Target), Is.EqualTo((3, new Vector2(-5f, 5f))));
            Assert.That(new[] { "p1", "p4", "free" }.Select(FindPlace), Is.EqualTo(new Vector2[]
            {
                new(-5f, 5f), new(35f, 55f), new(-5f, 95f),
            }));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(News, Is.EqualTo(new[] { "MOVE p1, p4, free BY (-5, 5)" }));
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(before));

            // Nowhere on the way, so that there is nothing to write.
            Drag("p1", (90f, 0f));
            Assert.That((_hand.Target, Describe(_editor)), Is.EqualTo((Vector2.Zero, before)));
            Assert.That((_hand.Release(), _hand.Refusal, News.Count()), Is.EqualTo(
                (ManipulatorResult.Canceled, (string)null, 0)));
        }

        // On a grid the sentence has the numbers of that, although their difference is a little off.
        [Test]
        public void ARoadSnapsOnItsWay()
        {
            Begin("DEFINE road a FROM (-45, 3.1), (40, 3.1) WITH two");
            _hand.Snap = place => new Vector2(MathF.Round(place.X, 1), MathF.Round(place.Y, 1));
            Drag("a", (-48.04f, 11.38f));
            _hand.Release();
            Assert.That(News, Is.EqualTo(new[] { "MOVE a BY (-3, 8.3)" }));
        }

        // The handles go along, and so does what branches off. On the way one end can come to where the other one is.
        [TestCase("a", 60f, 0f)]
        [TestCase("a", -60f, 0f)]
        [TestCase("a", 3f, -8f)]
        [TestCase("c", 40f, 40f)]
        [TestCase("c", -40f, -40f)]
        [TestCase("c", 5f, 9f)]
        public void ARoadMovesAsAWhole(string road, float x, float y)
        {
            Begin("DEFINE road a FROM (0, 0), (60, 0) WITH four DEFINE point q ON a AT 0 FROM last SIDE 4.5 "
                + "DEFINE road d FROM q, (140, -50) WITH one "
                + "DEFINE road c FROM (0, 200), (40, 240) WITH two, quadratic((40, 200))");
            var before = Describe(_editor);
            using var other = CreateEditor(string.Join("\n", _editor.Sentences.Skip(3)));
            other.Run(FormattableString.Invariant($"MOVE {road} BY ({x}, {y})"));
            Press(road);
            _hand.Move(_hand.Start + new Vector2(x, y));
            Assert.That(_hand.Target - _hand.Origin, Is.EqualTo(new Vector2(x, y)));
            Assert.That(Describe(_editor), Is.EqualTo(Describe(other)));
            _hand.Move(_hand.Start + Vector2.One);
            _hand.Move(_hand.Start + new Vector2(x, y));
            _hand.Release();
            Assert.That(Describe(_editor), Is.EqualTo(Describe(other)));
            CheckSentences(_editor);
            _editor.Undo();
            Assert.That(Describe(_editor), Is.EqualTo(before));
        }

        // A handle alone bends its road on the way.
        [Test]
        public void ARoadBendsBeforeTheSentence()
        {
            Begin("DEFINE road c FROM (0, 0), (60, 0) WITH two, quadratic((30, 20))");
            var line = (Segment)_editor.Find("c").Single();
            var handle = line.ShaperEntry.Handles[0];
            _hand.Press(handle.Position, new Detection<Vector2>(handle.Position, segment: line, handle: handle));
            // The second one is too narrow for the lanes.
            foreach (var place in new Vector2[] { new(30f, 30f), new(30f, 400f) }) _hand.Move(place);
            Assert.That((handle.Position, _hand.Target), Is.EqualTo((new Vector2(30f, 30f), new Vector2(30f, 30f))));
            var dragged = Describe(_editor);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged), _hand.Refusal);
            Assert.That(News, Is.EqualTo(new[] { "MOVE c.handles[0] TO (30, 30)" }));
            Assert.That(Describe(_editor), Is.EqualTo(dragged));
        }

        // A road that branches off cannot go without the one that it is on.
        [Test]
        public void WhatCannotMoveIsRefusedInTheEnd()
        {
            Begin("DEFINE road a FROM (0, 0), (60, 0) WITH four DEFINE point q ON a AT 0 FROM last SIDE 4.5 "
                + "DEFINE road d FROM q, (140, -50) WITH one");
            var before = Describe(_editor);
            Press("d");
            _hand.Move(_hand.Start + new Vector2(5f, 5f));
            Assert.That((_hand.IsFollowing, _hand.Target - _hand.Origin, Describe(_editor)), Is.EqualTo(
                (false, new Vector2(5f, 5f), before)));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That(_hand.Refusal, Does.Contain("only moves together"));

            // Together with that one it can.
            _hand.Select(_editor.Find("a").Single(), _editor.Find("d").Single());
            Press("d");
            _hand.Move(_hand.Start + new Vector2(5f, 5f));
            Assert.That((_hand.IsFollowing, FindPlace("p1")), Is.EqualTo((true, new Vector2(5f, 5f))));
            _hand.Release();
            Assert.That(News, Is.EqualTo(new[] { "MOVE a, d BY (5, 5)" }));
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

        // From where the text has left them, and as far as from where they were.
        [Test]
        public void ATextDuringADragOfARoad()
        {
            Begin(Line);
            Drag("r2", (45f, 12f));
            _editor.Run("MOVE p3 BY (10, 0)");
            Assert.That((FindPlace("p2"), FindPlace("p3")), Is.EqualTo((new Vector2(40f, 0f), new Vector2(90f, 0f))));
            _hand.Move(new Vector2(44f, 14f));
            Assert.That((FindPlace("p2"), FindPlace("p3")), Is.EqualTo((new Vector2(44f, 14f), new Vector2(94f, 14f))));
            _editor.Run("MOVE p1 BY (0, 1)");
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(News.Last(), Is.EqualTo("MOVE r2 BY (4, 14)"));
            Assert.That(FindPlace("p3"), Is.EqualTo(new Vector2(94f, 14f)));
            CheckSentences(_editor);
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
            Assert.Throws<ArgumentNullException>(() => new TdlMover(null));
            Begin(Line);
            _hand.Dispose();
            _hand.Dispose();
            Assert.Throws<ObjectDisposedException>(() => Press("p2"));
            Assert.DoesNotThrow(() => _editor.Run("MOVE p2 TO (40, 10)"));
        }
    }
}
