using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Solid;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.StructureFixture;
using Segment = BlackThunder.GeoSystem.Geometry.Solid.Segment;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class GdlLinesTests
    {
        // The first two texts are those of the documents.
        private const string Window = @"
            DEFINE point corner AS (0, 0, 0)
            DEFINE line horizontal FROM corner, (7, 0, 0)
            DEFINE line vertical   FROM corner, (0, 3, 0)

            DEFINE points posts ON horizontal INTO 7           -- 6 points between 7 equal parts
            DEFINE point  rail  ON vertical AT 0.5 FROM last   -- 0.5 below the top
        ";
        private const string Bars = @"
            DEFINE h    AS baselines['horizontal']
            DEFINE v    AS baselines['vertical']
            DEFINE beam AS square(0.1)

            SHAPE beam m FROM h, v
            DIVIDE m FROM h.points, v.points
        ";
        private const string Beam = "DEFINE line beam FROM (0, 5, 3), (0, 5, 0), (6, 5, 0), (6, 5, 3)";
        private static readonly string[] _names = { "horizontal", "vertical" };


        private static GdlEditor<Vector3> CreateEditor(params string[] texts)
        {
            var editor = new GdlEditor<Vector3>(new SolidGdlSpace());
            foreach (var text in texts) editor.Run(text);

            return editor;
        }

        // However a text got the structure to its state, it looks like one that is made there.
        private static void CheckLikeNew(GdlEditor<Vector3> editor, Structure structure, params string[] names)
        {
            using var lines = new GdlLines(editor, names);
            using var expected = new Structure(new Model(), structure.Blueprint.Rule, lines);
            foreach (var (axis, other) in structure.Axes.Zip(expected.Axes))
            {
                Assert.That(
                    axis.Points.Select(point => (point.Position, point.Direction, point.IsCorner)),
                    Is.EqualTo(other.Points.Select(point => (point.Position, point.Direction, point.IsCorner))));
            }

            StructureFixture.CheckLikeNew(structure, expected);
        }


        // Lines --------------------
        [Test]
        public void NamesAreLines()
        {
            using var lines = new GdlLines(CreateEditor(Window), _names);
            var (across, up) = (lines["horizontal"], lines["vertical"]);

            Assert.That(lines, Is.EqualTo(new[] { ("horizontal", across), ("vertical", up) }));
            Assert.That((lines.Count, lines[1]), Is.EqualTo((2, ("vertical", up))));
            Assert.That(GetDistances(across), Is.EqualTo(new[] { 0f, 1f, 2f, 3f, 4f, 5f, 6f, 7f }).Within(1e-5f));
            Assert.That(GetDistances(up), Is.EqualTo(new[] { 0f, 2.5f, 3f }).Within(1e-5f));
            CheckNear(up.Points[2].Position, new Vector3(0f, 3f, 0f));
            Assert.Throws<ArgumentException>(() => _ = lines["posts"]);
            Assert.Throws<ArgumentException>(() => _ = lines[null]);
        }

        [Test]
        public void SeveralLinesAreOneThatTurns()
        {
            var editor = CreateEditor(Beam, "DEFINE point p ON l2 AT 1");
            using var lines = new GdlLines(editor, "beam");
            var line = lines["beam"];
            Assert.That(GetDistances(line), Is.EqualTo(new[] { 0f, 3f, 4f, 9f, 12f }).Within(1e-5f));
            Assert.That(
                line.Points.Select(point => point.IsCorner), Is.EqualTo(new[] { false, true, false, true, false }));

            // The point is where it is attached, whatever happens to the way before it.
            editor.Run("MOVE p1 BY (0, 0, 2)");
            Assert.That(GetDistances(line), Is.EqualTo(new[] { 0f, 5f, 6f, 11f, 14f }).Within(1e-5f));
        }

        // The other lines are drawn against the way that the bundle goes.
        [Test]
        public void ABundleCanGoAlongLinesBackward()
        {
            var editor = CreateEditor(@"
                DEFINE point a AS (0, 0, 0) DEFINE point b AS (4, 0, 0) DEFINE point c AS (4, 3, 0)
                DEFINE line one FROM b, a DEFINE line two FROM c, b
                DEFINE point p ON one AT 1 DEFINE point q ON two AT 0.5 FROM last DEFINE points r ON two INTO 3
                DEFINE way AS one, two DEFINE back AS two, one");
            using var lines = new GdlLines(editor, "way", "back");

            Assert.That(GetDistances(lines["way"]), Is.EqualTo(new[] { 0f, 3f, 4f, 4.5f, 5f, 6f, 7f }).Within(1e-5f));
            Assert.That(GetDistances(lines["back"]), Is.EqualTo(new[] { 0f, 1f, 2f, 2.5f, 3f, 4f, 7f }).Within(1e-5f));
            CheckNear(lines["way"].Points[1].Position, new Vector3(3f, 0f, 0f));
        }

        [Test]
        public void ALineCanComeBackToItsStart()
        {
            var editor = CreateEditor("DEFINE point a AS (0, 0, 0) DEFINE line h FROM a, (2, 0, 0), (2, 1, 0), a");
            using var lines = new GdlLines(editor, "h");
            Assert.That(lines["h"].Points.Count, Is.EqualTo(4));

            editor.Run("MOVE a TO (0, 1, 0)");
            Assert.That(lines["h"].Length, Is.EqualTo(MathF.Sqrt(5f) + 1f + 2f).Within(1e-5f));
        }

        // The ground, with a curve.
        [Test]
        public void LinesOfAPlaneLieOnTheGround()
        {
            var editor = new GdlEditor<Vector2>(new PlanarGdlSpace());
            editor.Run(@"
                DEFINE line one FROM (0, 0), (10, 0) WITH quadratic((5, 8))
                DEFINE line two FROM one.to, (10, -5) DEFINE way AS one, two DEFINE points g ON one INTO 4");
            using var lines = new GdlLines(editor, "way");
            using var structure = new Structure(new Model(), new BeamRule(Section.Rectangle(0.1f, 0.1f)), lines);
            var line = lines["way"];
            Check();

            // Splitting the curve gives it another handle for each part.
            editor.Run("MOVE one.handles[0] TO (5, 3) SPLIT one AT p5 MOVE two.to BY (3, 0)");
            Check();
            Assert.That(editor.Undo(), Is.True);
            Check();

            void Check()
            {
                var legs = editor.FindWay("way").Select(view => (IReadOnlySegment<Vector2>)view.Source).ToArray();
                foreach (var pin in legs.SelectMany(editor.FindAttached))
                {
                    var place = new Vector3(pin.Position.X, 0f, pin.Position.Y);
                    Assert.That(line.Points.Min(point => Vector3.Distance(point.Position, place)), Is.LessThan(1e-4f));
                }

                Assert.That(line.Length, Is.EqualTo(legs.Sum(leg => leg.Length)).Within(1e-3f));
                CheckSolid(GetAllBars(structure.Blueprint).Single().Element);
            }
        }

        // Structures --------------------
        [Test]
        public void ARuleFindsTheLinesByTheirNames()
        {
            var editor = CreateEditor(Window);
            using var lines = new GdlLines(editor, _names);
            using var structure = new Structure(new Model(), new SdlRule(Bars), lines);
            Assert.That(structure.Axes, Is.EqualTo(new[] { lines["horizontal"], lines["vertical"] }));
            Assert.That(GetAllBars(structure.Blueprint).Length, Is.EqualTo(8 + 3));
            CheckLikeCode(new Vector3(7f, 0f, 0f), new Vector3(0f, 3f, 0f));

            editor.Run("MOVE horizontal.to TO (9, 0, 0) MOVE vertical.to BY (0, -1, 0)");
            CheckLikeCode(new Vector3(9f, 0f, 0f), new Vector3(0f, 2f, 0f));

            void CheckLikeCode(Vector3 right, Vector3 top)
            {
                var across = CreateLine(Vector3.Zero, right);
                var up = CreateLine(Vector3.Zero, top);
                across.Divide(7);
                up.AddPoint(new Location(0.5f, isForward: false));
                using var expected = new Structure(
                    new Model(), new SdlRule(Bars), ("horizontal", across), ("vertical", up));
                StructureFixture.CheckLikeNew(structure, expected);
            }
        }

        [Test]
        public void ATurningLineMakesTheSameBeamAsCode()
        {
            var rule = new SdlRule("DEFINE s AS square(0.2) SHAPE s FROM baseline");
            using var lines = new GdlLines(CreateEditor(Beam), "beam");
            using var structure = new Structure(new Model(), rule, lines);
            using var line = CreateLine(
                new Vector3(0f, 5f, 3f), new Vector3(0f, 5f, 0f), new Vector3(6f, 5f, 0f), new Vector3(6f, 5f, 3f));
            using var expected = new Structure(new Model(), rule, line);

            StructureFixture.CheckLikeNew(structure, expected);
        }

        // Editing --------------------
        // Every kind of sentence, with an axis that gets shorter, longer, bent, or goes somewhere else.
        [TestCase("MOVE corner BY (1, -1, 0)")]
        [TestCase("MOVE posts, horizontal, vertical, rail BY (1, 2, 3)")]
        [TestCase("DEFINE point p ON horizontal AT 0.3 DROP p4, rail")]
        [TestCase("SPLIT horizontal AT p3")]
        [TestCase("SPLIT horizontal AT p3 INTO horizontal, rest DEFINE horizontal AS horizontal, rest")]
        [TestCase("SPLIT horizontal AT p5 INTO horizontal, rest DEFINE horizontal AS horizontal, rest "
            + "MOVE p5 BY (0, 0, 1.5)")]
        [TestCase("DEFINE line roof FROM (0, 3, 0), (3, 5, 0), (7, 3, 0) DEFINE horizontal AS roof")]
        [TestCase("SPLIT horizontal AT p3 INTO a, b DEFINE horizontal AS a, b MOVE p3 BY (0, 0, 1)")]
        [TestCase("SPLIT horizontal AT p3 INTO a, b DEFINE horizontal AS b, a")]
        [TestCase("DEFINE line horizontal FROM corner, (0, 0, 4), (3, 0, 4)")]
        [TestCase("DROP horizontal DEFINE line horizontal FROM corner, (3, 0, 0) DEFINE points x ON horizontal INTO 2")]
        [TestCase("DEFINE x AS horizontal DEFINE horizontal AS vertical DEFINE vertical AS x")]
        [TestCase("SPLIT vertical AT rail DROP vertical DEFINE vertical AS l1")]
        public void AStructureFollowsATextOnce(string text)
        {
            var editor = CreateEditor(Window);
            using var lines = new GdlLines(editor, _names);
            using var structure = new Structure(new Model(), new SdlRule(Bars), lines);
            var axes = lines.Select(each => each.Line).ToArray();
            var before = structure.Model.Elements.SelectMany(Describe).ToArray();
            var reports = 0;
            structure.Model.EventHub.Connect(this).OnUpdated(() => reports++);

            for (int i = 0; i < 2; i++)
            {
                reports = 0;
                editor.Run(text);
                Assert.That(reports, Is.EqualTo(1));
                CheckLikeNew(editor, structure, _names);

                Assert.That(editor.Undo(), Is.True);
                Assert.That(reports, Is.EqualTo(2));
                CheckLikeNew(editor, structure, _names);
                Assert.That(structure.Model.Elements.SelectMany(Describe), Is.EquivalentTo(before));
            }

            // It was the same objects all the time.
            Assert.That(structure.Axes, Is.EqualTo(axes));
            Assert.That(lines.Select(each => each.Line), Is.EqualTo(axes));
        }

        [Test]
        public void BarsStayWhileTheirPointsStay()
        {
            var editor = CreateEditor(Window);
            using var lines = new GdlLines(editor, _names);
            using var structure = new Structure(new Model(), new SdlRule(Bars), lines);
            var bars = GetAllBars(structure.Blueprint);

            // The axis is away in the middle of the text.
            editor.Run("DEFINE x AS horizontal DEFINE horizontal AS corner DEFINE horizontal AS x");
            Assert.That(GetAllBars(structure.Blueprint), Is.EqualTo(bars));

            // The other points stay attached to their part, and only the one in the middle is gone.
            editor.Run("MOVE corner BY (0, 1, 0) "
                + "SPLIT horizontal AT p5 INTO horizontal, rest DEFINE horizontal AS horizontal, rest");
            Assert.That(GetAllBars(structure.Blueprint), Is.SubsetOf(bars));
            Assert.That(GetAllBars(structure.Blueprint).Length, Is.EqualTo(bars.Length - 1));
            editor.Undo();
            Assert.That(GetAllBars(structure.Blueprint).Intersect(bars).Count(), Is.EqualTo(bars.Length - 1));
            Assert.That(GetAllBars(structure.Blueprint).Length, Is.EqualTo(bars.Length));
        }

        // A mistake takes everything back, and the structure has not seen any of it.
        [Test]
        public void AMistakeIsNotSeen()
        {
            var editor = CreateEditor(Window);
            using var lines = new GdlLines(editor, _names);
            using var structure = new Structure(new Model(), new SdlRule(Bars), lines);
            var bars = GetAllBars(structure.Blueprint);
            var events = 0;
            structure.Model.EventHub.Connect(this).OnUpdated(() => events++);
            foreach (var (_, line) in lines) line.EventHub.Connect(this).OnUpdated(() => events++);

            Assert.Throws<GdlException>(() =>
                editor.Run("MOVE corner BY (1, 1, 1) DROP vertical, p2 MOVE nobody BY (1, 1, 1)"));
            Assert.That((events, GetAllBars(structure.Blueprint).SequenceEqual(bars)), Is.EqualTo((0, true)));
        }

        // Without its lines an axis has no length, and it is there again when the name means lines again.
        [TestCase(100)]
        [TestCase(0)]
        public void AnAxisCanBeAwayForAWhile(int historyLimit)
        {
            var editor = CreateEditor(Window);
            using var lines = new GdlLines(editor, _names);
            using var structure = new Structure(new Model(), new SdlRule(Bars), lines);
            editor.HistoryLimit = historyLimit;

            foreach (var text in new[]
            {
                "DROP horizontal", "DEFINE horizontal AS corner", "DEFINE horizontal AS vertical.to, vertical",
                "SINGLE DROP corner",
            })
            {
                editor.Run(text);
                Assert.That((lines["horizontal"].Length, lines["horizontal"].Points.Count), Is.EqualTo((0f, 0)), text);
                Assert.That((structure.IsDisposed, structure.Model.Elements.Count), Is.EqualTo((false, 0)), text);
            }

            editor.Run("DEFINE point corner AS (1, 1, 1) DEFINE line horizontal FROM corner, (4, 1, 1) "
                + "DEFINE line vertical FROM corner, (1, 3, 1)");
            Assert.That(GetAllBars(structure.Blueprint).Length, Is.EqualTo(4));
            CheckLikeNew(editor, structure, _names);
            if (historyLimit == 0) return;

            // What the text made ends for good, but the axis does not.
            editor.Undo();
            Assert.That((structure.IsDisposed, structure.Model.Elements.Count), Is.EqualTo((false, 0)));
            while (editor.Sentences.Count > 5) Assert.That(editor.Undo(), Is.True);
            CheckLikeNew(editor, structure, _names);
        }

        // Nodes and pins are ordinary ones, so code can change them as well.
        [Test]
        public void CodeCanChangeTheSameLines()
        {
            var editor = CreateEditor(Window);
            using var lines = new GdlLines(editor, _names);
            using var structure = new Structure(new Model(), new SdlRule(Bars), lines);
            var corner = (Node)editor.Find("corner").Single();
            var rail = (ISegmentPin)editor.Find("rail").Single();

            corner.Position = new Vector3(-1f, 0f, 0f);
            CheckLikeNew(editor, structure, _names);
            rail.Location = new Location(0.25f, LocationKind.Rate);
            Assert.That(lines["vertical"].Points[1].Distance, Is.EqualTo(lines["vertical"].Length / 4f).Within(1e-5f));
            CheckLikeNew(editor, structure, _names);

            // Points that code adds are only on the Line. They stay when the editor changes something.
            var extra = lines["vertical"].AddPoint(new Location(0.1f));
            editor.Run("DROP rail DEFINE point x ON vertical AT 1");
            Assert.That(GetDistances(lines["vertical"]).Length, Is.EqualTo(4));
            Assert.That(lines["vertical"].Points[1], Is.SameAs(extra));
        }

        // The editor has to be told of points that code has attached.
        [Test]
        public void PointsOfOthersAreThereToo()
        {
            var editor = CreateEditor(Window);
            var hold = new Hold<Vector3, Quaternion>();
            hold.MoveTo((IReadOnlySegment<Vector3, Quaternion>)editor.Find("vertical").Single(), new Location(1f));
            editor.Others = () => new[] { hold };
            using var lines = new GdlLines(editor, _names);
            Assert.That(GetDistances(lines["vertical"]), Is.EqualTo(new[] { 0f, 1f, 2.5f, 3f }).Within(1e-5f));

            hold.Dispose();
            Assert.That(GetDistances(lines["vertical"]), Is.EqualTo(new[] { 0f, 2.5f, 3f }).Within(1e-5f));
            editor.Run("MOVE corner BY (0, 0, 0)");
            Assert.That(GetDistances(lines["vertical"]).Length, Is.EqualTo(3));
        }

        [Test]
        public void ALineThatIsDrawnCanBecomeAnAxis()
        {
            var editor = CreateEditor();
            var detection = default(Detection<Vector3>);
            using var creator = new LinearGeometricNetworkCreator<Vector3>(() => detection, editor);
            creator.Begin();
            foreach (var place in new[] { Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 3f, 0f) })
            {
                detection = new Detection<Vector3>(place);
                Assert.That(creator.TryConfirm(out _), Is.True);
            }

            editor.Run("DEFINE way AS l1, l2");
            using var lines = new GdlLines(editor, "way");
            Assert.That(GetDistances(lines["way"]), Is.EqualTo(new[] { 0f, 4f, 7f }));

            // The next click splits one of them, and the corner of the axis is still there.
            detection = new Detection<Vector3>(new Vector3(1f, 0f, 0f), segment: (Segment)editor.Find("l1").Single());
            Assert.That(creator.TryConfirm(out _), Is.True);
            Assert.That(GetDistances(lines["way"]), Is.EqualTo(new[] { 0f, 4f, 7f }).Within(1e-5f));
            editor.Run("MOVE p4 BY (0, -1, 0)");
            Assert.That(lines["way"].Points.Count, Is.EqualTo(4));
        }

        // Lifetime --------------------
        [Test]
        public void OnlyTheLinesEnd()
        {
            var editor = CreateEditor(Window);
            var lines = new GdlLines(editor, _names);
            var structure = new Structure(new Model(), new SdlRule(Bars), lines);
            var (axis, segment) = (lines["horizontal"], (Segment)editor.Find("horizontal").Single());

            lines.Dispose();
            lines.Dispose();
            Assert.That(lines.IsDisposed && axis.IsDisposed && structure.IsDisposed && !structure.Model.IsDisposed);
            Assert.That((segment.IsDisposed, structure.Model.Elements.Count), Is.EqualTo((false, 0)));
            editor.Run("MOVE corner BY (1, 0, 0) DROP horizontal");
            Assert.That(editor.Undo() && !editor.IsDisposed, Is.True);
        }

        [Test]
        public void TheEditorForgetsLinesThatHaveEnded()
        {
            var editor = CreateEditor(Window);
            var lines = Create();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.That(lines.IsAlive, Is.False);
            editor.Run("MOVE corner BY (1, 0, 0)");

            [MethodImpl(MethodImplOptions.NoInlining)]
            WeakReference Create()
            {
                var made = new GdlLines(editor, _names);
                made.Dispose();
                return new WeakReference(made);
            }
        }

        // Whoever ends a segment by code ends the axis, as with every other line.
        [Test]
        public void AnAxisEndsWithItsSegment()
        {
            var editor = CreateEditor(Window);
            using var lines = new GdlLines(editor, _names);
            ((Segment)editor.Find("horizontal").Single()).Dispose();
            Assert.That((lines["horizontal"].IsDisposed, lines["vertical"].IsDisposed), Is.EqualTo((true, false)));

            editor.Run("MOVE corner BY (0, 1, 0)");
            Assert.That(lines["vertical"].Length, Is.EqualTo(2f));
            editor.Dispose();
            Assert.That(lines["vertical"].Length, Is.EqualTo(2f));
        }

        [Test]
        public void EverythingIsNeeded()
        {
            var editor = CreateEditor(Window, "DEFINE line far FROM (9, 9, 9), (9, 9, 8)",
                "DEFINE mixed AS horizontal, corner DEFINE apart AS horizontal, far");
            foreach (var name in new[] { "nobody", "corner", "mixed", "apart", "Horizontal", "posts" })
                Assert.Throws<ArgumentException>(() => _ = new GdlLines(editor, name), name);
            Assert.Throws<ArgumentException>(() => _ = new GdlLines(editor, "horizontal", "horizontal"));
            Assert.Throws<ArgumentNullException>(() => _ = new GdlLines(editor, new string[] { null }));
            Assert.Throws<ArgumentNullException>(() => _ = new GdlLines(editor, null));
            Assert.Throws<ArgumentNullException>(() => _ = new GdlLines((GdlEditor<Vector3>)null, "horizontal"));
            Assert.Throws<ArgumentNullException>(() => _ = new GdlLines((GdlEditor<Vector2>)null, "horizontal"));

            using var none = new GdlLines(editor);
            Assert.Throws<ArgumentException>(() => _ = new Structure(new Model(), new SdlRule(Bars), none));
            Assert.Throws<ArgumentNullException>(
                () => _ = new Structure(new Model(), new SdlRule(Bars), (GdlLines)null));
        }

        [Test]
        public void AStructureTakesNamedLinesAtOnce()
        {
            var rule = new SdlRule("DEFINE s AS square(0.2) SHAPE s FROM baselines['b']");
            var axes = new List<(string, Line)>
            {
                ("a", CreateLine(Vector3.Zero, Vector3.UnitX)),
                ("b", CreateLine(Vector3.Zero, Vector3.UnitY)),
            };
            using var structure = new Structure(new Model(), rule, axes);
            Assert.That(GetAllBars(structure.Blueprint).Single().Line, Is.SameAs(axes[1].Item2));

            axes[1] = ("a", axes[1].Item2);
            Assert.Throws<ArgumentException>(() => new Structure(new Model(), rule, axes));
        }
    }
}
