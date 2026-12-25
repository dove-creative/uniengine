using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.GdlFixture;
using Clip = BlackThunder.GeoSystem.RouteSystem.Planar.Clip;
using Node = BlackThunder.GeoSystem.Geometry.Planar.Node;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;
using SegmentPin = BlackThunder.GeoSystem.RouteSystem.Planar.SegmentPin;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("Gdl")]
    [Category("NetworkManipulators")]
    public class GdlManipulatorTests
    {
        private const string Network =
            "DEFINE point p1 AS (0, 0) DEFINE point p2 AS (10, 0) DEFINE point p3 AS (5, 5) "
            + "DEFINE line l1 FROM p1, p2 DEFINE line c FROM p1, p3 WITH quadratic((0, 5)) DEFINE point g ON l1 AT 4";

        private GdlEditor<Vector2> _editor;
        private GdlManipulator<Vector2> _hand;
        private int _count;


        [SetUp]
        public void SetUp()
        {
            _editor = CreateEditor(Network);
            _hand = new GdlManipulator<Vector2>(_editor) { DragDistance = 0.1f };
            _count = _editor.Sentences.Count;
        }

        private IEnumerable<string> News => _editor.Sentences.Skip(_count);
        private IEnumerable<string> Selected => _hand.Selected.Select(_editor.GetName);

        // What is there by its name, or the handle of c, or a free place.
        private Detection<Vector2> Detect(string name)
        {
            if (name == null) return new Detection<Vector2>(new Vector2(20, 20));
            if (name == "handle")
            {
                var curve = _editor.GetLine("c");
                var handle = curve.ShaperEntry.Handles[0];
                return new Detection<Vector2>(handle.Position, segment: curve, handle: handle);
            }

            return _editor.Find(name).Single() is INode<Vector2> node
                ? new Detection<Vector2>(node.Position, node)
                : new Detection<Vector2>(_editor.GetLine(name).Hinges[0].Position, segment: _editor.GetLine(name));
        }

        private void Press(string name)
        {
            var detection = Detect(name);
            Assert.That(_hand.Press(detection.Position, detection), Is.True);
        }

        private ManipulatorResult Click(string name, bool isAdding = false)
        {
            _hand.IsAdding = isAdding;
            Press(name);
            return _hand.Release();
        }

        private ManipulatorResult Drag(string name, float x, float y, bool isAdding = false)
        {
            _hand.IsAdding = isAdding;
            Press(name);
            _hand.Move(_hand.Start + new Vector2(x, y));
            return _hand.Release();
        }


        // Selecting --------------------
        [Test]
        public void AClickSelects()
        {
            Assert.That(Click("p1"), Is.EqualTo(ManipulatorResult.Clicked));
            Assert.That(Selected, Is.EqualTo(new[] { "p1" }));
            Click("l1");
            Assert.That(Selected, Is.EqualTo(new[] { "l1" }));
            Click("p2", true);
            Click("g", true);
            Assert.That(Selected, Is.EqualTo(new[] { "l1", "p2", "g" }));
            Click("p2", true);
            Assert.That(Selected, Is.EqualTo(new[] { "l1", "g" }));

            // One of several is the only one afterwards. A click beside everything lets go, but not of a collection.
            Click("g");
            Assert.That(Selected, Is.EqualTo(new[] { "g" }));
            Click(null, true);
            Assert.That(Selected, Is.EqualTo(new[] { "g" }));
            Click(null);
            Assert.That(Selected, Is.Empty);
            Assert.That(News, Is.Empty);
        }

        [Test]
        public void AHandleIsNotSelected()
        {
            Click("p1");
            Assert.That(Click("handle"), Is.EqualTo(ManipulatorResult.Clicked));
            Click("handle", true);
            Assert.That(Selected, Is.EqualTo(new[] { "p1" }));
        }

        [Test]
        public void ItTellsWhenTheSelectionIsAnother()
        {
            var count = 0;
            _hand.SelectionChanged += () => count++;
            Click("p1");
            Click("p1");
            Assert.That(count, Is.EqualTo(1));
            Drag("p1", 1, 0);
            Assert.That(count, Is.EqualTo(1));
            Drag("p2", 1, 0);
            Assert.That(count, Is.EqualTo(2));
            Click(null);
            Click(null);
            Assert.That(count, Is.EqualTo(3));
            _hand.Select(_editor.GetNode("p1"), _editor.GetLine("l1"), _editor.GetNode("p1"));
            Assert.That((count, _hand.Selected.Count), Is.EqualTo((4, 2)));
        }

        [Test]
        public void OnlyPointsAndLinesCanBeSelected()
        {
            var gone = _editor.GetNode("p3");
            _editor.Run("DROP p3");
            foreach (var thing in new object[] { null, "p1", gone, new ControlHandleOf().Handle })
                Assert.Throws<ArgumentException>(() => _hand.Select(_editor.GetNode("p1"), thing));
            Assert.Throws<ArgumentNullException>(() => _hand.Select(null));
            Assert.That(_hand.Selected, Is.Empty);
        }

        private class ControlHandleOf
        {
            public ControlHandle<Vector2> Handle { get; } = new BlackThunder.GeoSystem.Geometry.Planar.ControlHandle();
        }

        [Test]
        public void WhatIsGoneIsNotSelected()
        {
            _hand.Select(_editor.GetNode("p3"), _editor.GetLine("c"), _editor.GetNode("p1"));
            _editor.Run("DROP p3");
            Assert.That(Selected, Is.EqualTo(new[] { "p1" }));
            _editor.Undo();
            Assert.That(Selected, Is.EqualTo(new[] { "p1" }));

            // The editor does not hear of what someone else disposes.
            var node = new Node();
            _hand.Select(node, _editor.GetNode("p1"));
            node.Dispose();
            Drag("p1", 1, 0);
            Assert.That(News.Last(), Is.EqualTo("MOVE p1 TO (1, 0)"));
        }

        [Test]
        public void ATextCanUseTheSelection()
        {
            _editor.Selection = () => _hand.Selected;
            Click("p2");
            _editor.Run("MOVE selected BY (0, 1)");
            Assert.That(News, Is.EqualTo(new[] { "MOVE p2 BY (0, 1)" }));
        }

        // Dragging --------------------
        [Test]
        public void ADragIsOneSentence()
        {
            Assert.That(Drag("p2", 2, 1), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(News, Is.EqualTo(new[] { "MOVE p2 TO (12, 1)" }));
            Assert.That(_editor.GetNode("p2").Position, Is.EqualTo(new Vector2(12, 1)));
            Assert.That(Selected, Is.EqualTo(new[] { "p2" }));
            Assert.That(_editor.Undo(), Is.True);
            Assert.That(_editor.GetNode("p2").Position, Is.EqualTo(new Vector2(10, 0)));
        }

        // Nothing moves on the way there, so nothing has to be put back.
        [Test]
        public void ItTellsWhereThingsWouldGo()
        {
            var picture = new Picture(_editor);
            Press("p2");
            Assert.That(_hand.Dragged, Is.Empty);
            _hand.Move(new Vector2(11, 0));
            _hand.Move(new Vector2(13, 2));
            Assert.That(_hand.Dragged, Is.EqualTo(new[] { _editor.GetNode("p2") }));
            Assert.That((_hand.Origin, _hand.Target), Is.EqualTo((new Vector2(10, 0), new Vector2(13, 2))));
            picture.CheckSame(new Picture(_editor));

            Assert.That(_hand.Cancel(), Is.True);
            Assert.That((_hand.Dragged.Count, _hand.Selected.Count), Is.EqualTo((0, 0)));
            Assert.That((_hand.Origin, _hand.Target), Is.EqualTo((Vector2.Zero, Vector2.Zero)));
            picture.CheckSame(new Picture(_editor));
        }

        // The point does not jump to the pointer that has taken hold beside its middle.
        [Test]
        public void TheGripStays()
        {
            _hand.Press(new Vector2(10.25f, 0.5f), Detect("p2"));
            _hand.Move(new Vector2(11.25f, 0.5f));
            _hand.Release();
            Assert.That(News, Is.EqualTo(new[] { "MOVE p2 TO (11, 0)" }));
        }

        [Test]
        public void WhatIsSelectedMovesTogether()
        {
            Click("p1");
            Click("p3", true);
            Drag("p3", 0, 2);
            Assert.That(News, Is.EqualTo(new[] { "MOVE p1, p3 BY (0, 2)" }));
            Assert.That(Selected, Is.EqualTo(new[] { "p1", "p3" }));

            // Something else moves alone, and is selected then.
            Drag("p2", 1, 0);
            Assert.That((News.Last(), Selected.Single()), Is.EqualTo(("MOVE p2 TO (11, 0)", "p2")));
            // It can also come along.
            Drag("p1", 0, 1, true);
            Assert.That(News.Last(), Is.EqualTo("MOVE p2, p1 BY (0, 1)"));
            Assert.That(Selected, Is.EqualTo(new[] { "p2", "p1" }));
        }

        // An attached point is carried by its line.
        [Test]
        public void ALineMovesWithItsEnds()
        {
            Click("g");
            Drag("l1", 1, 1, true);
            Assert.That(News, Is.EqualTo(new[] { "MOVE g, l1 BY (1, 1)" }));
            Assert.That(_editor.GetNode("p1").Position, Is.EqualTo(new Vector2(1, 1)));
            Assert.That(_editor.Get<SegmentPin>("g").Position, Is.EqualTo(new Vector2(5, 1)));
        }

        // It is written as a part of its line, so that the sentences can be run again.
        [Test]
        public void AHandleMovesAlone()
        {
            _hand.Select(_editor.GetNode("p1"), _editor.GetLine("c"));
            foreach (var isAdding in new[] { false, true })
                Assert.That(Drag("handle", 1, 0, isAdding), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(News, Is.EqualTo(new[]
            {
                "MOVE c.handles[0] TO (1, 5)", "MOVE c.handles[0] TO (2, 5)",
            }));
            Assert.That(Selected, Is.EqualTo(new[] { "p1", "c" }));
            Assert.That(CreateEditor(_editor.Sentences.ToArray()).Describe(), Is.EqualTo(_editor.Describe()));
        }

        [Test]
        public void ThingsSnap()
        {
            _editor.Run("MOVE p3 TO (5.25, 5)");
            _hand.Snap = place => new Vector2(MathF.Round(place.X), MathF.Round(place.Y));
            Drag("p3", 1.1f, 0.2f);
            Assert.That(News.Last(), Is.EqualTo("MOVE p3 TO (6, 5)"));
            _editor.Undo();

            // Several things keep their places to each other, and the one that was taken hold of counts.
            Click("p3");
            Drag("p1", 1.1f, 0.2f, true);
            Assert.That(News.Last(), Is.EqualTo("MOVE p3, p1 BY (1, 0)"));
            Assert.That(_editor.GetNode("p3").Position, Is.EqualTo(new Vector2(6.25f, 5)));
            _editor.Undo();
            Drag("p3", 1.1f, 0.2f);
            Assert.That(News.Last(), Is.EqualTo("MOVE p3, p1 BY (1, 0)"));

            // It goes nowhere when the next place is the same one.
            var count = _editor.Sentences.Count;
            Assert.That(Drag("p2", 0.4f, 0f), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That((_editor.Sentences.Count, _hand.Refusal), Is.EqualTo((count, (string)null)));
        }

        [Test]
        public void NothingComesOfADragToTheSamePlace()
        {
            Press("p2");
            _hand.Move(new Vector2(15, 0));
            _hand.Move(new Vector2(10, 0));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That(Drag(null, 3, 3), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That((News.Count(), _hand.Selected.Count, _hand.Refusal), Is.EqualTo((0, 0, (string)null)));
        }

        [Test]
        public void WhatHasNoNameGetsOne()
        {
            using var node = new Node(new Vector2(1, 2));
            _hand.Press(node.Position, new Detection<Vector2>(node.Position, node));
            _hand.Move(new Vector2(3, 2));
            _hand.Release();
            Assert.That(News, Is.EqualTo(new[] { "DEFINE p4 AS selected  -- (1, 2)", "MOVE p4 TO (3, 2)" }));
        }

        // Refusals --------------------
        [TestCase("g", "An attached point only moves together with the line that it is on.")]
        [TestCase("p2", null)]
        [TestCase("clip", "A line that follows other lines cannot be moved.")]
        public void ARefusedDragChangesNothing(string name, string reason)
        {
            var line = _editor.GetLine("l1");
            using var clip = new Clip(new SegmentPin(line, new Location(1)), new SegmentPin(line, new Location(9)));
            _editor.Selection = () => new[] { clip };
            _editor.Run("DEFINE clip AS selected");
            _editor.GetNode("p2").IsLocked = true;
            _hand.Select(_editor.GetNode("p3"));
            var picture = new Picture(_editor);

            var detection = name == "clip" ? new Detection<Vector2>(new Vector2(2, 0), segment: clip) : Detect(name);
            _hand.Press(detection.Position, detection);
            _hand.Move(detection.Position + Vector2.One);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That(_hand.Refusal, reason == null ? Is.Not.Empty.And.Not.StartWith("Line") : Is.EqualTo(reason));
            Assert.That(Selected, Is.EqualTo(new[] { "p3" }));
            picture.CheckSame(new Picture(_editor));

            Press("p3");
            Assert.That(_hand.Refusal, Is.Null);
            _editor.GetNode("p2").IsLocked = false;
        }

        [Test]
        public void WhatIsGoneCannotBeHeld()
        {
            var (point, handle) = (Detect("p3"), Detect("handle"));
            _editor.Run("DROP p3");
            Assert.That(_hand.Press(default, point), Is.False);
            Assert.That(_hand.Press(default, handle), Is.False);
            Assert.That(_hand.Press(default, new Detection<Vector2>(default, handle: handle.Handle)), Is.False);
            Assert.That(_hand.State, Is.EqualTo(ManipulatorState.Idle));
        }

        [TestCase("p3", "DROP p3")]
        [TestCase("c", "DROP p3")]
        [TestCase("handle", "DROP c")]
        [TestCase("handle", "DEFINE point m ON c AT 3 SPLIT c AT m")]
        public void WhatGoesDuringTheDragIsLetGo(string name, string text)
        {
            foreach (var isMoving in new[] { true, false })
            {
                Press(name);
                _hand.Move(_hand.Start + Vector2.One);
                _editor.Run(text);
                var count = _editor.Sentences.Count;
                if (isMoving)
                {
                    _hand.Move(new Vector2(30, 30));
                    Assert.That(_hand.State, Is.EqualTo(ManipulatorState.Idle));
                }
                else Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));

                Assert.That((_editor.Sentences.Count, _hand.Dragged.Count), Is.EqualTo((count, 0)));
                _editor.Undo();
            }
        }

        [Test]
        public void TheRestStillMovesWhenAPartIsGone()
        {
            _hand.Select(_editor.GetNode("p3"), _editor.GetNode("p2"));
            Press("p2");
            _hand.Move(new Vector2(11, 0));
            _editor.Run("DROP p3");
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That((News.Last(), Selected.Single()), Is.EqualTo(("MOVE p2 BY (1, 0)", "p2")));
        }

        // Dropping --------------------
        [Test]
        public void TheSelectionCanBeDropped()
        {
            Assert.That((_hand.DropSelected(), News.Count()), Is.EqualTo((false, 0)));
            _hand.Select(_editor.GetNode("p1"));
            Assert.That(_hand.DropSelected(), Is.True);
            Assert.That(News, Is.EqualTo(new[] { "DROP p1" }));
            Assert.That((_hand.Selected.Count, _editor.Find("l1").Count), Is.EqualTo((0, 0)));

            _editor.Undo();
            _hand.Select(_editor.GetNode("p1"), _editor.GetLine("c"));
            Assert.That(_hand.DropSelected(true), Is.True);
            Assert.That(News, Is.EqualTo(new[] { "SINGLE DROP p1, c" }));
            Assert.That(_editor.GetLine("l1").From, Is.Null);
        }

        [Test]
        public void ARefusedDropChangesNothing()
        {
            var node = _editor.GetNode("p1");
            node.IsLocked = true;
            _hand.Select(node);
            var picture = new Picture(_editor);
            Assert.That(_hand.DropSelected(), Is.False);
            Assert.That(_hand.Refusal, Is.Not.Empty.And.Not.StartWith("Line"));
            Assert.That(Selected, Is.EqualTo(new[] { "p1" }));
            picture.CheckSame(new Picture(_editor));

            node.IsLocked = false;
            Assert.That((_hand.DropSelected(), _hand.Refusal), Is.EqualTo((true, (string)null)));
        }

        // Events and lifetime --------------------
        [Test]
        public void TheSelectionIsThereBeforeAnybodyHearsOfTheMove()
        {
            var told = new List<string>();
            _editor.Changed += () => told.Add($"changed {string.Join(", ", Selected)}");
            _hand.SelectionChanged += () => told.Add("selected");
            Drag("p2", 1, 0);
            Assert.That(told, Is.EqualTo(new[] { "changed p2", "selected" }));

            // What was moved stays there when a listener fails.
            _editor.Changed += () => throw new ArithmeticException();
            Assert.Throws<ArithmeticException>(() => Drag("p1", 0, 1));
            Assert.That(_editor.GetNode("p1").Position, Is.EqualTo(new Vector2(0, 1)));
            Assert.That((Selected.Single(), told.Last()), Is.EqualTo(("p1", "selected")));
            Assert.That((_hand.State, _hand.Dragged.Count, _hand.Refusal),
                Is.EqualTo((ManipulatorState.Idle, 0, (string)null)));
        }

        // A mistake in what a listener runs is not one of the drag.
        [Test]
        public void TheMistakeOfAListenerIsNoRefusal()
        {
            var isFirst = true;
            _editor.Changed += () =>
            {
                if (!isFirst) return;
                isFirst = false;
                _editor.Run("DROP nobody");
            };
            Assert.Throws<GdlException>(() => Drag("p1", 0, 1));
            Assert.That((News.Single(), _hand.Refusal), Is.EqualTo(("MOVE p1 TO (0, 1)", (string)null)));
        }

        [Test]
        public void ItLetsGoOfTheEditor()
        {
            var count = 0;
            Click("p3");
            _hand.SelectionChanged += () => count++;
            _hand.Dispose();
            _hand.Dispose();
            _editor.Run("DROP p3");
            Assert.That(count, Is.EqualTo(0));
            Assert.Throws<ObjectDisposedException>(() => _hand.Select());
            Assert.Throws<ObjectDisposedException>(() => _hand.DropSelected());
            Assert.Throws<ArgumentNullException>(() => _ = new GdlManipulator<Vector2>(null));
        }

        [Test]
        public void ItWorksInSolidSpace()
        {
            var editor = new GdlEditor<Vector3>(new SolidGdlSpace());
            editor.Run("DEFINE point a AS (0, 0, 0) DEFINE point b AS (4, 0, 0) DEFINE line l FROM a, b");
            using var hand = new GdlManipulator<Vector3>(editor) { DragDistance = 1f };
            var line = (IReadOnlySegment<Vector3>)editor.Find("l").Single();
            hand.Press(new Vector3(2, 0, 0), new Detection<Vector3>(new Vector3(2, 0, 0), segment: line));
            hand.Move(new Vector3(2, 0, 1));
            Assert.That(hand.State, Is.EqualTo(ManipulatorState.Holding));
            hand.Move(new Vector3(2, 0, 3));
            Assert.That(hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(editor.Sentences.Last(), Is.EqualTo("MOVE l BY (0, 0, 3)"));
        }
    }
}
