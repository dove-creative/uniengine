using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.GdlFixture;
using Node = BlackThunder.GeoSystem.Geometry.Planar.Node;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;
using SegmentPin = BlackThunder.GeoSystem.RouteSystem.Planar.SegmentPin;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("Gdl")]
    [Category("NetworkCreators")]
    public class GdlCreatorTests
    {
        private GdlEditor<Vector2> _editor;
        private LinearGeometricNetworkCreator<Vector2> _creator;
        private Detection<Vector2> _detection;


        [SetUp]
        public void SetUp()
        {
            _editor = CreateEditor();
            _creator = new LinearGeometricNetworkCreator<Vector2>(() => _detection, _editor);
            _creator.Begin();
        }

        private bool Click(Detection<Vector2> detection, out NetworkCreation<Vector2> creation)
        {
            _detection = detection;
            return _creator.TryConfirm(out creation);
        }

        private NetworkCreation<Vector2> Click(float x, float y) => Click(new Detection<Vector2>(new Vector2(x, y)));
        private NetworkCreation<Vector2> Click(string name) =>
            Click(new Detection<Vector2>(default, _editor.Get<INode<Vector2>>(name)));
        private NetworkCreation<Vector2> ClickOn(string line, float x, float y) =>
            Click(new Detection<Vector2>(new Vector2(x, y), segment: _editor.GetLine(line)));

        private NetworkCreation<Vector2> Click(Detection<Vector2> detection)
        {
            Assert.That(Click(detection, out var creation), Is.True);
            return creation;
        }


        // Clicks --------------------
        [Test]
        public void AClickIsAText()
        {
            var first = Click(0, 0);
            var second = Click(3, 4);
            var third = Click("p1");
            Assert.That(_editor.Sentences, Is.EqualTo(new[]
            {
                "DEFINE point p1 AS (0, 0)", "DEFINE point p2 AS (3, 4)", "DEFINE line l1 FROM p1, p2",
                "DEFINE line l2 FROM p2, p1",
            }));
            var (p1, p2) = (_editor.GetNode("p1"), _editor.GetNode("p2"));
            Assert.That((first.Node, first.Segment, first.IsNewNode), Is.EqualTo((p1, (object)null, true)));
            Assert.That((second.Node, second.Segment), Is.EqualTo((p2, _editor.GetLine("l1"))));
            Assert.That((third.Node, third.Segment, third.IsNewNode), Is.EqualTo((p1, _editor.GetLine("l2"), false)));

            // The same point again is nothing to draw.
            Assert.That(Click(new Detection<Vector2>(default, p1), out var none), Is.False);
            Assert.That((none.Node, _creator.AnchorNode, _editor.Sentences.Count), Is.EqualTo(((object)null, p1, 4)));
        }

        [Test]
        public void AClickOnALineSplitsIt()
        {
            Click(0, 0);
            var line = (Segment)Click(10, 0).Segment;
            Click(5, 5);
            var creation = ClickOn("l1", 4, 0);

            Assert.That(_editor.Sentences.Skip(5), Is.EqualTo(new[]
            {
                "DEFINE point p4 ON l1 AT 4", "SPLIT l1 AT p4 INTO l1, l3", "DEFINE line l4 FROM p3, p4",
            }));
            Assert.That((creation.Node, creation.IsNewNode), Is.EqualTo((_editor.GetNode("p4"), true)));
            Assert.That((creation.Segment, _creator.AnchorNode), Is.EqualTo((_editor.GetLine("l4"), creation.Node)));
            Assert.That((line.To, _editor.GetLine("l3").From), Is.EqualTo((creation.Node, creation.Node)));
            Assert.That(creation.Node.Segments.Count(), Is.EqualTo(3));
        }

        [Test]
        public void WithTheSpecialKeyThePointIsOnlyAttached()
        {
            Click(0, 0);
            Click(10, 0);
            _creator.Cancel();
            _creator.IsAttaching = true;
            var creation = ClickOn("l1", 4, 0);
            Click(5, 5);

            Assert.That(_editor.Sentences.Skip(3), Is.EqualTo(new[]
            {
                "DEFINE point p3 ON l1 AT 4", "DEFINE point p4 AS (5, 5)", "DEFINE line l2 FROM p3, p4",
            }));
            Assert.That(((SegmentPin)creation.Node).AnchorSegment, Is.SameAs(_editor.GetLine("l1")));

            // The key can be let go in between.
            _creator.IsAttaching = false;
            ClickOn("l1", 8, 0);
            Assert.That(_editor.GetLine("l1").Length, Is.EqualTo(8f));
            Assert.That(_editor.Get<SegmentPin>("p3").AnchorSegment, Is.SameAs(_editor.GetLine("l1")));
        }

        // The place that was detected does not have to be exactly on the line.
        [TestCase(4f, 0.5f)]
        [TestCase(-0.5f, 0.2f)]
        [TestCase(10.4f, 0f)]
        public void TheNearestPlaceOfALineCounts(float x, float y)
        {
            Click(0, 0);
            Click(10, 0);
            _creator.Cancel();
            var count = _editor.Sentences.Count;
            var creation = ClickOn("l1", x, y);

            // At an end of the line there is a point already.
            if (x < 0f || x > 10f)
            {
                Assert.That(creation.Node, Is.SameAs(_editor.GetNode(x < 0f ? "p1" : "p2")));
                Assert.That((creation.IsNewNode, _editor.Sentences.Count), Is.EqualTo((false, count)));
            }
            else Assert.That(creation.Node.Position, Is.EqualTo(new Vector2(x, 0f)));
        }

        [Test]
        public void WhatHasNoNameGetsOne()
        {
            var node = new Node(new Vector2(1, 2));
            using var line = new Segment(new Node(), new Node(new Vector2(0, -6)));
            // Nothing is there to be written before the second click.
            Click(new Detection<Vector2>(default, node));
            Assert.That((_editor.Sentences.Count, _editor.CanUndo), Is.EqualTo((0, false)));

            Click(new Detection<Vector2>(new Vector2(0, -2), segment: line));
            Assert.That(_editor.Sentences, Is.EqualTo(new[]
            {
                "DEFINE l1 AS selected  -- (0, 0) to (0, -6)", "DEFINE point p1 ON l1 AT 2",
                "SPLIT l1 AT p1 INTO l1, l2",
                "DEFINE p2 AS selected  -- (1, 2)", "DEFINE line l3 FROM p2, p1",
            }));
            Assert.That(_editor.Undo() && _creator.AnchorNode == node && _editor.Names.Count == 0, Is.True);
        }

        [Test]
        public void ARefusedClickChangesNothing()
        {
            Click(0, 0);
            Click(10, 0);
            Click(5, 5);
            var (anchor, picture) = (_creator.AnchorNode, new Picture(_editor));

            // Nothing can be connected with something that is locked, and it cannot be split.
            var line = _editor.GetLine("l1");
            _editor.GetNode("p2").IsLocked = true;
            Assert.Throws<InvalidOperationException>(() => Click("p2"));
            Assert.Throws<InvalidOperationException>(() => ClickOn("l1", 4, 0));
            _editor.GetNode("p2").IsLocked = false;

            // A line that follows others cannot be split. Something that is gone cannot be chosen.
            using var clip = new BlackThunder.GeoSystem.RouteSystem.Planar.Clip(
                new SegmentPin(line, new Location(1)), new SegmentPin(line, new Location(9)));
            Assert.That(Click(new Detection<Vector2>(new Vector2(4, 0), segment: clip), out _), Is.False);
            picture.CheckSame(new Picture(_editor));
            _editor.Run("DROP p2");
            Assert.That(Click(new Detection<Vector2>(new Vector2(4, 0), segment: line), out _), Is.False);
            Assert.That(Click(new Detection<Vector2>(default, (INode<Vector2>)line.To ?? anchor), out _), Is.False);
            Assert.That(_creator.AnchorNode, Is.SameAs(anchor));
        }

        // Undo while drawing --------------------
        [Test]
        public void TheAnchorGoesBackWithTheClick()
        {
            var anchors = new Stack<INode<Vector2>>();
            foreach (var click in new Action[]
            {
                () => Click(0, 0), () => Click(10, 0), () => Click(5, 5), () => ClickOn("l1", 4, 0), () => Click("p2"),
            })
            {
                anchors.Push(_creator.AnchorNode);
                click();
            }

            while (anchors.Count > 0)
            {
                Assert.That(_editor.Undo(), Is.True);
                Assert.That(_creator.AnchorNode, Is.SameAs(anchors.Pop()));
            }

            _detection = default;
            _creator.Update();
            Assert.That((_creator.State, _editor.Names.Count), Is.EqualTo((LinearNetworkCreatorState.PutFirstNode, 0)));
            Click(1, 1);
            Assert.That(_editor.Sentences, Is.EqualTo(new[] { "DEFINE point p1 AS (1, 1)" }));
        }

        [Test]
        public void AWayThatHasEndedDoesNotBeginAgain()
        {
            Click(0, 0);
            Click(10, 0);
            _creator.Cancel();
            _editor.Undo();
            Assert.That((_creator.AnchorNode, _creator.IsCreating), Is.EqualTo(((object)null, true)));

            Click(20, 0);
            Click(30, 0);
            _creator.Finish();
            _editor.Undo();
            Assert.That((_creator.AnchorNode, _creator.IsCreating), Is.EqualTo(((object)null, false)));
        }

        [Test]
        public void AnAnchorThatIsGoneIsReleased()
        {
            Click(0, 0);
            Click(10, 0);
            _editor.Run("DROP p2");
            _creator.Update();
            Assert.That(_creator.State, Is.EqualTo(LinearNetworkCreatorState.PutFirstNode));
            var creation = Click(5, 5);
            Assert.That(creation.Segment, Is.Null);

            // It does not come back by itself either.
            _editor.Undo();
            _editor.Undo();
            Assert.That((_editor.Names, _creator.AnchorNode), Is.EqualTo((new[] { "p1", "p2", "l1" }, (object)null)));
        }

        // Events --------------------
        [Test]
        public void TheAnchorIsThereBeforeAnybodyHearsOfThePoint()
        {
            var told = new List<string>();
            _editor.Added += each => told.Add(each == _creator.AnchorNode ? "anchor" : each.GetType().Name);
            _editor.Changed += () => told.Add("changed");
            _creator.Created += creation => told.Add("created");
            Click(0, 0);
            Click(1, 0);
            Assert.That(told, Is.EqualTo(new[]
            {
                "anchor", "changed", "created", "anchor", "Segment", "changed", "created",
            }));

            // What was drawn stays when a listener fails.
            _editor.Changed += () => throw new ArithmeticException();
            Assert.Throws<ArithmeticException>(() => Click(2, 0));
            Assert.That(_creator.AnchorNode, Is.SameAs(_editor.GetNode("p3")));
        }

        // The log --------------------
        // Draws at random, edits in between, and undoes some of it. The sentences make exactly the same again.
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void TheSentencesDrawTheSameAgain(int seed)
        {
            var random = new Random(seed);
            for (int step = 0; step < 300; step++)
            {
                var names = _editor.Names.ToArray();
                var lines = names.Where(name => _editor.Find(name).Single() is Segment { Length: > 0.1f }).ToArray();
                var points = names.Where(name => _editor.Find(name).Single() is INode<Vector2>).ToArray();
                _creator.IsAttaching = random.Next(3) == 0;

                switch (random.Next(10))
                {
                    case 0 when points.Length > 0:
                        Click(new Detection<Vector2>(default, Pick<INode<Vector2>>(points)), out _);
                        break;
                    case 1 or 2 or 3 when lines.Length > 0:
                        var line = Pick<Segment>(lines);
                        line.TryGetPosition(new Location((float)random.NextDouble(), LocationKind.Rate), out var place);
                        Click(new Detection<Vector2>(place, segment: line), out _);
                        break;
                    case 4:
                        _creator.Cancel();
                        if (!_creator.IsCreating) _creator.Begin();
                        break;
                    case 5:
                        _editor.Undo();
                        break;
                    case 6 when points.Length > 0:
                        var nodes = points.Where(name => _editor.Find(name).Single() is Node).ToArray();
                        if (nodes.Length == 0) break;
                        _editor.Run($"MOVE {nodes[random.Next(nodes.Length)]} BY {_editor.Space.Write(Next() / 10f)}");
                        break;
                    case 7 when names.Length > 20:
                        _editor.Run($"{(random.Next(2) == 0 ? "SINGLE " : "")}DROP {names[random.Next(names.Length)]}");
                        break;
                    default:
                        Click(new Detection<Vector2>(Next()), out _);
                        break;
                }
            }

            CheckConnections(_editor);
            Assert.That(_editor.Sentences.Count, Is.GreaterThan(100));
            Assert.That(CreateEditor(_editor.Sentences.ToArray()).Describe(), Is.EqualTo(_editor.Describe()));
            Assert.That(CreateEditor(string.Join("\n", _editor.Sentences)).Describe(), Is.EqualTo(_editor.Describe()));

            T Pick<T>(string[] names) => _editor.Get<T>(names[random.Next(names.Length)]);
            Vector2 Next() => new((float)random.NextDouble() * 100f, (float)random.NextDouble() * 100f);
        }

        // Factories --------------------
        // With factories of its own, a creator does not touch the line. The factory gets everything that was detected.
        [Test]
        public void AFactoryDecidesAboutALine()
        {
            using var line = new Segment(new Node(), new Node(new Vector2(10, 0)));
            var detection = new Detection<Vector2>(new Vector2(4, 0), segment: line);
            var given = default(Detection<Vector2>);
            using var creator = new LinearGeometricNetworkCreator<Vector2>(
                () => detection,
                (Detection<Vector2> hit, out INode<Vector2> node) =>
                {
                    given = hit;
                    node = new Node(hit.Position);
                    return true;
                },
                RefuseLine);
            creator.Begin();
            foreach (var isAttaching in new[] { false, true })
            {
                creator.IsAttaching = isAttaching;
                Assert.That(creator.TryConfirm(out var creation), Is.True);
                Assert.That((given.Segment, creation.Node, line.Length), Is.EqualTo((line, creator.AnchorNode, 10f)));
                creator.Cancel();
            }
        }

        private static bool RefuseLine(INode<Vector2> from, INode<Vector2> to, out IReadOnlySegment<Vector2> line)
        {
            line = null;
            return false;
        }

        // The anchor belongs to the network. It stays whatever a factory does with it.
        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(true, true)]
        public void AFactoryMustNotReturnTheAnchor(bool isMade, bool throws)
        {
            using var anchor = new Node();
            var detection = new Detection<Vector2>(default, anchor);
            using var creator = new LinearGeometricNetworkCreator<Vector2>(
                () => detection,
                (Detection<Vector2> hit, out INode<Vector2> node) =>
                {
                    node = anchor;
                    return throws ? throw new ArithmeticException() : isMade;
                },
                RefuseLine);
            creator.Begin();
            Assert.That(creator.TryConfirm(out _), Is.True);
            detection = new Detection<Vector2>(Vector2.One);

            if (throws) Assert.Throws<ArithmeticException>(() => creator.TryConfirm(out _));
            else if (isMade) Assert.Throws<InvalidOperationException>(() => creator.TryConfirm(out _));
            else Assert.That(creator.TryConfirm(out _), Is.False);
            Assert.That((anchor.IsDisposed, creator.AnchorNode), Is.EqualTo((false, anchor)));
        }

        [Test]
        public void AFactoryMustNotEndTheAnchor()
        {
            var detection = default(Detection<Vector2>);
            LinearGeometricNetworkCreator<Vector2> creator = null;
            creator = new LinearGeometricNetworkCreator<Vector2>(
                () => detection,
                (Detection<Vector2> hit, out INode<Vector2> node) =>
                {
                    (creator.AnchorNode as Node)?.Dispose();
                    node = new Node(hit.Position);
                    return true;
                },
                (INode<Vector2> from, INode<Vector2> to, out IReadOnlySegment<Vector2> made) =>
                {
                    made = new Segment((Node)from, (Node)to);
                    return true;
                });
            creator.Begin();
            Assert.That(creator.TryConfirm(out _), Is.True);
            detection = new Detection<Vector2>(Vector2.One);
            Assert.Throws<InvalidOperationException>(() => creator.TryConfirm(out _));
        }

        [Test]
        public void AnEditorIsNeeded()
        {
            Assert.Throws<ArgumentNullException>(() => _ = new LinearGeometricNetworkCreator<Vector2>(null, _editor));
            Assert.Throws<ArgumentNullException>(
                () => _ = new LinearGeometricNetworkCreator<Vector2>(() => default, null));
            Assert.That(_creator.NodeFactory(new Detection<Vector2>(Vector2.One), out var node), Is.True);
            Assert.That(node.Position, Is.EqualTo(Vector2.One));
            _editor.Dispose();
            Assert.Throws<ObjectDisposedException>(() => Click(1, 1));
        }
    }
}
