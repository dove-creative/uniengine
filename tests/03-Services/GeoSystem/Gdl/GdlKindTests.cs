using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Sentences;
using NUnit.Framework;
using INode = BlackThunder.GeoSystem.Geometry.Planar.INode;
using SegmentPin = BlackThunder.GeoSystem.RouteSystem.Planar.SegmentPin;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    // A domain with pipes, which have a width, and with a rule about how many of them there can be.
    [TestFixture, Category("Gdl")]
    public class GdlKindTests
    {
        private record Size(float Width);

        private class Pipe : Segment
        {
            public Size Size { get; }
            public Pipe(INode from, INode to, Size size) : base(from, to) => Size = size;
        }

        private class SizeKind : GdlValueKind
        {
            public SizeKind() : base("size") { }
            public override IReadOnlyCollection<string> Keywords { get; } = new[] { "WIDE" };
            public override bool Includes(object thing) => thing is Size;
            public override object Read(SentenceReader reader)
            {
                var width = reader.TakeNumber();
                reader.Take("WIDE");
                return new Size(width);
            }
            public override string Write(object value) => $"{SentenceNumber.Write(((Size)value).Width)} WIDE";
        }

        private class PipeKind : GdlLineKind<Vector2>
        {
            public PipeKind() : base("tube", new SizeKind()) { }
            public override bool TryCreateLine(
                INode<Vector2> from, INode<Vector2> to, object value, out IReadOnlySegment<Vector2> line)
            {
                line = new Pipe((INode)from, (INode)to, (Size)value);
                return true;
            }
            public override bool Includes(IReadOnlySegment<Vector2> line) => line is Pipe;
            public override object GetValue(IReadOnlySegment<Vector2> line) => ((Pipe)line).Size;

            // Which line has come from which one, with their widths.
            public List<(string Way, float From, float To)> Heard { get; } = new();
            public override void Split(IReadOnlySegment<Vector2> front, IReadOnlySegment<Vector2> back) =>
                Hear("split", front, back);
            public override void Replace(IReadOnlySegment<Vector2> line, IReadOnlySegment<Vector2> made)
            {
                Assert.That((made.From, made.To), Is.EqualTo((line.From, line.To)));
                Hear("replaced", line, made);
            }
            private void Hear(string way, IReadOnlySegment<Vector2> from, IReadOnlySegment<Vector2> to) =>
                Heard.Add((way, ((Pipe)from).Size.Width, ((Pipe)to).Size.Width));
        }

        // A valve above or below a pipe.
        private class Valve : SegmentPin
        {
            public float Height { get; }
            public Valve(Pipe pipe, Location location, float height)
            {
                Height = height;
                Connect(pipe, location);
            }
            protected override bool TryFindPosition(out Vector2 position)
            {
                var isThere = base.TryFindPosition(out position);
                position += Vector2.UnitY * Height;
                return isThere;
            }
        }

        private class PipeSpace : PlanarGdlSpace
        {
            public override bool HasSides => true;
            public override bool TryAttachPoint(
                IReadOnlySegment<Vector2> line, Location location, float side, out INode<Vector2> point)
            {
                point = line is Pipe pipe ? new Valve(pipe, location, side) : null;
                return point != null;
            }
            public PipeKind Pipe { get; } = new();
            public override IReadOnlyList<GdlValueKind> ValueKinds => new[] { Pipe.ValueKind };
            public override IReadOnlyList<GdlLineKind<Vector2>> LineKinds => new[] { Pipe };
        }

        private class PipeEditor : GdlEditor<Vector2>
        {
            public int Most { get; set; } = 3;
            public List<string> Heard { get; } = new();
            public object[] Touched { get; private set; }
            public Action Preparing { get; set; }

            public PipeEditor() : base(new PipeSpace())
            {
                Added += thing => Heard.Add(GetName(thing));
                Changed += () => Heard.Add("changed");
            }

            protected override void Prepare() => Preparing?.Invoke();

            protected override string FindFault(IReadOnlyCollection<object> touched)
            {
                Touched = touched.ToArray();
                return Names.Count(name => name.StartsWith("t")) > Most ? "There are too many tubes." : null;
            }

            protected override void Follow() => Heard.Add("followed");
        }


        // Both parts of a line that is split are of its kind, and names begin like the word for the kind.
        [Test]
        public void ALineIsOfAKindOfTheDomain()
        {
            using var editor = new PipeEditor();
            editor.Run("DEFINE size big AS 2.5 WIDE\nDEFINE tube a FROM (0, 0), (10, 0), (10, 10) WITH big\n"
                + "DEFINE line l FROM (0, 5), (5, 5)\nDEFINE point p ON t1 AT 4 SPLIT t1 AT p");

            Assert.That(editor.Find("a").Cast<Pipe>().Select(pipe => pipe.Size.Width),
                Is.EqualTo(new[] { 2.5f, 2.5f, 2.5f }));
            Assert.That(editor.Find("l").Single(), Is.Not.InstanceOf<Pipe>());
            Assert.That(editor.Sentences, Is.EqualTo(new[]
            {
                "DEFINE size big AS 2.5 WIDE",
                "DEFINE tube a FROM (0, 0), (10, 0), (10, 10) WITH big  -- t1, t2, p1, p2, p3",
                "DEFINE line l FROM (0, 5), (5, 5)  -- p4, p5",
                "DEFINE point p ON t1 AT 4", "SPLIT t1 AT p INTO t1, t3",
            }));
            Assert.That(editor.GetName(editor.Find("big")[0]), Is.EqualTo("big"));
            Assert.That(editor.GetName(new object()), Is.Null);
            Assert.That(((PipeSpace)editor.Space).Pipe.Heard, Is.EqualTo(new[] { ("split", 2.5f, 2.5f) }));
        }

        // What lies beside a line is up to the domain, and follows the line like any attached point.
        [Test]
        public void APointLiesBesideALine()
        {
            using var editor = new PipeEditor();
            editor.Run("DEFINE size s AS 1 WIDE\nDEFINE tube a FROM (0, 0), (10, 0) WITH s\n"
                + "DEFINE point v ON a AT 2 FROM last SIDE 1.5\nDEFINE point w ON a AT 3 SIDE -2");
            Assert.That(Find("v", "w"), Is.EqualTo(new[] { new Vector2(8f, 1.5f), new Vector2(3f, -2f) }));
            Assert.That(editor.Sentences.TakeLast(2), Is.EqualTo(new[]
            {
                "DEFINE point v ON a AT 2 FROM last SIDE 1.5", "DEFINE point w ON a AT 3 SIDE -2",
            }));

            // Both keep their sides, on whatever part of the line they are.
            editor.Run("DEFINE point p ON a AT 5 SPLIT a AT p MOVE a BY (0, 1)");
            Assert.That(Find("w"), Is.EqualTo(new[] { new Vector2(3f, -1f) }));
            Assert.That(((ISegmentPin)editor.Find("v").Single()).AnchorSegment, Is.SameAs(editor.Find("t1").Single()));
            Assert.That(editor.Undo() && editor.Undo() && editor.Names.Count == 0, Is.True);

            var error = Assert.Throws<GdlException>(() =>
                editor.Run("DEFINE line l FROM (0, 0), (9, 0) DEFINE point v ON l AT 1 SIDE 1"));
            Assert.That(error.Message, Does.Contain("No point can be attached there"));
            using var plain = new GdlEditor<Vector2>(new PlanarGdlSpace());
            error = Assert.Throws<GdlException>(() =>
                plain.Run("DEFINE line l FROM (0, 0), (9, 0) DEFINE point v ON l AT 1 SIDE 1"));
            Assert.That(error.Message, Does.Contain("no word 'SIDE'"));

            Vector2[] Find(params string[] names) =>
                names.Select(name => ((INode)editor.Find(name).Single()).Position).ToArray();
        }

        // A tool that writes a text of its own does not take a name that something has or had.
        [Test]
        public void NamesAreFreeUntilTheyAreGiven()
        {
            using var editor = new PipeEditor();
            editor.Run("DEFINE line l FROM (0, 0), (9, 0) DEFINE point p4 AS (1, 1) DROP p1");
            Assert.That(editor.FindFreeNames("p", 3), Is.EqualTo(new[] { "p3", "p5", "p6" }));
            Assert.That(editor.FindFreeNames("x", 1), Is.EqualTo(new[] { "x1" }));
            Assert.That(editor.FindFreeNames("p", 1), Is.EqualTo(new[] { "p3" }));
        }

        // The domain hears of a text first, and can refuse all of it.
        [Test]
        public void TheDomainFollowsOrRefuses()
        {
            using var editor = new PipeEditor { Most = 1 };
            editor.Run("DEFINE size s AS 1 WIDE\nDEFINE tube t1 FROM (0, 0), (10, 0) WITH s");
            Assert.That(editor.Heard, Is.EqualTo(new[] { "followed", "p1", "p2", "t1", "changed" }));
            Assert.That(editor.Touched, Is.EquivalentTo(new[] { "p1", "p2", "t1" }.SelectMany(editor.Find)));

            editor.Heard.Clear();
            var error = Assert.Throws<GdlException>(() =>
                editor.Run("MOVE p1 BY (1, 0)\n  DEFINE tube t2 FROM p2, (20, 0) WITH s"));
            Assert.That((error.Line, error.Column, error.Message),
                Is.EqualTo((2, 3, "Line 2, column 3: There are too many tubes.")));
            Assert.That(((Node)editor.Find("p1")[0]).Position, Is.EqualTo(Vector2.Zero));
            Assert.That((editor.Heard.Count, editor.Sentences.Count), Is.EqualTo((0, 2)));

            // An Undo is not asked, but the domain follows.
            editor.Most = -1;
            Assert.That(editor.Undo(), Is.True);
            Assert.That(editor.Heard, Is.EqualTo(new[] { "followed", "changed" }));
        }

        // What no sentence has done is put back before anything else is changed.
        [Test]
        public void TheDomainPreparesForATextAndAnUndo()
        {
            using var editor = new PipeEditor();
            editor.Run("DEFINE point p AS (1, 0)");
            var (point, count) = ((Node)editor.Find("p")[0], 0);
            editor.Preparing = () => (point.Position, count) = (Vector2.UnitX, count + 1);

            point.Position = new Vector2(7f, 7f);
            editor.Run("MOVE p BY (1, 0) MOVE p BY (0, 1)");
            Assert.That((point.Position, count), Is.EqualTo((new Vector2(2f, 1f), 1)));
            point.Position = new Vector2(7f, 7f);
            Assert.That(editor.Undo(), Is.True);
            Assert.That((point.Position, count), Is.EqualTo((Vector2.UnitX, 2)));

            // Nothing is about to change here.
            Assert.Throws<GdlException>(() => editor.Run("MOVE p BY"));
            editor.Run("");
            Assert.That(count, Is.EqualTo(2));

            editor.Preparing = () => throw new ArithmeticException();
            Assert.Throws<ArithmeticException>(() => editor.Run("MOVE p BY (1, 0)"));
            Assert.Throws<ArithmeticException>(() => editor.Undo());
            Assert.That((point.Position, editor.Sentences.Count), Is.EqualTo((Vector2.UnitX, 1)));

            editor.Preparing = null;
            Assert.That(editor.Undo(), Is.True);
            editor.Preparing = () => count++;
            Assert.That((editor.Undo(), count), Is.EqualTo((false, 2)));
        }

        // A line gets another value, and nobody who only knows its names, its points or what is attached to it sees
        // that it is another one.
        [Test]
        public void ALineGetsAnotherValue()
        {
            using var editor = new PipeEditor { Most = 9 };
            editor.Run("DEFINE size s AS 1 WIDE DEFINE size big AS 4 WIDE\n"
                + "DEFINE tube a FROM (0, 0), (10, 0), (10, 10), (0, 10) WITH s\n"
                + "DEFINE point v ON t2 AT 2 FROM last SIDE 1.5 DEFINE point w ON t2 AT 3\n"
                + "DEFINE tube b FROM v, (30, 30) WITH s");
            var (before, points) = (editor.Find("a").ToArray(), new[] { "v", "w" }.Select(Find<INode>).ToArray());
            var places = points.Select(point => point.Position).ToArray();
            var names = editor.Names.ToArray();
            var settings = Find<Pipe>("t2").TraversalOptions;
            var (removed, added) = (new List<object>(), new List<object>());
            editor.Removed += removed.Add;
            editor.Added += added.Add;
            editor.Run("APPLY big TO t2");

            var pipe = Find<Pipe>("t2");
            Assert.That(editor.Find("a"), Is.EqualTo(new[] { before[0], pipe, before[2] }));
            Assert.That((pipe.Size.Width, pipe.TraversalOptions), Is.EqualTo((4f, settings)));
            Assert.That((removed.Single(), added.Single()), Is.EqualTo((before[1], (object)pipe)));
            Assert.That(editor.FindWay("a").Select(view => view.IsForward), Is.EqualTo(new[] { true, true, true }));
            Assert.That(editor.FindAttached(pipe), Is.EquivalentTo(points));
            Assert.That(points.Select(point => point.Position), Is.EqualTo(places));
            Assert.That(((Pipe)before[1]).From, Is.Null);
            Assert.That(editor.Names, Is.EquivalentTo(names));
            Assert.That(editor.Sentences[^1], Is.EqualTo("APPLY big TO t2"));
            Assert.That(((PipeSpace)editor.Space).Pipe.Heard, Is.EqualTo(new[] { ("replaced", 1f, 4f) }));

            // The same line comes back.
            Assert.That(editor.Undo(), Is.True);
            Assert.That(editor.Find("a"), Is.EqualTo(before));
            Assert.That(editor.FindAttached((Pipe)before[1]), Is.EquivalentTo(points));
            Assert.That(points.Select(point => point.Position), Is.EqualTo(places));
            Assert.That(pipe.IsDisposed, Is.True);

            T Find<T>(string name) => (T)editor.Find(name).Single();
        }

        // Several lines at once, one of them twice, and one that was only just made or split.
        [Test]
        public void ManyLinesGetAValue()
        {
            using var editor = new PipeEditor { Most = 9 };
            editor.Run("DEFINE size s AS 1 WIDE DEFINE size big AS 4 WIDE\n"
                + "DEFINE tube a FROM (0, 0), (10, 0), (20, 0) WITH s DEFINE tube b FROM (0, 9), (9, 9) WITH s");
            editor.Selection = () => editor.Find("b");
            editor.Run("APPLY big TO t1, a, selected");
            Assert.That(FindWidths("a", "b"), Is.EqualTo(new[] { 4f, 4f, 4f }));
            Assert.That(editor.Sentences[^1], Is.EqualTo("APPLY big TO t1, a, b"));

            editor.Run("DEFINE point p ON b AT 5 SPLIT b AT p INTO b, c APPLY s TO c APPLY s TO t2 APPLY big TO t2");
            Assert.That(FindWidths("b", "c", "a"), Is.EqualTo(new[] { 4f, 1f, 4f, 4f }));
            var count = editor.Sentences.Count;
            Assert.That(editor.Undo() && editor.Undo(), Is.True);
            Assert.That(FindWidths("a", "b"), Is.EqualTo(new[] { 1f, 1f, 1f }));
            Assert.That(count - editor.Sentences.Count, Is.EqualTo(6));

            float[] FindWidths(params string[] names) =>
                names.SelectMany(editor.Find).Cast<Pipe>().Select(pipe => pipe.Size.Width).ToArray();
        }

        [TestCase("APPLY s TO l", 12, "l has a line, and only a tube is made WITH something")]
        [TestCase("APPLY s TO a, p", 15, "p has a point")]
        [TestCase("APPLY a TO a", 7, "a is a tube, not a size")]
        [TestCase("APPLY s TO b", 12, "Nothing has the name 'b'")]
        [TestCase("APPLY s a", 9, "TO")]
        [TestCase("SINGLE DROP p2 APPLY s TO a", 27, "a has no point at one of its ends")]
        [TestCase("s TO a", 1, "MOVE, SPLIT, APPLY or [SINGLE] DROP")]
        public void AValueCannotBeApplied(string text, int column, string reason)
        {
            using var editor = new PipeEditor();
            editor.Run("DEFINE size s AS 1 WIDE DEFINE tube a FROM (0, 0), (10, 0) WITH s\n"
                + "DEFINE line l FROM (0, 5), (5, 5) DEFINE point p AS (0, 9)");
            var (line, names) = (editor.Find("a").Single(), editor.Names.ToArray());
            var error = Assert.Throws<GdlException>(() => editor.Run(text));

            Assert.That(error.Message, Does.Contain(reason));
            Assert.That(error.Column, Is.EqualTo(column));
            Assert.That(editor.Find("a").Single(), Is.SameAs(line));
            Assert.That(editor.Names, Is.EquivalentTo(names));
        }

        // Without a kind of line there are only curves to apply, and without curves the word is free.
        [Test]
        public void APlainSpaceHasNoValues()
        {
            using var plain = new GdlEditor<Vector2>(new PlanarGdlSpace());
            plain.Run("DEFINE line a FROM (0, 0), (10, 0)");
            var error = Assert.Throws<GdlException>(() => plain.Run("APPLY s TO a"));
            Assert.That((error.Message, error.Column), Is.EqualTo((
                "Line 1, column 7: There is no curve 's', but quadratic and cubic.", 7)));
            using var solid = new GdlEditor<Vector3>(new SolidGdlSpace());
            error = Assert.Throws<GdlException>(() => solid.Run("APPLY quadratic((0, 0, 0)) TO a"));
            Assert.That(error.Message, Does.Contain("no word 'APPLY'"));
        }

        // Curves --------------------
        // A line of a kind is curved like any other one, and stays so when it gets another value or is split.
        [Test]
        public void ALineOfAKindIsCurved()
        {
            using var editor = new PipeEditor { Most = 9 };
            editor.Run("DEFINE size s AS 1 WIDE DEFINE size big AS 4 WIDE\n"
                + "DEFINE tube a FROM (0, 0), (10, 0) WITH s, cubic((0, 5), (10, 5))\n"
                + "DEFINE h AS a.handles[1] DEFINE b AS a, h DEFINE point v ON a AT 4 SIDE 1");
            Assert.That(editor.Sentences[2], Is.EqualTo(
                "DEFINE tube a FROM (0, 0), (10, 0) WITH s, cubic((0, 5), (10, 5))  -- p1, p2"));
            var (pipe, valve) = ((Pipe)editor.Find("a").Single(), (Valve)editor.Find("v").Single());
            var (places, handle, at) = (GetPlaces(pipe), editor.Find("h").Single(), valve.Position);
            Assert.That(places.Count, Is.GreaterThan(9));

            editor.Run("APPLY big TO a");
            var made = (Pipe)editor.Find("a").Single();
            Assert.That((made == pipe, made.Size.Width, GetPlaces(made)), Is.EqualTo((false, 4f, places)));
            Assert.That(editor.Find("h").Single(), Is.SameAs(made.ShaperEntry.Handles[1]).And.Not.SameAs(handle));
            Assert.That(editor.Find("b"), Is.EqualTo(new[] { made, editor.Find("h").Single() }));
            Assert.That((valve.AnchorSegment, valve.Position), Is.EqualTo(((object)made, at)));
            editor.Run("MOVE h BY (0, 3)");
            Assert.That(GetPlaces(made), Is.Not.EqualTo(places));

            editor.Run("SPLIT a AT v INTO a, c");
            var parts = new[] { "a", "c" }.Select(name => (Pipe)editor.Find(name).Single()).ToArray();
            Assert.That(parts.Select(part => (part.Size.Width, part.ShaperEntry.Handles.Count)),
                Is.EqualTo(new[] { (4f, 2), (4f, 2) }));

            for (int i = 0; i < 3; i++) Assert.That(editor.Undo(), Is.True);
            Assert.That((editor.Find("a").Single(), GetPlaces(pipe)), Is.EqualTo(((object)pipe, places)));
            Assert.That(editor.Find("h").Single(), Is.SameAs(handle));
            Assert.That((valve.AnchorSegment, valve.Position), Is.EqualTo(((object)pipe, at)));
        }

        // The line stays the same one, whether it was straight or another curve before.
        [TestCase("DEFINE line a FROM (0, 0), (10, 0)")]
        [TestCase("DEFINE tube a FROM (0, 0), (10, 0) WITH s")]
        [TestCase("DEFINE tube a FROM (0, 0), (10, 0) WITH s, cubic((0, 5), (10, 5))")]
        public void ALineIsBent(string text)
        {
            using var editor = new PipeEditor();
            editor.Run("DEFINE size s AS 1 WIDE " + text);
            var line = (Segment)editor.Find("a").Single();
            var (places, entry) = (GetPlaces(line), line.ShaperEntry);
            // There can be a value with the same name.
            editor.Run("DEFINE size quadratic AS 2 WIDE APPLY quadratic((5, 8)) TO a");

            Assert.That(editor.Sentences[^1], Is.EqualTo("APPLY quadratic((5, 8)) TO a"));
            Assert.That(editor.Find("a").Single(), Is.SameAs(line));
            using var other = new GdlEditor<Vector2>(new PlanarGdlSpace());
            other.Run("DEFINE line a FROM (0, 0), (10, 0) WITH quadratic((5, 8))");
            Assert.That(GetPlaces(line), Is.EqualTo(GetPlaces((Segment)other.Find("a").Single())));
            Assert.That(editor.Undo(), Is.True);
            Assert.That((line.ShaperEntry, GetPlaces(line)), Is.EqualTo((entry, places)));
        }

        [TestCase("APPLY quadratic((5, 8), (1, 1)) TO a", 7, "'quadratic' needs 1 places, not 2")]
        [TestCase("APPLY quadratic((5, 8)) TO a, b", 29, "not with ','")]
        [TestCase("APPLY quadratic((5, 8)) TO two", 28, "two is t1 and t2, not a line")]
        [TestCase("APPLY quadratic((5, 8)) TO p", 28, "p is a point, not a line")]
        [TestCase("APPLY round((5, 8)) TO a", 7, "There is no curve 'round'")]
        [TestCase("DEFINE tube c FROM (0, 0), (9, 0) WITH s, big", 43, "There is no curve 'big'")]
        [TestCase("DEFINE tube c FROM (0, 0), (9, 0), (9, 9) WITH s, quadratic((5, 8))", 20, "A curve only goes")]
        public void ACurveThatCannotBeIsRefused(string text, int column, string reason)
        {
            using var editor = new PipeEditor();
            editor.Run("DEFINE size s AS 1 WIDE DEFINE size big AS 1 WIDE DEFINE tube a FROM (0, 0), (10, 0) WITH s\n"
                + "DEFINE tube two FROM (0, 9), (9, 9), (9, 19) WITH s DEFINE point p AS (0, 40)");
            var (names, places) = (editor.Names.ToArray(), GetPlaces((Segment)editor.Find("a").Single()));
            var error = Assert.Throws<GdlException>(() => editor.Run(text));

            Assert.That((error.Message, error.Column), Is.EqualTo((error.Message, column)));
            Assert.That(error.Message, Does.Contain(reason));
            Assert.That(editor.Names, Is.EquivalentTo(names));
            Assert.That(GetPlaces((Segment)editor.Find("a").Single()), Is.EqualTo(places));
        }

        // What follows another line has its shape from there.
        [Test]
        public void OnlyALineOfItsOwnIsBent()
        {
            using var editor = new PipeEditor();
            using var source = new Segment(new Node(Vector2.Zero), new Node(new Vector2(20f, 0f)));
            using var shaper = new OffsetShaper(source);
            var entry = shaper.CreateEntry();
            foreach (var (key, value) in new[]
            {
                (OffsetShaper.From, 0f), (OffsetShaper.To, 20f), (OffsetShaper.FromSide, 3f), (OffsetShaper.ToSide, 3f),
            }) entry.Values[key] = value;
            using var beside = new Segment(new Node(), new Node(), entry);
            editor.Selection = () => new object[] { beside };
            var error = Assert.Throws<GdlException>(() => editor.Run("APPLY quadratic((5, 8)) TO selected"));
            Assert.That(error.Message, Does.Contain("follows other lines and cannot be curved"));
            Assert.That(beside.ShaperEntry, Is.SameAs(entry));
        }

        // The Creator draws curves of the space as long as it has one, of a kind or not.
        [TestCase(true), TestCase(false)]
        public void AClickDrawsACurve(bool hasKind)
        {
            var place = Vector2.Zero;
            using var editor = new PipeEditor();
            using var creator = new LinearGeometricNetworkCreator<Vector2>(() => new Detection<Vector2>(place), editor);
            if (hasKind) creator.LineKind = (((PipeSpace)editor.Space).Pipe, new Size(3f));
            creator.Curve = ("quadratic", new[] { new Vector2(5f, 5f) });
            creator.Begin();
            foreach (var x in new[] { 0f, 10f, 20f })
            {
                place = new Vector2(x, 0f);
                Assert.That(creator.TryConfirm(out _), Is.True);
                if (x == 10f) creator.Curve = null;
            }

            var (kind, with) = hasKind ? ("tube t", " WITH s1") : ("line l", "");
            Assert.That(editor.Sentences.Where(sentence => sentence.Contains("FROM")), Is.EqualTo(new[]
            {
                $"DEFINE {kind}1 FROM p1, p2{(hasKind ? " WITH s1, " : " WITH ")}quadratic((5, 5))",
                $"DEFINE {kind}2 FROM p2, p3{with}",
            }));
        }

        private static IReadOnlyList<Vector2> GetPlaces(Segment line) =>
            line.Hinges.Select(hinge => hinge.Position).ToArray();

        // What a click is made with gets a name and a sentence of its own, but only once.
        [Test]
        public void AClickDrawsAKind()
        {
            var place = Vector2.Zero;
            using var editor = new PipeEditor();
            using var creator = new LinearGeometricNetworkCreator<Vector2>(() => new Detection<Vector2>(place), editor);
            creator.LineKind = (((PipeSpace)editor.Space).Pipe, new Size(3f));
            creator.Begin();
            foreach (var x in new[] { 0f, 10f, 20f })
            {
                place = new Vector2(x, 0f);
                Assert.That(creator.TryConfirm(out _), Is.True);
            }

            Assert.That(editor.Sentences.Where(sentence => !sentence.Contains("point")), Is.EqualTo(new[]
            {
                "DEFINE size s1 AS 3 WIDE", "DEFINE tube t1 FROM p1, p2 WITH s1", "DEFINE tube t2 FROM p2, p3 WITH s1",
            }));
            Assert.That(editor.Undo() && editor.Undo(), Is.True);
            Assert.That(editor.Find("s1"), Is.Empty);
        }
    }
}
