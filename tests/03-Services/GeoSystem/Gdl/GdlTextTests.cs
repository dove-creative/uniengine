using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.GdlFixture;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("Gdl")]
    public class GdlTextTests
    {
        // Two points with a line, a point on it and a curve, which the sentences behind them speak of.
        private const string Names =
            "DEFINE point p AS (0, 0) DEFINE point q AS (10, 0) DEFINE line a FROM p, q\n"
            + "DEFINE point r ON a AT 4 DEFINE line c FROM p, r WITH quadratic((2, 3)) DEFINE b AS p, q\n";


        // Sentences --------------------
        [TestCase("")]
        [TestCase("-- only a comment")]
        public void AnEmptyTextIsNoText(string text)
        {
            var editor = CreateEditor();
            editor.Changed += Assert.Fail;
            editor.Run(text);
            Assert.That((editor.CanUndo, editor.Sentences.Count), Is.EqualTo((false, 0)));
        }

        // A sentence that was run is written like this, however it was given.
        [TestCase("DEFINE point x AS (1, -2.5)")]
        [TestCase("DEFINE point x ON a AT 3")]
        [TestCase("DEFINE point x ON a AT 2.5 FROM last")]
        [TestCase("DEFINE point x ON c AT 0")]
        [TestCase("DEFINE line x FROM q, p")]
        [TestCase("DEFINE line x FROM p, r")]
        [TestCase("DEFINE line x FROM b")]
        [TestCase("DEFINE line x FROM c.to, a.to")]
        [TestCase("DEFINE line x FROM p, q, r, p")]
        [TestCase("DEFINE line x FROM b, r")]
        [TestCase("DEFINE line x FROM p, (1, 2), q, (-3, 0.5)")]
        [TestCase("DEFINE line x FROM (1, 2), (3, 4) WITH quadratic((5, 6))")]
        [TestCase("DEFINE points x ON a INTO 7")]
        [TestCase("DEFINE points x ON c INTO 2")]
        [TestCase("DEFINE line x FROM p, q WITH quadratic((1, 2))")]
        [TestCase("DEFINE line x FROM p, q WITH cubic((1, 2), (3, -4))")]
        [TestCase("DEFINE x AS p")]
        [TestCase("DEFINE x AS p, a, c.handles[0]")]
        [TestCase("DEFINE x AS a.from, c.to")]
        [TestCase("MOVE p TO (1, 2)")]
        [TestCase("MOVE c.handles[0] TO (1, 2)")]
        [TestCase("MOVE a, c BY (1, 2)")]
        [TestCase("SPLIT a AT r INTO a, x")]
        [TestCase("SPLIT a AT c.to INTO x, y")]
        [TestCase("DROP p, c")]
        [TestCase("SINGLE DROP a.from")]
        // Words that only mean something at their places can be names, too.
        [TestCase("DEFINE point AS p")]
        [TestCase("DEFINE point point AS (0, 0)")]
        [TestCase("DEFINE line line FROM p, q")]
        [TestCase("DEFINE points points ON a INTO 3")]
        [TestCase("DEFINE points AS p, q")]
        // The names that come by themselves keep out of the way of the given one.
        [TestCase("DEFINE line p1 FROM (1, 2), (3, 4)")]
        [TestCase("DEFINE line l1 FROM p, q, r")]
        [TestCase("DEFINE points p2 ON a INTO 4")]
        [TestCase("DEFINE from AS a.from")]
        [TestCase("DEFINE last AS p, q")]
        [TestCase("DEFINE point 점_1 AS (0, 0)")]
        public void SentencesAreWrittenAsTheyAreRead(string text)
        {
            Check(CreateEditor(Names, text));
            Check(CreateEditor(Names, text.Replace(" ", "\r\n -- a comment\r\n ")));

            void Check(GdlEditor<Vector2> editor) =>
                Assert.That(editor.Sentences.Skip(6).Single().Split("  -- ")[0], Is.EqualTo(text));
        }

        // Names that come by themselves would be unknown otherwise.
        [TestCase("DEFINE line x FROM p, q, r", "l1, l2")]
        [TestCase("DEFINE line x FROM p, (1, 2), (3, 4)", "l1, l2, p1, p2")]
        [TestCase("DEFINE line x FROM (1, 2), q", "p1")]
        [TestCase("DEFINE line l2 FROM (1, 2), p, q, (3, 4)", "l1, l3, l4, p1, p2")]
        [TestCase("DEFINE points x ON a INTO 2", null)]
        [TestCase("DEFINE points x ON a INTO 9", "p1, p2, p3, p4, p5, p6, p7, p8")]
        [TestCase("DEFINE points x ON a INTO 10", "p1, p2, p3, p4, p5, p6, p7, ..., p9")]
        [TestCase("SPLIT a AT r", null)]
        public void NewNamesAreWrittenBehindTheSentence(string text, string names)
        {
            var editor = CreateEditor(Names, text);
            Assert.That(editor.Sentences.Last().Split("  -- ").ElementAtOrDefault(1), Is.EqualTo(names));
            Assert.That(CreateEditor(string.Join("\n", editor.Sentences)).Describe(), Is.EqualTo(editor.Describe()));
        }

        // With what the document says about it.
        [Test]
        public void TheExampleOfTheDocument()
        {
            var editor = CreateEditor(@"
                DEFINE point p0 AS (0, 0)
                DEFINE point p1 AS (10, 0)
                DEFINE line  a  FROM p0, p1

                DEFINE point gate ON a AT 4        -- stays 4 from the start of a
                DEFINE point top  AS (4, 6)
                DEFINE line  b    FROM gate, top
            ");
            var b = editor.GetLine("b");
            editor.Run("MOVE p1 TO (10, 5)                 -- gate and b follow");
            Assert.That(b.From.Position.Length(), Is.EqualTo(4f).Within(1e-5f));
            Assert.That(b.From.Position.X, Is.EqualTo(2f * b.From.Position.Y).Within(1e-5f));

            editor.Run("SPLIT a AT gate INTO a, c          -- gate is an ordinary point between two lines now");
            var gate = editor.GetNode("gate");
            Assert.That((editor.GetLine("a").To, editor.GetLine("c").From, b.From), Is.EqualTo((gate, gate, gate)));
        }

        [Test]
        public void ANumberIsWrittenWithAllItsDigits()
        {
            var random = new Random(0);
            var numbers = new[]
            {
                0f, -0f, 1f, 0.1f, -0.1f, 1e-5f, 1.5e-7f, 123456789f, 1e10f, 16777216f, 3.4028235e38f, 1e-45f,
                1.17549435e-38f, MathF.PI, -MathF.E,
            }.Concat(Enumerable.Range(0, 20000).Select(_ => BitConverter.Int32BitsToSingle(random.Next() * 2)))
                .Where(number => !float.IsNaN(number) && !float.IsInfinity(number));

            foreach (var number in numbers)
            {
                var text = new PlanarGdlSpace().Write(new Vector2(number, 0f));
                Assert.That(text, Does.Not.Contain("E"));
                var written = text.Substring(1, text.IndexOf(',') - 1);
                Assert.That(float.Parse(written, CultureInfo.InvariantCulture), Is.EqualTo(number), written);
            }

            var editor = CreateEditor($"DEFINE point p AS {new PlanarGdlSpace().Write(new Vector2(1e-20f, -1e20f))}");
            Assert.That(editor.GetNode("p").Position, Is.EqualTo(new Vector2(1e-20f, -1e20f)));
        }

        // Mistakes --------------------
        // The form
        [TestCase("^define point x AS (0, 0)")]
        [TestCase("^p")]
        [TestCase("^SHAPE p")]
        [TestCase("DEFINE ^circle x AS (0, 0)")]
        [TestCase("DEFINE ^selected AS p")]
        [TestCase("DEFINE point ^selected AS (0, 0)")]
        [TestCase("DEFINE point ^X AS (0, 0)")]
        [TestCase("DEFINE ^x AS (0, 0)")]
        [TestCase("DEFINE ^point AS (0, 0)")]
        [TestCase("DEFINE ^x ON a AT 3")]
        [TestCase("DEFINE ^x FROM p, q")]
        [TestCase("DEFINE ^line FROM p, q")]
        [TestCase("DEFINE x ^TO p")]
        [TestCase("DEFINE x AS ^3")]
        [TestCase("DEFINE point x ^(0, 0)")]
        [TestCase("DEFINE point x AS ^p")]
        [TestCase("DEFINE point x AS (0^)")]
        [TestCase("DEFINE point x AS (0, 0^, 0)")]
        [TestCase("DEFINE point x AS (0 ^0)")]
        [TestCase("DEFINE point x AS (0, ^y)")]
        [TestCase("DEFINE point x AS (0, 0^")]
        [TestCase("DEFINE point x ON ^(0, 0) AT 3")]
        [TestCase("DEFINE point x ON a ^3")]
        [TestCase("DEFINE point x ON a AT ^-1")]
        [TestCase("DEFINE point x ON a AT ^last")]
        [TestCase("DEFINE point x ON a AT 1 FROM ^first")]
        [TestCase("DEFINE line x ^AS p, q")]
        [TestCase("DEFINE line x ^p, q")]
        [TestCase("DEFINE line x FROM p, ^")]
        [TestCase("DEFINE line x FROM p, (1^)")]
        [TestCase("DEFINE points x ^AS p, q")]
        [TestCase("DEFINE points x ON a ^AT 3")]
        [TestCase("DEFINE points x ON a INTO ^1")]
        [TestCase("DEFINE points x ON a INTO ^2.5")]
        [TestCase("DEFINE points x ON a INTO ^-3")]
        [TestCase("DEFINE points x^")]
        [TestCase("DEFINE ^points AS (0, 0)")]
        [TestCase("DEFINE line x FROM p, q WITH ^round((1, 1))")]
        [TestCase("DEFINE line x FROM p, q WITH ^quadratic((1, 1), (2, 2))")]
        [TestCase("DEFINE line x FROM p, q WITH ^cubic((1, 1))")]
        [TestCase("DEFINE line x FROM p, q WITH quadratic(^1, 1)")]
        [TestCase("DEFINE x AS a.^middle")]
        [TestCase("DEFINE x AS c.handles^")]
        [TestCase("DEFINE x AS c.handles[^p]")]
        [TestCase("DEFINE x AS c.handles[^-1]")]
        [TestCase("MOVE ^TO (1, 1)")]
        [TestCase("MOVE p ^(1, 1)")]
        [TestCase("MOVE p TO ^q")]
        [TestCase("SPLIT a ^r")]
        [TestCase("SPLIT a^, c AT r")]
        [TestCase("SPLIT a AT r INTO x^")]
        [TestCase("SPLIT a AT r INTO a^.from, x")]
        [TestCase("SINGLE ^SPLIT a AT r")]
        [TestCase("DROP ^")]
        [TestCase("DROP p ^q")]
        // What the names mean
        [TestCase("DEFINE x AS ^y")]
        [TestCase("DEFINE x AS p, ^y, q")]
        [TestCase("DEFINE x AS ^selected")]
        [TestCase("DEFINE x AS ^p.from")]
        [TestCase("DEFINE x AS ^b.from")]
        [TestCase("DEFINE x AS ^a.handles[0]")]
        [TestCase("DEFINE x AS ^c.handles[1]")]
        [TestCase("DEFINE point x ON ^p AT 3")]
        [TestCase("DEFINE point x ON ^b AT 3")]
        [TestCase("^DEFINE point x ON a AT 99")]
        [TestCase("DEFINE points x ON ^p INTO 3")]
        [TestCase("DEFINE points x ON ^b INTO 3")]
        [TestCase("DEFINE line x FROM ^p")]
        [TestCase("DEFINE line x FROM ^(0, 0)")]
        [TestCase("DEFINE line x FROM p, ^p")]
        [TestCase("DEFINE line x FROM p, (1, 1), q, ^q")]
        [TestCase("DEFINE line x FROM ^b, r WITH quadratic((1, 1))")]
        [TestCase("DEFINE line x FROM p, ^a")]
        [TestCase("MOVE ^a TO (1, 1)")]
        [TestCase("MOVE ^b TO (1, 1)")]
        [TestCase("MOVE ^r TO (1, 1)")]
        [TestCase("MOVE ^r BY (1, 1)")]
        [TestCase("MOVE ^c BY (1, 1)")]
        [TestCase("SPLIT ^p AT r")]
        [TestCase("SPLIT a AT ^p")]
        [TestCase("SPLIT a AT ^a")]
        [TestCase("SPLIT c AT ^r")]
        [TestCase("DROP ^c.handles[0]")]
        [TestCase("SINGLE DROP ^p, c.handles[0]")]
        // What is not there any more
        [TestCase("DROP p DROP ^p")]
        [TestCase("DROP p DEFINE x AS ^a")]
        [TestCase("DROP p DEFINE x AS ^r")]
        [TestCase("SINGLE DROP p DEFINE x AS ^a.from")]
        [TestCase("SINGLE DROP p DEFINE point x ON ^a AT 1")]
        [TestCase("SINGLE DROP p DEFINE points x ON ^a INTO 3")]
        [TestCase("DEFINE h AS c.handles[0] DROP c MOVE ^h TO (0, 0)")]
        // The name has moved on
        [TestCase("DEFINE a AS p SPLIT ^a AT r")]
        [TestCase("SPLIT a AT r SPLIT a AT ^r")]
        public void AMistakeChangesNothing(string text)
        {
            var editor = CreateEditor(Names);
            var isTold = false;
            editor.Added += _ => isTold = true;
            editor.Removed += _ => isTold = true;
            editor.Changed += () => isTold = true;

            // Everything in front of the mistake is taken back, too.
            const string more = "DEFINE point y9 AS (5, 5) MOVE q TO (9, 9)\n";
            editor.Fail(text);
            editor.Fail(more + text);
            Assert.That(isTold, Is.False);
            editor.Run("MOVE p TO (1, 1)");
            Assert.That(isTold, Is.True);
        }

        [Test]
        public void ATextIsNeeded()
        {
            Assert.Throws<ArgumentNullException>(() => CreateEditor().Run(null));
            Assert.Throws<ArgumentNullException>(() => CreateEditor().Find(null));
            Assert.Throws<ArgumentNullException>(() => _ = new GdlEditor<Vector2>(null));
        }
    }
}
