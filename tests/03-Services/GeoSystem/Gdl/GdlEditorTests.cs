using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Core;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.GdlFixture;
using INode = BlackThunder.GeoSystem.Geometry.Planar.INode;
using Node = BlackThunder.GeoSystem.Geometry.Planar.Node;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;
using SegmentPin = BlackThunder.GeoSystem.RouteSystem.Planar.SegmentPin;
using Solid = BlackThunder.GeoSystem.Geometry.Solid;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("Gdl")]
    public class GdlEditorTests
    {
        private const string Line = "DEFINE point p AS (0, 0) DEFINE point q AS (10, 0) DEFINE line a FROM p, q ";

        private class Road : Segment
        {
            public Road(INode from, INode to) : base(from, to) { }
        }

        // Makes lines of its own, and none that is longer than 20.
        private class RoadSpace : PlanarGdlSpace
        {
            public override bool TryCreateLine(
                INode<Vector2> from, INode<Vector2> to, out IReadOnlySegment<Vector2> line)
            {
                line = new Road((INode)from, (INode)to);
                Made.Add(line);
                return line.Length <= 20f;
            }

            public List<IReadOnlySegment<Vector2>> Made { get; } = new();
        }


        // Making --------------------
        [Test]
        public void PointsAndLinesAreMade()
        {
            var editor = CreateEditor(
                "DEFINE point p0 AS (0, 0)", "DEFINE point p1 AS (3, 4) DEFINE line a FROM p0, p1");
            var line = editor.GetLine("a");

            Assert.That(
                (line.From, line.To, line.Length), Is.EqualTo((editor.GetNode("p0"), editor.GetNode("p1"), 5f)));
            Assert.That(line.ShaperEntry, Is.Null);
            Assert.That(editor.GetNode("p1").Segments, Is.EqualTo(new[] { line }));
            Assert.That(editor.Names, Is.EqualTo(new[] { "p0", "p1", "a" }));
            Assert.That(editor.Sentences, Is.EqualTo(new[]
            {
                "DEFINE point p0 AS (0, 0)", "DEFINE point p1 AS (3, 4)", "DEFINE line a FROM p0, p1",
            }));
        }

        [Test]
        public void ALineCanBeCurved()
        {
            var editor = CreateEditor(Line
                + "DEFINE line b FROM p, q WITH quadratic((4, 6)) DEFINE line c FROM p, q WITH cubic((1, 6), (9, -6))");
            Check("b", new QuadraticBezierShaper(), new Vector2(4, 6));
            Check("c", new CubicBezierShaper(), new Vector2(1, 6), new Vector2(9, -6));

            void Check(string name, IShaper<Vector2> shaper, params Vector2[] handles)
            {
                var entry = shaper.CreateEntry();
                foreach (var each in handles) entry.Handles.Add(new ControlHandle<Vector2>(each));
                using var expected = new Segment(new Node(), new Node(new Vector2(10, 0)), entry);

                Assert.That(editor.GetLine(name).Hinges, Is.EqualTo(expected.Hinges));
                Assert.That(editor.GetLine(name).ShaperEntry.Shaper, Is.InstanceOf(shaper.GetType()));
            }
        }

        [Test]
        public void APointStaysOnTheLineThatItIsAttachedTo()
        {
            var editor = CreateEditor(Line, "DEFINE point r ON a AT 3 DEFINE point s ON a AT 2.5 FROM last");
            var (first, last) = (editor.Get<SegmentPin>("r"), editor.Get<SegmentPin>("s"));
            Assert.That((first.Position, last.Position), Is.EqualTo((new Vector2(3, 0), new Vector2(7.5f, 0))));

            editor.Run("MOVE q TO (0, 20) DEFINE line b FROM r, s");
            Assert.That((first.Position, last.Position), Is.EqualTo((new Vector2(0, 3), new Vector2(0, 17.5f))));
            Assert.That(editor.GetLine("b").Length, Is.EqualTo(14.5f));
        }

        [Test]
        public void ALineCanGoOverSeveralPoints()
        {
            var editor = CreateEditor(Line, "DEFINE point r ON a AT 4 DEFINE line b FROM p, (0, 5), r, p");
            var legs = editor.Find("b").Cast<Segment>().ToArray();
            var corner = editor.GetNode("p1");
            var (p, r) = (editor.GetNode("p"), (INode)editor.Get<SegmentPin>("r"));

            Assert.That(corner.Position, Is.EqualTo(new Vector2(0, 5)));
            Assert.That(
                legs.Select(leg => (leg.From, leg.To)), Is.EqualTo(new[] { (p, corner), (corner, r), (r, (INode)p) }));
            Assert.That(editor.Names, Is.EqualTo(new[] { "p", "q", "a", "r", "b", "l1", "l2", "l3", "p1" }));
            Assert.That(legs, Is.EqualTo(new[] { "l1", "l2", "l3" }.Select(editor.GetLine)));

            // All of it is edited by one name, and each part by its own.
            editor.Run("MOVE b, a BY (1, 1)");
            Assert.That((p.Position, corner.Position), Is.EqualTo((new Vector2(1, 1), new Vector2(1, 6))));
            editor.Run("DROP l2");
            Assert.That(editor.Find("b"), Is.EqualTo(new[] { legs[0], legs[2] }));
            editor.Run("DROP b");
            Assert.That(editor.Names, Is.EqualTo(new[] { "p", "q", "a", "r", "p1" }));
        }

        [Test]
        public void APlaceGetsAPointOfItsOwn()
        {
            var editor = CreateEditor("DEFINE line a FROM (0, 0), (4, 0) DEFINE line b FROM (0, 0), (0, 3)");
            Assert.That(editor.Names, Is.EqualTo(new[] { "a", "p1", "p2", "b", "p3", "p4" }));

            // Only a name makes two lines share a point.
            editor.Run("MOVE a.from TO (1, 1)");
            Assert.That((editor.GetLine("a").From.Position, editor.GetLine("b").Length), Is.EqualTo((Vector2.One, 3f)));
        }

        [Test]
        public void EqualPartsStayEqual()
        {
            var editor = CreateEditor(Line, "DEFINE points g ON a INTO 5 DEFINE points middle ON a INTO 2");
            var pins = editor.Find("g").Cast<SegmentPin>().ToArray();
            Assert.That(pins.Select(pin => pin.Position.X), Is.EqualTo(new[] { 2f, 4f, 6f, 8f }).Within(1e-5f));
            Assert.That(pins, Is.EqualTo(new[] { "p1", "p2", "p3", "p4" }.Select(editor.Get<SegmentPin>)));
            // A single one needs no other name.
            Assert.That(editor.Get<SegmentPin>("middle").Position, Is.EqualTo(new Vector2(5, 0)));
            Assert.That(editor.Names, Does.Not.Contain("p5"));

            editor.Run("MOVE q TO (20, 0) DROP p3 DEFINE line up FROM p1, (4, 4)");
            Assert.That(pins.Select(pin => pin.Position.X), Is.EqualTo(new[] { 4f, 8f, 12f, 16f }).Within(1e-5f));
            Assert.That(editor.Find("g"), Is.EqualTo(new[] { pins[0], pins[1], pins[3] }));
        }

        [Test]
        public void ASpaceMakesThingsOfItsOwnAndCanRefuse()
        {
            var space = new RoadSpace();
            var editor = new GdlEditor<Vector2>(space);
            editor.Run(Line + "DEFINE point far AS (99, 0) DEFINE point r ON a AT 4");
            Assert.That(editor.GetLine("a"), Is.TypeOf<Road>());

            // What it has made in spite of its refusal is cleaned up.
            var error = editor.Fail("DEFINE point x AS (1, 1) ^DEFINE line b FROM p, far");
            Assert.That(error.InnerException, Is.Null);
            Assert.That((space.Made.Count, space.Made[1].IsDisposed), Is.EqualTo((2, true)));
            Assert.That(editor.GetNode("far").IsIsolated);

            editor.Run("SPLIT a AT r INTO a, b");
            Assert.That(editor.GetLine("b"), Is.TypeOf<Road>());
        }

        // Names --------------------
        [Test]
        public void ANameWithoutAKindOnlyNames()
        {
            var editor = CreateEditor(Line, "DEFINE line c FROM p, q WITH cubic((1, 1), (2, 2))");
            var isTold = false;
            editor.Added += _ => isTold = true;
            editor.Run("DEFINE x AS p DEFINE point AS q DEFINE b AS p, a, p, q, x DEFINE start AS a.from "
                + "DEFINE h AS c.handles[1] DEFINE all AS b, h");

            var (p, a, q) = (editor.GetNode("p"), editor.GetLine("a"), editor.GetNode("q"));
            Assert.That((editor.GetNode("x"), editor.GetNode("point"), editor.GetNode("start")), Is.EqualTo((p, q, p)));
            Assert.That(editor.Find("b"), Is.EqualTo(new object[] { p, a, q }));
            var handle = editor.GetLine("c").ShaperEntry.Handles[1];
            Assert.That(editor.Find("h"), Is.EqualTo(new[] { handle }));
            Assert.That(editor.Find("all"), Is.EqualTo(new object[] { p, a, q, handle }));
            Assert.That(editor.Find("nobody"), Is.Empty);
            Assert.That(isTold, Is.False);
        }

        [Test]
        public void ANameMeansWhatItWasGivenToLast()
        {
            var editor = CreateEditor(Line);
            var old = editor.GetNode("p");
            editor.Run("DEFINE point p AS (5, 5) MOVE p BY (1, 0) DEFINE line a FROM p, a.to DEFINE q AS a");

            Assert.That((editor.GetNode("p").Position, old.Position), Is.EqualTo((new Vector2(6, 5), Vector2.Zero)));
            Assert.That(editor.GetLine("a").From, Is.SameAs(editor.GetNode("p")));
            Assert.That(editor.GetLine("q"), Is.SameAs(editor.GetLine("a")));
            Assert.That(old.Segments.Single(), Is.Not.SameAs(editor.GetLine("a")));
        }

        // The log can still speak of a thing that was made here when its name has moved on.
        [Test]
        public void WhatLosesItsOnlyNameGetsAnotherOne()
        {
            var editor = CreateEditor(Line, "DEFINE point p AS (5, 5)", "DEFINE x AS q DEFINE point q AS (6, 6)",
                "DEFINE a AS p, q", "DEFINE point r ON l1 AT 4 SPLIT l1 AT r INTO b, b");
            Assert.That(editor.Sentences.Skip(3), Is.EqualTo(new[]
            {
                "DEFINE p1 AS p", "DEFINE point p AS (5, 5)", "DEFINE x AS q", "DEFINE point q AS (6, 6)",
                "DEFINE l1 AS a", "DEFINE a AS p, q", "DEFINE point r ON l1 AT 4", "SPLIT l1 AT r INTO b, b",
            }));
            Assert.That(editor.GetLine("l1").From, Is.SameAs(editor.GetNode("p1")));
            Assert.That(editor.GetLine("b").To, Is.SameAs(editor.GetNode("x")));
            Assert.That(CreateEditor(editor.Sentences.ToArray()).Describe(), Is.EqualTo(editor.Describe()));

            Assert.That(editor.Undo() && editor.Undo(), Is.True);
            Assert.That(editor.Names, Is.EqualTo(new[] { "p", "q", "a", "p1", "x" }));
        }

        // Several things are called by their names, so that one of them can be chosen.
        [Test]
        public void AMistakeNamesTheThingsOfABundle()
        {
            var editor = CreateEditor("DEFINE line b FROM (0, 0), (1, 0), (2, 0) DEFINE points g ON l1 INTO 9");
            Assert.That(editor.Fail("DEFINE point x ON ^b AT 1").Message, Does.EndWith("b is l1 and l2, not a line."));
            editor.Run("DEFINE c AS l2, p1, l1");
            Assert.That(editor.Fail("SPLIT ^c AT p4").Message, Does.EndWith("c is l2, p1 and l1, not a line."));
            Assert.That(editor.Fail("SPLIT ^g AT p4").Message, Does.EndWith("g is 8 things, not a line."));
        }

        // Things of a bundle that are gone are left out.
        [Test]
        public void ABundleIsWhatIsLeftOfIt()
        {
            var editor = CreateEditor(Line, "DEFINE point r AS (5, 5) DEFINE b AS a, r, p");
            editor.Run("DROP p MOVE b BY (1, 1)");
            Assert.That(editor.Find("b"), Is.EqualTo(new[] { editor.GetNode("r") }));
            Assert.That(editor.GetNode("r").Position, Is.EqualTo(new Vector2(6, 6)));
            Assert.That(editor.Names, Is.EqualTo(new[] { "q", "r", "b" }));

            // Someone else can end it as well.
            editor.GetNode("r").Dispose();
            Assert.That(editor.Names, Is.EqualTo(new[] { "q" }));
            editor.Fail("MOVE ^b BY (1, 1)");
        }

        // The selection --------------------
        [Test]
        public void WhatIsSelectedIsWrittenByItsName()
        {
            var editor = CreateEditor(Line);
            var other = new Node(new Vector2(7, 7));
            using var line = new Segment(other, new Node(new Vector2(8, 7)));
            var selected = new object[] { editor.GetNode("p"), null, editor.GetNode("p"), other, line };
            editor.Selection = () => selected;
            editor.Run("MOVE selected BY (0, 1)");
            Assert.That((other.Position, line.To.Position), Is.EqualTo((new Vector2(7, 8), new Vector2(8, 8))));
            Assert.That(editor.Sentences.Skip(3), Is.EqualTo(new[]
            {
                "DEFINE p1 AS selected  -- (7, 7)", "DEFINE l1 AS selected  -- (7, 7) to (8, 7)",
                "MOVE p, p1, l1 BY (0, 1)",
            }));

            // They have their names from now on.
            selected = new object[] { other };
            editor.Run("DEFINE s AS selected SINGLE DROP selected");
            Assert.That(editor.Sentences.Skip(6), Is.EqualTo(new[] { "DEFINE s AS p1", "SINGLE DROP p1" }));
            Assert.That((line.IsDisposed, line.From), Is.EqualTo((false, (INode)null)));

            selected = new object[] { other };
            editor.Fail("DROP ^selected");
            selected = new object[] { "a word" };
            editor.Fail("DROP ^selected");
            editor.Selection = () => null;
            editor.Fail("DROP ^selected");
        }

        [Test]
        public void AHandleCanBeSelected()
        {
            var editor = CreateEditor(Line, "DEFINE line c FROM p, q WITH quadratic((4, 6))");
            var handle = editor.GetLine("c").ShaperEntry.Handles[0];
            editor.Selection = () => new object[] { handle };
            editor.Run("MOVE selected TO (5, 5)");

            Assert.That(handle.Position, Is.EqualTo(new Vector2(5, 5)));
            Assert.That(
                editor.Sentences.Skip(4),
                Is.EqualTo(new[] { "DEFINE h1 AS selected  -- (4, 6)", "MOVE h1 TO (5, 5)" }));
        }

        // Moving --------------------
        [Test]
        public void EverythingMovesOnce()
        {
            var editor = CreateEditor(Line,
                "DEFINE line c FROM p, q WITH cubic((1, 1), (2, 2)) DEFINE point r AS (5, 5)");
            editor.Run("MOVE p, a, a, c, c.handles[0], c.from, r BY (1, 2)");

            var handles = editor.GetLine("c").ShaperEntry.Handles;
            var (first, second) = (handles[0], handles[1]);
            Assert.That(
                new[] { editor.GetNode("p").Position, editor.GetNode("q").Position, editor.GetNode("r").Position },
                Is.EqualTo(new[] { new Vector2(1, 2), new Vector2(11, 2), new Vector2(6, 7) }));
            Assert.That((first.Position, second.Position), Is.EqualTo((new Vector2(2, 3), new Vector2(3, 4))));

            editor.Run("MOVE c.handles[1] TO (0, 9)");
            Assert.That((first.Position, second.Position), Is.EqualTo((new Vector2(2, 3), new Vector2(0, 9))));
        }

        // r is on a, b goes on from r, and s is on b.
        [Test]
        public void AnAttachedPointIsCarriedByItsLine()
        {
            var editor = CreateEditor(Line,
                "DEFINE point r ON a AT 4 DEFINE point t AS (4, 8) DEFINE line b FROM r, t DEFINE point s ON b AT 6");
            var s = editor.Get<SegmentPin>("s");
            editor.Run("MOVE a, b, s, r BY (1, 1)");
            Assert.That((s.Position, s.Location), Is.EqualTo((new Vector2(5, 7), new Location(6))));
            Assert.That(editor.GetNode("t").Position, Is.EqualTo(new Vector2(5, 9)));

            // Both ends are enough for a straight line.
            editor.Run("MOVE p, q, t, s BY (1, 0)");
            Assert.That(s.Position, Is.EqualTo(new Vector2(6, 7)));

            editor.Fail("MOVE ^s, a BY (1, 1)");
            editor.Fail("MOVE ^b BY (1, 1)");
            editor.Fail("MOVE ^p, r BY (1, 1)");

            // A curve needs its handles as well.
            editor.Run("DEFINE line c FROM p, q WITH quadratic((4, 6)) DEFINE point u ON c AT 1");
            editor.Fail("MOVE ^p, q, u BY (1, 1)");
            var before = editor.Get<SegmentPin>("u").Position;
            editor.Run("MOVE p, q, u, c.handles[0] BY (1, 1)");
            CheckNear(editor.Get<SegmentPin>("u").Position, before + Vector2.One);
        }

        [Test]
        public void ALineThatFollowsOthersStays()
        {
            var editor = CreateEditor(Line, "DEFINE point r ON a AT 2 DEFINE point s ON a AT 8");
            using var clip = new BlackThunder.GeoSystem.RouteSystem.Planar.Clip(
                editor.Get<SegmentPin>("r"), editor.Get<SegmentPin>("s"));
            editor.Selection = () => new object[] { clip };

            editor.Fail("MOVE ^selected BY (1, 1)");
            editor.Fail("DEFINE x AS selected DEFINE point m ON x AT 1 SPLIT ^x AT m");
            using var offset = new Segment(new Node(), new Node());
            var entry = new OffsetShaper(editor.GetLine("a")).CreateEntry();
            (entry.Values[OffsetShaper.From], entry.Values[OffsetShaper.To]) = (1f, 9f);
            (entry.Values[OffsetShaper.FromSide], entry.Values[OffsetShaper.ToSide]) = (2f, 2f);
            offset.ShaperEntry = entry;
            editor.Selection = () => new object[] { offset };
            editor.Fail("MOVE ^selected BY (1, 1)");
            editor.Fail("DEFINE o AS selected DEFINE point m ON o AT 1 MOVE ^o.from, o.to, m BY (1, 1)");
            Assert.That(offset.Length, Is.EqualTo(8f).Within(1e-4f));

            // It can carry a point and be dropped like any other line.
            editor.Selection = () => new object[] { clip };
            editor.Run("DEFINE x AS selected DEFINE point m ON x AT 1 DROP x");
            Assert.That((clip.IsDisposed, clip.From, editor.Find("m").Count), Is.EqualTo((false, (object)null, 0)));
        }

        // Dropping --------------------
        // a and c start at p, r is on a, b goes from r to t, and s is on b.
        private const string Tree = Line
            + "DEFINE point r ON a AT 4 DEFINE point t AS (4, 8) DEFINE line b FROM r, t DEFINE point s ON b AT 6 "
            + "DEFINE line c FROM p, t";

        [TestCase("DROP p", "q, t")]
        [TestCase("DROP a", "p, q, t, c")]
        [TestCase("DROP r", "p, q, a, t, c")]
        [TestCase("DROP c, b", "p, q, a, r, t")]
        [TestCase("DROP t, p", "q")]
        [TestCase("SINGLE DROP p", "q, a, r, t, b, s, c")]
        [TestCase("SINGLE DROP a", "p, q, r, t, b, s, c")]
        [TestCase("SINGLE DROP a, r", "p, q, t, b, s, c")]
        [TestCase("SINGLE DROP b", "p, q, a, r, t, s, c")]
        public void DroppingTakesWhatCannotStayAlone(string text, string rest)
        {
            var editor = CreateEditor(Tree);
            var (added, removed) = (new List<object>(), new List<object>());
            var before = editor.Names.ToDictionary(name => name, name => editor.Find(name).Single());
            editor.Added += added.Add;
            editor.Removed += removed.Add;
            editor.Run(text);

            Assert.That(string.Join(", ", editor.Names), Is.EqualTo(rest));
            var after = editor.Names.Select(name => editor.Find(name).Single()).ToArray();
            Assert.That(removed, Is.EquivalentTo(before.Values.Except(after)));
            Assert.That(added, Is.EquivalentTo(after.Except(before.Values)));
            // They can still come back.
            Assert.That(removed.Cast<ILifecycleSubject>().Any(each => each.IsDisposed), Is.False);
            CheckConnections(editor);
        }

        [Test]
        public void ALineKeepsAnOpenEnd()
        {
            var editor = CreateEditor(Tree, "SINGLE DROP p");
            var line = editor.GetLine("a");
            Assert.That((line.From, line.To, line.Length), Is.EqualTo(((INode)null, editor.GetNode("q"), 0f)));
            Assert.That(editor.Get<SegmentPin>("r").IsValid, Is.False);

            // It moves with what it has.
            editor.Run("MOVE a BY (1, 1)");
            Assert.That(editor.GetNode("q").Position, Is.EqualTo(new Vector2(11, 1)));
        }

        // Without its line, a point is an ordinary one. It keeps its name and its lines.
        [Test]
        public void AnAttachedPointGetsFree()
        {
            var editor = CreateEditor(Tree);
            var (b, attached) = (editor.GetLine("b"), editor.Get<SegmentPin>("r"));
            editor.Run("DEFINE both AS r, t SINGLE DROP a");
            var free = editor.GetNode("r");

            Assert.That((free.Position, b.From, attached.IsIsolated), Is.EqualTo((new Vector2(4, 0), free, true)));
            Assert.That(editor.Find("both"), Is.EqualTo(new[] { free, editor.GetNode("t") }));
            editor.Run("MOVE r TO (4, 1)");
            Assert.That(b.Length, Is.EqualTo(7f));
        }

        // Attached points that others made --------------------
        [Test]
        public void OthersAreFoundWhenTheEditorIsToldOfThem()
        {
            var editor = CreateEditor(Line);
            var pin = new SegmentPin(editor.GetLine("a"), new Location(8));
            var hold = new BlackThunder.GeoSystem.RouteSystem.Planar.Hold();
            hold.MoveTo(editor.GetLine("a"), new Location(9));
            editor.Others = () => new object[] { pin, hold, null };
            editor.Run("DEFINE point r ON a AT 5 SPLIT a AT r INTO a, b");

            Assert.That((pin.AnchorSegment, pin.Location), Is.EqualTo((editor.GetLine("b"), new Location(3))));
            Assert.That((pin.Position, hold.Position), Is.EqualTo((new Vector2(8, 0), new Vector2(9, 0))));
            editor.Run("DROP b");
            editor.Dispose();
            Assert.That((pin.IsDisposed, hold.IsDisposed), Is.EqualTo((true, true)));
        }

        [Test]
        public void TheEditorTellsWhichPointsAreAttached()
        {
            var editor = CreateEditor(Tree);
            Assert.That(editor.FindAttached(editor.GetLine("a")), Is.EqualTo(new[] { editor.Get<SegmentPin>("r") }));
            Assert.That(editor.FindAttached(editor.GetLine("c")), Is.Empty);
            using var pin = new SegmentPin(editor.GetLine("c"), new Location(1));
            editor.Others = () => new[] { pin };
            Assert.That(editor.FindAttached(editor.GetLine("c")), Is.EqualTo(new[] { pin }));

            var (line, attached) = (editor.GetLine("a"), editor.Get<SegmentPin>("r"));
            editor.Run("DROP r");
            Assert.That((attached.AnchorSegment, editor.FindAttached(line).Count), Is.EqualTo((line, 0)));
            Assert.Throws<ArgumentNullException>(() => editor.FindAttached(null));
        }

        // Ways --------------------
        // The lines go to and fro between p, q, r and s.
        [TestCase("a", "a")]
        [TestCase("a, b, c", "a -b c")]
        [TestCase("c, b, a", "-c b -a")]
        [TestCase("b, a", "b -a")]
        [TestCase("a, d", "a -d")]
        [TestCase("d, a", "d -a")]
        [TestCase("a, d, a", "a -d")]
        [TestCase("a, c", "")]
        [TestCase("a, p", "")]
        [TestCase("p", "")]
        [TestCase("a, b, e", "")]
        public void LinesThatFollowEachOtherAreAWay(string bundle, string expected)
        {
            var editor = CreateEditor(
                "DEFINE point p AS (0, 0) DEFINE point q AS (4, 0) DEFINE point r AS (4, 4) DEFINE point s AS (0, 4) "
                + "DEFINE line a FROM p, q DEFINE line b FROM r, q DEFINE line c FROM r, s "
                + "DEFINE line d FROM p, q WITH quadratic((2, -3)) DEFINE line e FROM p, s",
                $"DEFINE x AS {bundle}");
            var way = editor.FindWay("x");

            Assert.That(
                string.Join(" ", way.Select(view => (view.IsForward ? "" : "-")
                    + editor.Names.First(name => editor.Find(name).SequenceEqual(new[] { view.Source })))),
                Is.EqualTo(expected));
        }

        [Test]
        public void AWayNeedsItsPoints()
        {
            var editor = CreateEditor("DEFINE line b FROM (0, 0), (1, 0), (2, 0)");
            Assert.That(editor.FindWay("b").Count, Is.EqualTo(2));
            editor.Run("SINGLE DROP p2");
            Assert.That((editor.Find("b").Count, editor.FindWay("b").Count), Is.EqualTo((2, 0)));
            Assert.That(editor.FindWay("nobody"), Is.Empty);
            Assert.Throws<ArgumentNullException>(() => editor.FindWay(null));
        }

        // Refusals --------------------
        [Test]
        public void ARefusalOfTheDomainIsAMistakeOfTheText()
        {
            var editor = CreateEditor(Tree);
            editor.GetNode("t").IsLocked = true;
            foreach (var text in new[]
            {
                "^MOVE t TO (1, 1)", "^DROP t", "^DROP p", "^DEFINE line x FROM p, t",
                "MOVE p BY (1, 1) ^MOVE c BY (1, 1)",
            })
                Assert.That(editor.Fail(text).InnerException, Is.InstanceOf<InvalidOperationException>());

            editor.GetNode("t").IsLocked = false;
            const string far = "300000000000000000000000000000000000000";
            Assert.That(
                editor.Fail($"MOVE p TO ({far}, 0) ^MOVE p BY ({far}, 0)").InnerException,
                Is.InstanceOf<ArgumentException>());
        }

        // Every other exception is not about the text, but the text is taken back all the same.
        [Test]
        public void AnExceptionOfAListenerPassesThrough()
        {
            var editor = CreateEditor(Tree);
            var picture = new Picture(editor);
            var hub = editor.GetNode("q").EventHub;
            hub.Connect(this).OnUpdated(() => throw new ArithmeticException());
            Assert.Throws<ArithmeticException>(() => editor.Run("MOVE p TO (5, 5) MOVE q TO (6, 6)"));

            picture.CheckSame(new Picture(editor));
            hub.Disconnect(this);
            editor.Run("MOVE q TO (6, 6)");
        }

        // Events --------------------
        [Test]
        public void EverythingIsDoneWhenItIsTold()
        {
            var editor = CreateEditor(Line);
            var told = new List<string>();
            var line = editor.GetLine("a");
            editor.Removed += each => told.Add($"removed {(each == line ? "a" : "?")} {editor.Find("x").Count}");
            editor.Added += each =>
                told.Add($"added {(each == editor.Find("x").Single() ? "x" : "?")} {line.From == null}");
            editor.Changed += () => told.Add($"changed {editor.Sentences.Count}");
            // What is made and dropped again is not worth a word.
            editor.Run("DROP a DEFINE point x AS (1, 1) DEFINE point y AS (2, 2) DROP y");
            Assert.That(told, Is.EqualTo(new[] { "removed a 1", "added x True", "changed 7" }));

            // The editor can be used again, and what was done stays when a listener fails.
            editor.Added += _ => throw new ArithmeticException();
            Action again = null;
            again = () =>
            {
                editor.Changed -= again;
                editor.Run("MOVE x TO (3, 3)");
            };
            editor.Changed += again;
            editor.Run("MOVE x TO (2, 2)");
            Assert.That(editor.GetNode("x").Position, Is.EqualTo(new Vector2(3, 3)));
            Assert.Throws<ArithmeticException>(() => editor.Run("DEFINE point z AS (1, 1)"));
            Assert.That(editor.Find("z").Count, Is.EqualTo(1));
        }

        // Whoever hears of a removed thing can still let go of it. Only then what cannot come back is disposed.
        [TestCase(0)]
        [TestCase(100)]
        public void ThingsEndAfterEverybodyHasHeard(int historyLimit)
        {
            var editor = CreateEditor(Tree);
            editor.HistoryLimit = historyLimit;
            var gone = new object[] { editor.Get<SegmentPin>("r"), editor.GetLine("b"), editor.Get<SegmentPin>("s") };
            var told = new List<object>();
            editor.Removed += each =>
            {
                Assert.That((((ILifecycleSubject)each).IsDisposed, editor.IsEditing), Is.EqualTo((false, false)));
                Assert.That((each as INavSegment)?.IsIsolated, Is.Not.EqualTo(false));
                told.Add(each);
            };
            editor.Changed += () => Assert.That(told.Cast<ILifecycleSubject>().Any(each => each.IsDisposed), Is.False);
            editor.Run("DROP r");
            Assert.That(told, Is.EquivalentTo(gone));
            Assert.That(told.Cast<ILifecycleSubject>().All(each => each.IsDisposed), Is.EqualTo(historyLimit == 0));
            if (historyLimit == 0) return;

            // What an undone text had made is gone as soon as anybody hears of it, and nobody can speak of it.
            told.Clear();
            editor.Run("DEFINE line x FROM p, (9, 9)");
            var made = editor.GetLine("x");
            editor.Selection = () => new[] { made };
            editor.Changed += () => Assert.Throws<GdlException>(() => editor.Run("DROP selected"));
            Assert.That(editor.Undo(), Is.True);
            Assert.That((told.Count, made.IsDisposed), Is.EqualTo((2, true)));
        }

        [Test]
        public void TheEditorCanEndWhenItTells()
        {
            var editor = CreateEditor(Tree);
            var line = editor.GetLine("b");
            editor.Changed += editor.Dispose;
            editor.Run("DROP b");
            Assert.That((editor.IsDisposed, line.IsDisposed), Is.EqualTo((true, true)));

            editor = CreateEditor(Tree);
            editor.Run("DEFINE line x FROM p, (9, 9)");
            line = editor.GetLine("x");
            editor.Changed += editor.Dispose;
            Assert.That(editor.Undo(), Is.True);
            Assert.That((editor.IsDisposed, line.IsDisposed), Is.EqualTo((true, true)));
        }

        [Test]
        public void NothingElseRunsWhileATextRuns()
        {
            var editor = CreateEditor(Line);
            var refused = 0;
            editor.GetNode("p").EventHub.Connect(this).OnUpdated(() =>
            {
                Assert.That(editor.IsEditing, Is.True);
                foreach (var action in new Action[]
                {
                    () => editor.Run("MOVE q TO (1, 1)"), () => editor.Undo(), editor.Dispose,
                    () => editor.HistoryLimit = 0,
                })
                {
                    Assert.Throws<InvalidOperationException>(() => action());
                    refused++;
                }
            });

            editor.Run("MOVE p TO (2, 2)");
            Assert.That(
                (refused, editor.CanUndo, editor.GetNode("q").Position), Is.EqualTo((4, true, new Vector2(10, 0))));
        }

        // The other space --------------------
        [Test]
        public void SentencesWorkInSpaceToo()
        {
            var editor = new GdlEditor<Vector3>(new SolidGdlSpace());
            editor.Run("DEFINE point p AS (0, 0, 0) DEFINE point q AS (0, 3, 4) DEFINE line a FROM p, q "
                + "DEFINE point r ON a AT 2 DEFINE point s ON a AT 1 FROM last DEFINE point t AS (9, 9, 9) "
                + "DEFINE line b FROM r, t");
            var line = (Solid.Segment)editor.Find("a").Single();
            (line.Up, line.Epsilon, line.TraversalOptions) = (Vector3.UnitZ, 0.01f, TraversalOptions.Forward);
            editor.Run("SPLIT a AT r INTO a, c MOVE p BY (1, 0, 0)");

            var back = (Solid.Segment)editor.Find("c").Single();
            var middle = (Solid.Node)editor.Find("r").Single();
            Assert.That((line.To, back.From, back.To), Is.EqualTo((middle, middle, editor.Find("q").Single())));
            Assert.That(
                (back.Up, back.Epsilon, back.TraversalOptions),
                Is.EqualTo((Vector3.UnitZ, 0.01f, TraversalOptions.Forward)));
            Assert.That(Vector3.Distance(middle.Position, new Vector3(0, 1.2f, 1.6f)), Is.LessThan(1e-5f));
            var pin = (SegmentPin<Vector3, Quaternion>)editor.Find("s").Single();
            Assert.That((pin.AnchorSegment, pin.Location), Is.EqualTo((back, new Location(1, isForward: false))));
            Assert.That(editor.Sentences.Last(), Is.EqualTo("MOVE p BY (1, 0, 0)"));

            foreach (var (text, column) in new[]
            {
                ("DEFINE point x AS (1, 2)", 24), ("DEFINE line x FROM p, q WITH quadratic((1, 2, 3))", 30),
            })
                Assert.That(Assert.Throws<GdlException>(() => editor.Run(text)).Column, Is.EqualTo(column));
            Assert.That(editor.Undo() && middle.IsDisposed && back.IsDisposed && line.To == editor.Find("q").Single());
        }
    }
}
