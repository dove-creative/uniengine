using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Sentences;
using NUnit.Framework;
using INode = BlackThunder.GeoSystem.Geometry.Planar.INode;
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
        }

        private class PipeSpace : PlanarGdlSpace
        {
            public PipeKind Pipe { get; } = new();
            public override IReadOnlyList<GdlValueKind> ValueKinds => new[] { Pipe.ValueKind };
            public override IReadOnlyList<GdlLineKind<Vector2>> LineKinds => new[] { Pipe };
        }

        private class PipeEditor : GdlEditor<Vector2>
        {
            public int Most { get; set; } = 3;
            public List<string> Heard { get; } = new();
            public object[] Touched { get; private set; }

            public PipeEditor() : base(new PipeSpace())
            {
                Added += thing => Heard.Add(GetName(thing));
                Changed += () => Heard.Add("changed");
            }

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
