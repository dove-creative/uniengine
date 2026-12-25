using System;
using BlackThunder.LineCraft;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class SdlParserTests
    {
        // What most sentences need, in four lines.
        private const string Names =
            "DEFINE h AS baselines['a'] DEFINE v AS baselines['b']\n"
            + "DEFINE s AS square(1) DEFINE d AS 'deco' DEFINE w AS blueprints['w']\n"
            + "SHAPE s m FROM h, v   SHAPE s n FROM h   SHAPE s box FROM h, v, baselines['c']\n"
            + "DIVIDE m FROM h.points x, v.points y   DIVIDE box FROM baselines['c'].points depth\n";


        // Sentences --------------------
        [TestCase("")]
        [TestCase("-- only a comment")]
        [TestCase("DEFINE s AS [(0, 0), (1, 0), (1, 1), (2, 1), (2, 2), (0, 2)] SHAPE s FROM baseline")]
        [TestCase("DEFINE s AS [(0, 0), (1, 0), (1, 1), (0, 0)] SHAPE s AS m FROM baselines['a']")]
        [TestCase("DEFINE s AS square(0.5)\r\nSHAPE s\r\n    m -- a comment 'with' anything\r\nFROM baseline\r\n")]
        [TestCase("DEFINE path AS 'a -- b.fbx'")]
        [TestCase("DEFINE a AS baseline DEFINE s AS [(-.5, 0), (0.5, -0)] SHAPE s FROM a")]
        // Words that only mean something at their places can be names, too.
        [TestCase("DEFINE square AS square(1) DEFINE stop AS 'a' SHAPE square last FROM baseline "
            + "PLACE stop AT (0, 0) FROM last.points index WHERE index IS stop AND index.index != last")]
        [TestCase("DEFINE 단면 AS square(1) SHAPE 단면 기둥_1 FROM baseline DIVIDE 기둥_1 FROM baseline.points")]
        public void TextsWithoutMistakes(string text) => Assert.That(new SdlRule(text).Text, Is.EqualTo(text));

        [TestCase("DIVIDE m FROM h.points")]
        [TestCase("DIVIDE m FROM x WHERE x.index % 2 = 1 AND x IS NOT stop")]
        [TestCase("DIVIDE m FROM y, x DROP x.index BETWEEN 1 AND 2 AND y.index BETWEEN first AND last AND x.index > 1")]
        [TestCase("DIVIDE m FROM h.points a WHERE a.index >= 1 DROP y.index BETWEEN 0 AND 1")]
        [TestCase("DIVIDE n FROM x WHERE x.index < last")]
        [TestCase("DIVIDE n FROM h.points AS z PLACE d AT (1, -2.5) FROM n.points p WHERE p.index <= 3 "
            + "PLACE d AT (0, 0) FROM p")]
        [TestCase("FILL w FROM m FILL w FROM m EACH FILL w FROM m WHOLE")]
        [TestCase("FILL w AT x.index BETWEEN 0 AND 1 AND y.index BETWEEN 1 AND last FROM m DEFINE e AS square(2)")]
        [TestCase("DIVIDE box FROM x, y, depth DROP depth.index = last AND x.index != 2 AND y.index BETWEEN 0 AND 1")]
        [TestCase("FILL w FROM box FILL w AT depth.index = first FROM box FILL w AT x.index = 0 FROM box EACH")]
        [TestCase("FILL w AT y.index = last AND x.index BETWEEN 0 AND 1 AND depth.index BETWEEN 0 AND 1 FROM box WHOLE")]
        // A range can also be written with comparisons, and WHERE can have one.
        [TestCase("DIVIDE m FROM x WHERE x.index BETWEEN 0 AND 1 AND 1 <= x.index < last")]
        [TestCase("DIVIDE m FROM y, x DROP first < x.index <= 2 AND y.index = 1 FILL w AT 0 <= y.index <= last FROM m")]
        [TestCase("DIVIDE m FROM x WHERE 2 <= x.index AND first < x.index")]
        [TestCase("DIVIDE m FROM y, x DROP 1 < x.index AND y.index = 1 FILL w AT 0 <= y.index FROM m")]
        // A name moves on to what it is given to, also when that is of another kind.
        [TestCase("DEFINE d AS square(1) SHAPE d FROM h")]
        [TestCase("SHAPE s m FROM h DIVIDE m FROM h.points x PLACE d AT (0, 0) FROM m.points")]
        [TestCase("SHAPE s s FROM h, v FILL w FROM s")]
        public void SentencesWithoutMistakes(string text) => Assert.DoesNotThrow(() => new SdlRule(Names + text));

        // Mistakes --------------------
        // All of them are in line 5, behind the names.
        [TestCase(1, "shape s FROM h")]
        [TestCase(1, "m")]
        [TestCase(1, "SHAP s FROM h")]
        [TestCase(9, "SHAPE s FORM h")]
        // A word in lower case is a name.
        [TestCase(14, "SHAPE s from h")]
        [TestCase(7, "SHAPE d FROM h")]
        [TestCase(7, "SHAPE q FROM h")]
        [TestCase(24, "SHAPE s s FROM h SHAPE s FROM h")]
        [TestCase(32, "SHAPE s m FROM h DIVIDE m FROM y")]
        [TestCase(9, "SHAPE s baseline FROM h")]
        [TestCase(14, "SHAPE s FROM s")]
        [TestCase(17, "SHAPE s FROM h, h")]
        [TestCase(20, "SHAPE s FROM h, v, h")]
        [TestCase(34, "SHAPE s FROM h, v, baselines['c'], baselines['d']")]
        [TestCase(29, "DEFINE d AS square(1) PLACE d AT (0, 0) FROM n.points")]
        [TestCase(10, "DEFINE q square(1)")]
        [TestCase(8, "DEFINE AS square(1)")]
        [TestCase(20, "DEFINE q AS square(0)")]
        [TestCase(20, "DEFINE q AS square(-1)")]
        [TestCase(20, "DEFINE q AS square('1')")]
        [TestCase(13, "DEFINE q AS 1")]
        [TestCase(13, "DEFINE q AS 'deco")]
        [TestCase(13, "DEFINE q AS ' '")]
        [TestCase(23, "DEFINE q AS baselines[h]")]
        [TestCase(13, "DEFINE q AS [(0, 0)]")]
        [TestCase(13, "DEFINE q AS [(0, 0), (0, 0)]")]
        [TestCase(13, "DEFINE q AS [(0, 0), (1, 0), (0, 0)]")]
        [TestCase(13, "DEFINE q AS [(0, 0), (1, 1), (1, 0), (0, 1), (0, 0)]")]
        [TestCase(21, "DEFINE q AS [(0, 0) (1, 0)]")]
        [TestCase(17, "DEFINE q AS [(0 0)]")]
        [TestCase(8, "DIVIDE s FROM h.points")]
        [TestCase(16, "DIVIDE m FROM h")]
        [TestCase(17, "DIVIDE m FROM h.point")]
        [TestCase(15, "DIVIDE m FROM baselines['c'].points")]
        [TestCase(15, "DIVIDE n FROM y")]
        [TestCase(15, "DIVIDE m FROM n.points")]
        [TestCase(18, "DIVIDE m FROM x, x")]
        [TestCase(17, "DIVIDE m FROM x z")]
        [TestCase(23, "DIVIDE m FROM x WHERE y IS stop")]
        [TestCase(28, "DIVIDE m FROM x WHERE x IS corner")]
        [TestCase(25, "DIVIDE m FROM x WHERE x.length = 1")]
        [TestCase(31, "DIVIDE m FROM x WHERE x.index == 1")]
        [TestCase(35, "DIVIDE m FROM x WHERE x.index % 2 == 1")]
        [TestCase(33, "DIVIDE m FROM x WHERE x.index = -1")]
        [TestCase(33, "DIVIDE m FROM x WHERE x.index = 1.5")]
        [TestCase(33, "DIVIDE m FROM x WHERE x.index % 0 = 1")]
        [TestCase(35, "DIVIDE m FROM x WHERE x.index % 2 BETWEEN 0 AND 1")]
        [TestCase(20, "DIVIDE m FROM x, y WHERE x IS stop")]
        [TestCase(18, "DIVIDE n FROM x, y")]
        [TestCase(17, "DIVIDE n FROM x DROP x.index BETWEEN 0 AND 1")]
        [TestCase(20, "DIVIDE m FROM x, y DROP x.index = 1 AND y.index = 1")]
        [TestCase(43, "DIVIDE m FROM x, y DROP x.index BETWEEN 0 OR 1")]
        // A range runs from the smaller number, and only over the number of a point.
        [TestCase(25, "DIVIDE m FROM x WHERE 2 > x.index > 0")]
        [TestCase(35, "DIVIDE m FROM x WHERE 0 < x.index = 2")]
        [TestCase(35, "DIVIDE m FROM x WHERE 0 < x.index % 2 < 1")]
        [TestCase(35, "DIVIDE m FROM x WHERE 0 < x.index > 2")]
        [TestCase(27, "DIVIDE m FROM x WHERE 0 < y.index < 2")]
        [TestCase(23, "DIVIDE m FROM x WHERE 0.5 < x.index < 2")]
        [TestCase(7, "PLACE s AT (0, 0) FROM n.points")]
        [TestCase(24, "PLACE d AT (0, 0) FROM h.points")]
        [TestCase(24, "PLACE d AT (0, 0) FROM m.points")]
        [TestCase(39, "PLACE d AT (0, 0) FROM n.points WHERE x IS stop")]
        [TestCase(6, "FILL d FROM m")]
        [TestCase(13, "FILL w FROM n")]
        [TestCase(11, "FILL w AT x.index = 1 FROM m")]
        [TestCase(14, "FILL w FROM m, n")]
        [TestCase(30, "DIVIDE box FROM x, y, depth, x")]
        [TestCase(29, "DIVIDE box FROM x, y, depth WHERE x IS stop")]
        [TestCase(19, "DIVIDE box FROM x DROP depth.index = first")]
        [TestCase(24, "PLACE d AT (0, 0) FROM box.points")]
        // A fill is on one face of a box, which lies at one end of one line.
        [TestCase(11, "FILL w AT depth.index = first FROM m")]
        [TestCase(11, "FILL w AT x.index = 1 FROM box")]
        [TestCase(11, "FILL w AT x IS stop FROM box")]
        [TestCase(11, "FILL w AT depth.index != first FROM box")]
        [TestCase(34, "FILL w AT depth.index = last AND x.index = first FROM box")]
        [TestCase(11, "FILL w AT depth.index BETWEEN 0 AND 1 AND depth.index = first FROM box")]
        [TestCase(9, "SHAPE s $ FROM h")]
        [TestCase(34, "FILL w AT x.index BETWEEN 0 AND 1")]
        public void MistakesAreFound(int column, string text)
        {
            var exception = Assert.Throws<SdlException>(() => new SdlRule(Names + text));

            Assert.That(exception.Line, Is.EqualTo(5));
            Assert.That(exception.Column, Is.EqualTo(column), exception.Message);
            Assert.That(exception.Message, Does.StartWith($"Line 5, column {column}: "));
        }

        [Test]
        public void LinesAreCountedInEveryFormat()
        {
            foreach (var end in new[] { "\n", "\r\n" })
            {
                var text = string.Join(end, "DEFINE s AS square(1)", "", "-- SHAPE", "SHAPE s", "", "   q FROM nothing");
                var exception = Assert.Throws<SdlException>(() => new SdlRule(text));
                Assert.That((exception.Line, exception.Column), Is.EqualTo((6, 11)));
            }
        }

        [Test]
        public void ATextIsNeeded() => Assert.Throws<ArgumentNullException>(() => new SdlRule(null));
    }
}
