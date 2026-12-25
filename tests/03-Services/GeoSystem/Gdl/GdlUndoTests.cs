using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.GdlFixture;
using INode = BlackThunder.GeoSystem.Geometry.Planar.INode;
using Node = BlackThunder.GeoSystem.Geometry.Planar.Node;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;
using SegmentPin = BlackThunder.GeoSystem.RouteSystem.Planar.SegmentPin;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("Gdl")]
    public class GdlUndoTests
    {
        // Lines, a curve, and points that are attached to them, some of them to a line that starts at another one.
        private const string Network =
            "DEFINE point p AS (0, 0) DEFINE point q AS (10, 0) DEFINE point t AS (4, 8) DEFINE line a FROM p, q "
            + "DEFINE point r ON a AT 4 DEFINE point s ON a AT 3 FROM last DEFINE line b FROM r, t "
            + "DEFINE point u ON b AT 6 DEFINE line c FROM p, t WITH cubic((-3, 2), (-3, 6)) DEFINE point v ON c AT 5 "
            + "DEFINE line d FROM u, v DEFINE line e FROM t, p DEFINE h AS c.handles[1] DEFINE all AS p, r, b, h";


        // Texts --------------------
        [TestCase("DEFINE point x AS (1, 1)")]
        [TestCase("DEFINE point x ON b AT 1")]
        [TestCase("DEFINE line x FROM t, p WITH quadratic((9, 9))")]
        [TestCase("DEFINE point p AS (1, 1) DEFINE line a FROM p, q")]
        [TestCase("DEFINE x AS p DEFINE h AS q DEFINE all AS x, h")]
        [TestCase("DEFINE line x FROM p, (3, 3), q, (9, 9)")]
        [TestCase("DEFINE points x ON a INTO 6 SPLIT a AT s DROP p2")]
        [TestCase("DEFINE line x FROM p, (3, 3), q DEFINE points y ON l1 INTO 4 SPLIT l1 AT p3 MOVE x BY (1, 1)")]
        [TestCase("MOVE p TO (1, 1)")]
        [TestCase("MOVE h TO (1, 1)")]
        [TestCase("MOVE a, c, b BY (1, 1) MOVE a BY (-3, 2)")]
        [TestCase("SPLIT a AT r")]
        [TestCase("SPLIT a AT s INTO x, y")]
        [TestCase("SPLIT a AT r INTO a, x SPLIT x AT s INTO x, y MOVE s TO (8, 3)")]
        [TestCase("SPLIT b AT u INTO b, x")]
        [TestCase("SPLIT c AT v INTO c, x MOVE h TO (1, 1)")]
        [TestCase("DEFINE point x ON c AT 1 SPLIT c AT x INTO c, y SPLIT y AT v")]
        [TestCase("DROP p")]
        [TestCase("DROP a")]
        [TestCase("DROP all.from")]
        [TestCase("DROP t, q")]
        [TestCase("SINGLE DROP p")]
        [TestCase("SINGLE DROP a")]
        [TestCase("SINGLE DROP b, c")]
        [TestCase("SINGLE DROP u SINGLE DROP d")]
        [TestCase("DROP a DEFINE line a FROM p, q SPLIT c AT v MOVE v TO (0, 0) SINGLE DROP p DROP q")]
        public void AnUndoneTextNeverWas(string text)
        {
            var editor = CreateEditor(Network);
            if (text.Contains("all.from")) editor.Run("DEFINE all AS a");
            var before = new Picture(editor);
            editor.Run(text);
            var after = editor.Describe();
            CheckConnections(editor);

            for (int i = 0; i < 3; i++)
            {
                Assert.That(editor.CanUndo && editor.Undo(), Is.True);
                before.CheckSame(new Picture(editor));
                CheckConnections(editor);
                editor.Run(text);
                Assert.That(editor.Describe(), Is.EqualTo(after));
            }
        }

        [Test]
        public void EveryTextCanBeUndoneOneAfterAnother()
        {
            var editor = CreateEditor();
            var texts = new[]
            {
                Network, "SPLIT a AT r INTO a, x", "MOVE all BY (1, 1)", "SPLIT c AT v", "DROP r", "DEFINE x AS q",
                "SINGLE DROP p", "DEFINE point p AS (0, 0) DEFINE line a FROM p, x", "DROP t",
            };
            var pictures = new Stack<Picture>();
            foreach (var text in texts)
            {
                pictures.Push(new Picture(editor));
                editor.Run(text);
            }

            while (pictures.Count > 0)
            {
                Assert.That(editor.Undo(), Is.True);
                pictures.Pop().CheckSame(new Picture(editor));
                CheckConnections(editor);
            }

            Assert.That((editor.Undo(), editor.CanUndo, editor.Names.Count), Is.EqualTo((false, false, 0)));
        }

        [Test]
        public void TheSameThingsComeBack()
        {
            var editor = CreateEditor(Network);
            var (line, attached) = (editor.GetLine("a"), editor.Get<SegmentPin>("r"));
            editor.Run("DROP a");
            Assert.That((line.IsDisposed, attached.IsDisposed, attached.IsValid), Is.EqualTo((false, false, false)));

            var told = new List<(string, object)>();
            editor.Added += each => told.Add(("added", each));
            editor.Removed += each => told.Add(("removed", each));
            editor.Changed += () => told.Add(("changed", editor.Sentences.Count));
            editor.Undo();
            Assert.That((attached.IsValid, attached.Position), Is.EqualTo((true, new Vector2(4, 0))));
            Assert.That(
                told.Select(each => each.Item1),
                Is.EqualTo(Enumerable.Repeat("added", told.Count - 1).Append("changed")));
            Assert.That(told.Select(each => each.Item2), Does.Contain(line).And.Contain(attached));

            // What a text had made ends for good.
            told.Clear();
            editor.Run("SPLIT a AT r INTO a, x");
            var (point, back) = (editor.GetNode("r"), editor.GetLine("x"));
            told.Clear();
            editor.Undo();
            Assert.That((point.IsDisposed, back.IsDisposed), Is.EqualTo((true, true)));
            Assert.That(told.Take(3), Is.EquivalentTo(new (string, object)[]
            {
                ("removed", point), ("removed", back), ("added", attached),
            }));
        }

        // Changes of others --------------------
        // The last text can only be undone when what it changed is still there and connected in the same way.
        [Test]
        public void NothingIsUndoneThatOthersHaveChanged()
        {
            Check("DEFINE point x AS (1, 1)", editor => editor.GetNode("x").Dispose());
            Check("DEFINE line x FROM p, t", editor => editor.GetLine("x").Dispose());
            Check("DEFINE point x AS (1, 1)", editor => _ = new Segment(editor.GetNode("x"), editor.GetNode("q")));
            Check("SPLIT a AT r INTO a, x", editor => editor.GetLine("a").DisconnectNode(editor.GetLine("a").To));
            Check("SPLIT a AT r INTO a, x", editor =>
                editor.Get<SegmentPin>("s").Connect(editor.GetLine("e"), new Location(1)));
            Check("MOVE p TO (1, 1)", editor => editor.GetNode("p").Dispose());

            // It would end with the line that goes.
            Check("DEFINE line x FROM p, t", editor =>
            {
                var pin = new SegmentPin(editor.GetLine("x"), new Location(1));
                editor.Others = () => new[] { pin };
            });

            // Something that was dropped can be reached as well by those who know it.
            var line = (Segment)null;
            Check("DROP a", editor => line.Dispose(), editor => line = editor.GetLine("a"));
            Check("DROP a", editor => line.ConnectNode(GeoSystem.Navigation.ConnectionSide.From, new Node()),
                editor => line = editor.GetLine("a"));

            static void Check(string text, Action<GdlEditor<Vector2>> change, Action<GdlEditor<Vector2>> prepare = null)
            {
                var editor = CreateEditor(Network);
                prepare?.Invoke(editor);
                editor.Run(text);
                Assert.That(editor.CanUndo, Is.True, text);
                change(editor);
                var picture = new Picture(editor);
                editor.Changed += Assert.Fail;

                Assert.That((editor.CanUndo, editor.Undo()), Is.EqualTo((false, false)), text);
                picture.CheckSame(new Picture(editor));
            }
        }

        [Test]
        public void ALockOnlyHoldsAsLongAsItIsThere()
        {
            var editor = CreateEditor(Network);
            var picture = new Picture(editor);
            editor.Run("MOVE p TO (1, 1)");
            editor.GetNode("p").IsLocked = true;
            Assert.That(editor.Undo(), Is.False);
            editor.GetNode("p").IsLocked = false;
            Assert.That(editor.Undo(), Is.True);
            picture.CheckSame(new Picture(editor));
        }

        // Only what the text itself has changed goes back.
        [Test]
        public void ChangesThatDoNotMatterStay()
        {
            var editor = CreateEditor(Network);
            var (p, q) = (editor.GetNode("p"), editor.GetNode("q"));
            editor.Run("DROP a");
            p.Position = new Vector2(2, 2);
            using var other = new Segment(p, q);
            Assert.That(editor.Undo(), Is.True);
            Assert.That((p.Position, editor.GetLine("a").From), Is.EqualTo((new Vector2(2, 2), p)));
            Assert.That((other.From, other.To), Is.EqualTo((p, q)));
            // The one that came later is still behind the others.
            Assert.That(p.Segments.Last(), Is.SameAs(other));

            editor.Run("MOVE p TO (5, 5)");
            p.Position = new Vector2(6, 6);
            q.Position = new Vector2(7, 7);
            Assert.That(editor.Undo(), Is.True);
            Assert.That((p.Position, q.Position), Is.EqualTo((new Vector2(2, 2), new Vector2(7, 7))));
        }

        // Memory --------------------
        [Test]
        public void WhatCannotComeBackEnds()
        {
            var editor = CreateEditor(Network);
            Assert.That(editor.HistoryLimit, Is.EqualTo(100));
            editor.HistoryLimit = 2;
            var (d, u, e) = (editor.GetLine("d"), editor.Get<SegmentPin>("u"), editor.GetLine("e"));
            editor.Run("DROP d");
            editor.Run("DROP u");
            Assert.That((d.IsDisposed, u.IsDisposed), Is.EqualTo((false, false)));
            editor.Run("DROP e");
            Assert.That((d.IsDisposed, u.IsDisposed), Is.EqualTo((true, false)));
            Assert.That((editor.Undo(), editor.Undo(), editor.Undo()), Is.EqualTo((true, true, false)));
            Assert.That((u.IsValid, e.From), Is.EqualTo((true, editor.GetNode("t"))));
            // The network is not empty yet, so the sentences that made it are still there.
            Assert.That(editor.Sentences.Last(), Is.EqualTo("DROP d"));

            editor.Run("DROP u");
            editor.HistoryLimit = 0;
            Assert.That((u.IsDisposed, editor.CanUndo), Is.EqualTo((true, false)));
            editor.Run("DROP e");
            Assert.That((e.IsDisposed, editor.Undo()), Is.EqualTo((true, false)));
            Assert.Throws<ArgumentOutOfRangeException>(() => editor.HistoryLimit = -1);
        }

        [Test]
        public void OnlyWhatWasDroppedEndsWithTheEditor()
        {
            var editor = CreateEditor(Network);
            var (a, q, pin) = (editor.GetLine("a"), editor.GetNode("q"), editor.Get<SegmentPin>("v"));
            editor.Run("DROP a");
            editor.Dispose();
            editor.Dispose();

            Assert.That((a.IsDisposed, q.IsDisposed, pin.IsValid), Is.EqualTo((true, false, true)));
            Assert.That(
                (editor.IsDisposed, editor.CanUndo, editor.Sentences.Last()), Is.EqualTo((true, false, "DROP a")));
            Assert.Throws<ObjectDisposedException>(() => editor.Run("DROP q"));
            Assert.Throws<ObjectDisposedException>(() => editor.Undo());
            Assert.Throws<ObjectDisposedException>(() => editor.HistoryLimit = 1);
        }

        // When a listener fails, everything else is still taken back.
        [Test]
        public void AFailingListenerDoesNotStopTheWayBack()
        {
            var editor = CreateEditor(Network);
            var picture = new Picture(editor);
            var hub = editor.GetNode("q").EventHub;
            editor.Run("MOVE q TO (5, 5) MOVE p TO (6, 6) DROP t");
            hub.Connect(this).OnUpdated(() => throw new ArithmeticException());
            var changes = 0;
            editor.Changed += () => changes++;

            var error = Assert.Throws<AggregateException>(() => editor.Undo());
            Assert.That(error.InnerExceptions, Is.All.TypeOf<ArithmeticException>());
            Assert.That(changes, Is.EqualTo(1));
            picture.CheckSame(new Picture(editor));
            CheckConnections(editor);
        }
    }
}
