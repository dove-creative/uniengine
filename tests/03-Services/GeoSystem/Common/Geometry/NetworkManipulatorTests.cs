using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using NUnit.Framework;
using Node = BlackThunder.GeoSystem.Geometry.Planar.Node;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("NetworkManipulators")]
    public class NetworkManipulatorTests
    {
        private static readonly string[] _hooks = { "TryHold", "Click", "BeginDrag", "Drag", "EndDrag", "TakeBack" };

        private Recorder _hand;


        [SetUp]
        public void SetUp() => _hand = new Recorder { DragDistance = 2f };


        // Writes down which rules are asked. A thing is only a word here, and so the positions are numbers.
        private class Recorder : NetworkManipulator<float>
        {
            public List<string> Calls { get; } = new();
            public object Thing { get; set; } = "thing";
            public bool IsRefusing { get; set; }
            public bool IsThingGone { get; set; }
            // What the rule of this name does in addition.
            public Dictionary<string, Action> Actions { get; } = new();

            private void Tell(string name)
            {
                Calls.Add(name);
                if (Actions.TryGetValue(name, out var action)) action();
            }

            protected override bool TryHold(Detection<float> detection, out object held)
            {
                held = Thing;
                Tell("TryHold");
                return !IsRefusing;
            }

            protected override float Measure(float from, float to) => Math.Abs(to - from);
            protected override bool IsGone(object thing) => IsThingGone;
            protected override void Click() => Tell("Click");
            protected override void BeginDrag() => Tell("BeginDrag");
            protected override void Drag() => Tell("Drag");

            protected override bool EndDrag()
            {
                Tell("EndDrag");
                return !IsRefusing;
            }

            protected override void TakeBack() => Tell("TakeBack");
        }

        private static Recorder Create(ManipulatorState state)
        {
            var hand = new Recorder { DragDistance = 2f };
            if (state != ManipulatorState.Idle) hand.Press(10f, default);
            if (state == ManipulatorState.Dragging) hand.Move(20f);
            Assert.That(hand.State, Is.EqualTo(state));
            hand.Calls.Clear();

            return hand;
        }


        // The diagram --------------------
        // The document says in one line for each way what leads to it and which rules are asked. Everything that it
        // does not say must change nothing.
        [Test]
        public void TheDiagramOfTheDocumentIsTrue()
        {
            var ways = ReadDiagram();
            var used = new HashSet<Way>();
            var cases = new[]
            {
                ("Press", ""), ("Press", "refused"), ("Move", "near"), ("Move", "far"), ("Move", "gone"),
                ("Release", ""), ("Release", "refused"), ("Release", "gone"), ("Cancel", ""),
            };

            foreach (ManipulatorState state in Enum.GetValues(typeof(ManipulatorState)))
            foreach (var (call, guard) in cases)
            {
                var way = ways.SingleOrDefault(each => (each.From, each.Call, each.Guard) == (state, call, guard))
                    ?? ways.SingleOrDefault(each => (each.From, each.Call, each.Guard) == (state, call, ""));
                if (way != null) used.Add(way);

                var hand = Create(state);
                (hand.IsRefusing, hand.IsThingGone) = (guard == "refused", guard == "gone");
                if (call == "Press") hand.Press(10f, default);
                else if (call == "Move") hand.Move(guard == "far" ? 30f : 11f);
                else if (call == "Release") hand.Release();
                else hand.Cancel();

                var name = $"{state} {call} [{guard}]";
                Assert.That(hand.State, Is.EqualTo(way?.To ?? state), name);
                Assert.That(hand.Calls, Is.EqualTo(way?.Hooks ?? Array.Empty<string>()), name);
            }

            Assert.That(used, Is.EquivalentTo(ways));
        }

        private class Way
        {
            public ManipulatorState From { get; set; }
            public ManipulatorState To { get; set; }
            public string Call { get; set; }
            public string Guard { get; set; }
            public string[] Hooks { get; set; }
        }

        // From --> To : Call [guard] / Hook, Hook
        private static Way[] ReadDiagram()
        {
            var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            const string path = "docs/02. UniEngine/03-Services/GeoSystem/Domain/NetworkManipulators.md";
            while (!File.Exists(Path.Combine(folder.FullName, path))) folder = folder.Parent;

            var lines = File.ReadAllLines(Path.Combine(folder.FullName, path)).Select(line => line.Trim())
                .SkipWhile(line => line != "stateDiagram-v2").Skip(1).TakeWhile(line => line != "```").ToArray();
            Assert.That(lines[0], Is.EqualTo("[*] --> Idle"));
            Assert.That(new Recorder().State, Is.EqualTo(ManipulatorState.Idle));

            return lines.Skip(1).Select(line =>
            {
                var parts = line.Split(new[] { " --> ", " : ", " / " }, StringSplitOptions.None);
                var call = parts[2].Split(new[] { " [", "]" }, StringSplitOptions.None);
                var hooks = parts.Length > 3 ? parts[3].Split(new[] { ", " }, StringSplitOptions.None) : new string[0];
                Assert.That(hooks, Is.SubsetOf(_hooks), line);
                return new Way
                {
                    From = Enum.Parse<ManipulatorState>(parts[0]),
                    To = Enum.Parse<ManipulatorState>(parts[1]),
                    Call = call[0],
                    Guard = call.Length > 1 ? call[1] : "",
                    Hooks = hooks,
                };
            }).ToArray();
        }

        // Gestures --------------------
        [Test]
        public void EachGestureEndsInOneWay()
        {
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.None));
            Assert.That(_hand.Cancel(), Is.False);

            _hand.Press(0f, default);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Clicked));
            _hand.Press(0f, default);
            _hand.Move(5f);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            _hand.Press(0f, default);
            _hand.Move(5f);
            _hand.IsRefusing = true;
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            _hand.IsRefusing = false;
            _hand.Press(0f, default);
            Assert.That(_hand.Cancel(), Is.True);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.None));
        }

        [Test]
        public void ADragStaysOneWhenThePointerComesBack()
        {
            _hand.Press(0f, default);
            _hand.Move(5f);
            _hand.Move(0f);
            Assert.That(_hand.State, Is.EqualTo(ManipulatorState.Dragging));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
            Assert.That(_hand.Calls, Is.EqualTo(new[] { "TryHold", "BeginDrag", "Drag", "Drag", "EndDrag" }));
        }

        // It is measured from where the gesture began, and not from the last movement.
        [Test]
        public void AClickCanMoveALittle()
        {
            _hand.Press(1f, default);
            foreach (var position in new[] { 2f, 3f, -1f }) _hand.Move(position);
            Assert.That((_hand.State, _hand.Position), Is.EqualTo((ManipulatorState.Holding, -1f)));
            _hand.Move(3.01f);
            Assert.That(_hand.State, Is.EqualTo(ManipulatorState.Dragging));

            // Without a distance only a pointer that stays where it is can click.
            _hand.Cancel();
            _hand.DragDistance = 0f;
            _hand.Press(1f, default);
            _hand.Move(1f);
            Assert.That(_hand.State, Is.EqualTo(ManipulatorState.Holding));
            _hand.Move(1.01f);
            Assert.That(_hand.State, Is.EqualTo(ManipulatorState.Dragging));
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        public void TheDistanceIsNotNegative(float distance)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => _hand.DragDistance = distance);
            Assert.That(_hand.DragDistance, Is.EqualTo(2f));
        }

        [Test]
        public void ItTellsWhatGoesOn()
        {
            var detection = new Detection<float>(7f);
            _hand.Press(1f, detection);
            _hand.Move(9f);
            Assert.That((_hand.Held, _hand.Detection.Position, _hand.Start, _hand.Position),
                Is.EqualTo(((object)"thing", 7f, 1f, 9f)));

            // The rules can still ask for it when the gesture ends.
            var told = new List<(ManipulatorState, object, float)>();
            _hand.Actions["EndDrag"] = _hand.Actions["TakeBack"] =
                () => told.Add((_hand.State, _hand.Held, _hand.Position));
            _hand.IsRefusing = true;
            _hand.Release();
            Assert.That(told, Is.EqualTo(Enumerable.Repeat((ManipulatorState.Dragging, (object)"thing", 9f), 2)));
            Assert.That((_hand.State, _hand.Held, _hand.Detection.Position, _hand.Start, _hand.Position),
                Is.EqualTo((ManipulatorState.Idle, (object)null, 0f, 0f, 0f)));
        }

        // The button of another gesture does not disturb the one that goes on.
        [TestCase(ManipulatorState.Holding)]
        [TestCase(ManipulatorState.Dragging)]
        public void ThereIsOneGestureAtATime(ManipulatorState state)
        {
            var hand = Create(state);
            var before = (hand.State, hand.Held, hand.Start, hand.Position);
            hand.Thing = "other";
            Assert.That(hand.Press(50f, default), Is.False);
            Assert.That((hand.State, hand.Held, hand.Start, hand.Position), Is.EqualTo(before));
        }

        // A free place cannot get lost.
        [Test]
        public void AFreePlaceCanBeHeld()
        {
            (_hand.Thing, _hand.IsThingGone) = (null, true);
            Assert.That(_hand.Press(0f, default), Is.True);
            _hand.Move(5f);
            Assert.That((_hand.State, _hand.Held), Is.EqualTo((ManipulatorState.Dragging, (object)null)));
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Dragged));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WhatWasDisposedIsGoneWithoutARule(bool isDragging)
        {
            var node = new Node();
            _hand.Thing = node;
            _hand.Press(0f, default);
            if (isDragging) _hand.Move(5f);
            node.Dispose();
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That(_hand.Calls.Contains("TakeBack"), Is.EqualTo(isDragging));
            Assert.That(_hand.Calls, Has.No.Member("Click").And.No.Member("EndDrag"));
        }

        // Failures --------------------
        [TestCaseSource(nameof(_hooks))]
        public void ARuleThatThrowsEndsTheGesture(string hook)
        {
            _hand.Actions[hook] = () => throw new ArithmeticException();
            Assert.Throws<ArithmeticException>(() =>
            {
                _hand.Press(0f, default);
                if (hook != "Click") _hand.Move(5f);
                if (hook == "TakeBack") _hand.Cancel();
                else _hand.Release();
            });

            Assert.That((_hand.State, _hand.Held), Is.EqualTo((ManipulatorState.Idle, (object)null)));
            var count = hook is "TryHold" or "Click" ? 0 : 1;
            Assert.That(_hand.Calls.Count(call => call == "TakeBack"), Is.EqualTo(count));

            // It can be used again.
            _hand.Actions.Clear();
            _hand.Press(0f, default);
            Assert.That(_hand.Release(), Is.EqualTo(ManipulatorResult.Clicked));
        }

        [Test]
        public void ARuleCannotBeginOrEndAGesture([ValueSource(nameof(_hooks))] string hook)
        {
            var attempts = 0;
            _hand.Actions[hook] = () =>
            {
                foreach (var call in new Action[]
                {
                    () => _hand.Press(0f, default), () => _hand.Move(1f), () => _hand.Release(), () => _hand.Cancel(),
                    _hand.Dispose,
                })
                {
                    Assert.Throws<InvalidOperationException>(() => call());
                    attempts++;
                }
            };
            _hand.Press(0f, default);
            if (hook != "Click") _hand.Move(5f);
            if (hook == "TakeBack") _hand.Cancel();
            else _hand.Release();

            Assert.That((_hand.State, _hand.IsDisposed), Is.EqualTo((ManipulatorState.Idle, false)));
            Assert.That(attempts, Is.GreaterThanOrEqualTo(5));
        }

        // Lifetime --------------------
        [TestCase(ManipulatorState.Idle, 0)]
        [TestCase(ManipulatorState.Holding, 0)]
        [TestCase(ManipulatorState.Dragging, 1)]
        public void DisposingCancels(ManipulatorState state, int count)
        {
            var hand = Create(state);
            hand.Dispose();
            hand.Dispose();
            Assert.That(hand.Calls, Is.EqualTo(Enumerable.Repeat("TakeBack", count)));
            Assert.That((hand.State, hand.IsDisposed), Is.EqualTo((ManipulatorState.Idle, true)));
            Assert.Throws<ObjectDisposedException>(() => hand.Press(0f, default));
            Assert.Throws<ObjectDisposedException>(() => hand.Move(0f));
            Assert.Throws<ObjectDisposedException>(() => hand.Release());
            Assert.Throws<ObjectDisposedException>(() => hand.Cancel());
        }

        [Test]
        public void DisposingEndsEvenWhenNothingCanBeTakenBack()
        {
            var hand = Create(ManipulatorState.Dragging);
            hand.Actions["TakeBack"] = () => throw new ArithmeticException();
            Assert.Throws<ArithmeticException>(hand.Dispose);
            Assert.That((hand.State, hand.IsDisposed), Is.EqualTo((ManipulatorState.Idle, true)));
        }

        // Rules of its own --------------------
        // Slides nodes along the x axis, and moves them as long as the drag goes on. It needs no editor and no state of
        // its own.
        private class Slider : NetworkManipulator<Vector2>
        {
            private Vector2 _origin;

            protected override bool TryHold(Detection<Vector2> detection, out object held)
            {
                held = detection.Node as Node;
                return held != null;
            }

            protected override float Measure(Vector2 from, Vector2 to) => Vector2.Distance(from, to);
            protected override void Click() => ((Node)Held).Position = Vector2.Zero;
            protected override void BeginDrag() => _origin = ((Node)Held).Position;
            protected override void Drag() =>
                ((Node)Held).Position = _origin + new Vector2(Position.X - Start.X, 0f);
            protected override bool EndDrag() => ((Node)Held).Position.X >= 0f;

            protected override void TakeBack()
            {
                if (Held is Node { IsDisposed: false } node) node.Position = _origin;
            }
        }

        [Test]
        public void ADomainCanMoveThingsDuringTheDrag()
        {
            using var node = new Node(new Vector2(3, 4));
            using var slider = new Slider { DragDistance = 0.5f };
            Assert.That(slider.Press(Vector2.Zero, default), Is.False);

            Drag(new Vector2(2, 9));
            Assert.That(node.Position, Is.EqualTo(new Vector2(5, 4)));
            Assert.That(slider.Release(), Is.EqualTo(ManipulatorResult.Dragged));

            // Its own rule says that it cannot stay there.
            Drag(new Vector2(-8, 0));
            Assert.That(node.Position, Is.EqualTo(new Vector2(-3, 4)));
            Assert.That(slider.Release(), Is.EqualTo(ManipulatorResult.Canceled));
            Assert.That(node.Position, Is.EqualTo(new Vector2(5, 4)));

            Drag(new Vector2(1, 0));
            slider.Cancel();
            Assert.That(node.Position, Is.EqualTo(new Vector2(5, 4)));
            slider.Press(node.Position, new Detection<Vector2>(node.Position, node));
            slider.Release();
            Assert.That(node.Position, Is.EqualTo(Vector2.Zero));

            void Drag(Vector2 way)
            {
                Assert.That(slider.Press(node.Position, new Detection<Vector2>(node.Position, node)), Is.True);
                slider.Move(node.Position + way);
            }
        }
    }
}
