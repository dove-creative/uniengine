using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Spatial;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.StructureFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("LineCraft")]
    public class BlueprintTests
    {
        private static readonly Section _bar = Section.Rectangle(0.1f, 0.2f);
        private static readonly Rule _beam = new BeamRule(_bar);

        // The front of a window, as a Rule that only uses what every Rule can use.
        private static readonly Rule _window = new CodeRule(blueprint =>
        {
            var (across, up) = (blueprint.BaseLines[0], blueprint.BaseLines[1]);

            blueprint.ForEach(up, point => blueprint.AddShape(blueprint.AddLine(across, point), _bar));
            blueprint.ForEach(across, point => blueprint.AddChild(_beam, blueprint.AddLine(up, point)));
        });


        // Lines --------------------
        [Test]
        public void SupportLinesAreBesideTheirParent()
        {
            using var across = CreateLine(new Vector3(1f, 1f, 1f), new Vector3(5f, 1f, 1f)).AddPoints(1f);
            using var up = CreateLine(new Vector3(7f, 7f, 7f), new Vector3(7f, 10f, 7f)).AddPoints(2f);
            Line rail = null, post = null, next = null;
            using var structure = new Structure(new Model(), new CodeRule(blueprint =>
            {
                rail = blueprint.AddLine(across, up.Points[1]);
                post = blueprint.AddLine(up, across.Points[1]);
                // A point of a Support Line is already at its place.
                next = blueprint.AddLine(up, rail.Points[2]);
            }), across, up);

            Assert.That(structure.Blueprint.SupportLines, Is.EqualTo(new[] { rail, post, next }));
            CheckLine(rail, new Vector3(1f, 3f, 1f), new Vector3(5f, 3f, 1f));
            CheckLine(post, new Vector3(2f, 1f, 1f), new Vector3(2f, 4f, 1f));
            CheckLine(next, new Vector3(5f, 3f, 1f), new Vector3(5f, 6f, 1f));
            Assert.That(rail.Points.Cast<FollowPoint>().Select(point => point.Parent), Is.EqualTo(across.Points));
            Assert.That((rail.Parent, post.Parent, next.Parent), Is.EqualTo((across, up, up)));

            ((ActualPoint)up.Points[1]).Location = new Location(1f);
            ((Node)across.Segment.To).Position = new Vector3(1f, 1f, 4f);
            CheckLine(rail, new Vector3(1f, 2f, 1f), new Vector3(1f, 2f, 4f));
            CheckLine(post, new Vector3(1f, 1f, 2f), new Vector3(1f, 4f, 2f));
            CheckLine(next, new Vector3(1f, 2f, 4f), new Vector3(1f, 5f, 4f));

            static void CheckLine(Line line, Vector3 from, Vector3 to)
            {
                CheckNear(line.Points[0].Position, from);
                CheckNear(line.Points[line.Points.Count - 1].Position, to);

                // Its segment is there as well, with the top at the same side.
                Assert.That(line.Segment.TryGetTransform(new Location(0f), out var position, out var rotation), Is.True);
                CheckNear(position, from);
                CheckNear(Vector3.Transform(Vector3.UnitY, rotation), line.Up);
                Assert.That(line.Segment.Length, Is.EqualTo(line.Length).Within(1e-5f));
            }
        }

        [Test]
        public void SupportLinesGetTheCornersOfTheirParent()
        {
            var nodes = new[] { new Node(), new Node(new Vector3(2f, 0f, 0f)), new Node(new Vector3(4f, 0f, 0f)) };
            using var across = CreateLine(nodes);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            using var structure = new Structure(new Model(), new CodeRule(blueprint =>
                blueprint.AddLine(across, up.Points[1])), across, up);
            var rail = structure.Blueprint.SupportLines[0];
            var handle = rail.AddPoint(new Location(0f, isForward: false)).Hold;

            nodes[1].Position = new Vector3(2f, 0f, 2f);
            Assert.That(rail.Points.Select(point => point.IsCorner), Is.EqualTo(new[] { false, true, false }));
            CheckNear(rail.Points[1].Position, new Vector3(2f, 3f, 2f));
            CheckNear(handle.Position, new Vector3(4f, 3f, 0f));

            nodes[1].Position = nodes[2].Position = Vector3.Zero;
            Assert.That(rail.Points, Is.Empty);
            nodes[2].Position = new Vector3(0f, 0f, 5f);
            Assert.That(rail.Points.Count, Is.EqualTo(2));
            CheckNear(handle.Position, new Vector3(0f, 3f, 5f));
        }

        [Test]
        public void ARuleCanAddPoints()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            using var structure = new Structure(new Model(), new CodeRule(blueprint =>
            {
                blueprint.AddPoint(across, new Location(0.5f, DistanceType.Rate));
                blueprint.ForEach(across, point =>
                {
                    var post = blueprint.AddLine(up, point);
                    post.AddPoints(1f);
                });
            }), across, up);
            Assert.That(across.Points.Count, Is.EqualTo(3));
            Assert.That(structure.Blueprint.SupportLines.Select(line => line.Points.Count), Is.All.EqualTo(3));

            // Other points stay when the Rule ends.
            across.AddPoints(1f);
            structure.Blueprint.Rule = _window;
            Assert.That(GetDistances(across), Is.EqualTo(new[] { 0f, 1f, 4f }));
        }

        // Points --------------------
        [Test]
        public void CodeRunsForEachPoint()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f)).AddPoints(1f);
            var made = new List<Point>();
            var runs = 0;
            using var structure = new Structure(new Model(), new CodeRule(blueprint =>
            {
                runs++;
                blueprint.ForEach(across, point =>
                {
                    made.Add(point);
                    blueprint.AddShape(blueprint.AddLine(across, point), _bar);
                });
            }), across);
            var blueprint = structure.Blueprint;
            Assert.That(made, Is.EqualTo(across.Points));

            // A point that moves is still the same one.
            var (shapes, point) = (blueprint.Shapes.ToArray(), (ActualPoint)across.Points[1]);
            point.Location = new Location(3f);
            Assert.That(made.Count, Is.EqualTo(3));
            Assert.That(blueprint.Shapes, Is.EqualTo(shapes));

            var added = across.AddPoint(new Location(2f));
            Assert.That(made.Last(), Is.SameAs(added));
            Assert.That((blueprint.Shapes.Count, blueprint.SupportLines.Count), Is.EqualTo((4, 4)));

            // It also has gone while there is no room for it.
            point.Location = new Location(9f);
            Assert.That(shapes.Select(shape => shape.IsDisposed), Is.EqualTo(new[] { false, true, false }));
            Assert.That(shapes.Select(shape => shape.Line.IsDisposed), Is.EqualTo(new[] { false, true, false }));
            Assert.That(shapes.Select(shape => shape.Element.IsDisposed), Is.EqualTo(new[] { false, true, false }));
            point.Location = new Location(1f);
            Assert.That(made.Last(), Is.SameAs(point));
            added.Dispose();
            Assert.That((blueprint.Shapes.Count, blueprint.SupportLines.Count), Is.EqualTo((3, 3)));
            Assert.That(structure.Model.Elements.Count, Is.EqualTo(3));
            Assert.That(runs, Is.EqualTo(1));
        }

        [Test]
        public void CodeCanRunForPointsWithinPoints()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f)).AddPoints(1f);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            using var back = CreateLine(Vector3.Zero, new Vector3(0f, 0f, 2f)).AddPoints(1f);
            using var structure = new Structure(new Model(), new CodeRule(blueprint =>
                blueprint.ForEach(across, point => blueprint.ForEach(back, other =>
                    blueprint.AddChild(_beam, blueprint.AddLine(up, point, other))))), across, up, back);
            var blueprint = structure.Blueprint;
            Check(3, 3);

            var (column, row) = (across.AddPoint(new Location(2f)), back.AddPoint(new Location(0.5f)));
            Check(4, 4);
            column.Dispose();
            Check(3, 4);
            row.Location = new Location(1.5f);
            Check(3, 4);
            row.Dispose();
            Check(3, 3);

            void Check(int columns, int rows)
            {
                var starts = blueprint.Children.Select(child => child.BaseLines[0].Points[0].Position);
                Assert.That(starts, Is.EquivalentTo(across.Points.SelectMany(_ => back.Points,
                    (point, other) => point.Position + other.Position)));
                Assert.That(blueprint.Children.Count, Is.EqualTo(columns * rows));
                Assert.That(blueprint.Children.Select(child => child.Shapes.Count), Is.All.EqualTo(1));
                Assert.That(structure.Model.Elements.Count, Is.EqualTo(columns * rows));
            }
        }

        [Test]
        public void CodeCanFollowEachChange()
        {
            var end = new Node(new Vector3(4f, 0f, 0f));
            using var across = CreateLine(new Node(), end);
            var lengths = new List<float>();
            using var structure = new Structure(new Model(), new CodeRule(blueprint =>
            {
                blueprint.OnSettled(() => lengths.Add(across.Length));
                var shape = blueprint.AddShape(across, _bar);
                blueprint.OnSettled(() => shape.EndReach = across.Length / 4f);
                Assert.That(lengths, Is.Empty);
            }), across);
            var reports = 0;
            structure.Model.EventHub.Connect(this).OnUpdated(() => reports++);
            Assert.That(GetBounds(structure.Model.Elements[0]).Max.X, Is.EqualTo(5f).Within(1e-5f));

            end.Position = new Vector3(8f, 0f, 0f);
            Assert.That(GetBounds(structure.Model.Elements[0]).Max.X, Is.EqualTo(10f).Within(1e-5f));
            Assert.That(lengths, Is.EqualTo(new[] { 4f, 8f }));
            Assert.That(reports, Is.EqualTo(1));

            structure.Blueprint.Rule = _beam;
            end.Position = new Vector3(4f, 0f, 0f);
            Assert.That(lengths.Count, Is.EqualTo(2));
        }

        // Rules --------------------
        [Test]
        public void AWrittenRuleMakesAGrid()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(7f, 0f, 0f));
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            across.Divide(7);
            up.AddPoint(new Location(0.5f, isForward: false));
            using var structure = new Structure(new Model(), _window, across, up);

            var blueprint = structure.Blueprint;
            Assert.That((blueprint.Shapes.Count, blueprint.Children.Count), Is.EqualTo((3, 8)));
            foreach (var element in structure.Model.Elements) CheckSolid(element);
            CheckNear(GetBounds(blueprint.Shapes[1].Element).Min, new Vector3(0f, 2.4f, -0.05f));
            CheckNear(GetBounds(blueprint.Children[2].Shapes[0].Element).Max, new Vector3(2.1f, 3f, 0.05f));
        }

        [Test]
        public void AnotherRuleStartsFromTheBeginning()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f)).AddPoints(1f);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            using var structure = new Structure(new Model(), _window, across, up);
            var blueprint = structure.Blueprint;
            var (elements, lines) = (structure.Model.Elements.ToArray(), blueprint.SupportLines.ToArray());
            var (child, reports) = (blueprint.Children[0], 0);
            structure.Model.EventHub.Connect(this).OnUpdated(() => reports++);

            blueprint.Rule = _beam;
            Assert.That((structure.Model.Elements.Count, reports), Is.EqualTo((2, 1)));
            Assert.That(elements.Select(element => element.IsDisposed), Is.All.True);
            Assert.That(lines.Select(line => line.IsDisposed), Is.All.True);
            Assert.That(child.IsDisposed, Is.True);
            Assert.That((blueprint.SupportLines.Count, blueprint.Children.Count), Is.EqualTo((0, 0)));
            Assert.Throws<ObjectDisposedException>(() => child.Rule = _beam);

            // Nothing of the first one is left to follow the points.
            across.AddPoints(2f);
            Assert.That(structure.Model.Elements.Count, Is.EqualTo(2));
            blueprint.Rule = _window;
            blueprint.Children[0].Rule = new CodeRule(_ => { });
            Assert.That(structure.Model.Elements.Count, Is.EqualTo(2 + 3));
        }

        [Test]
        public void ARuleThatFailsLeavesNothing()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            var model = new Model();
            var failing = new CodeRule(blueprint =>
            {
                blueprint.AddShape(blueprint.AddLine(across), _bar);
                throw new NotSupportedException();
            });

            Assert.Throws<NotSupportedException>(() => new Structure(model, failing, across));
            Assert.That(model.Elements, Is.Empty);

            using var structure = new Structure(model, _beam, across);
            Assert.Throws<NotSupportedException>(() => structure.Blueprint.Rule = failing);
            Assert.That((model.Elements.Count, structure.Blueprint.SupportLines.Count), Is.EqualTo((0, 0)));
            structure.Blueprint.Rule = _beam;
            Assert.That(model.Elements.Count, Is.EqualTo(1));
        }

        // Lifetime --------------------
        [Test]
        public void ContentsEndWithWhatTheyFollow()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f)).AddPoints(1f);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            using var free = CreateLine(Vector3.UnitZ, new Vector3(3f, 0f, 1f));
            using var structure = new Structure(new Model(), new CodeRule(blueprint =>
            {
                var post = blueprint.AddLine(up, across.Points[1]);
                blueprint.AddShape(post, _bar);
                blueprint.AddChild(_beam, post);
                blueprint.ForEach(post, _ => blueprint.AddShape(across, _bar));
                blueprint.AddShape(free, _bar);
            }), across, up);
            var blueprint = structure.Blueprint;
            Assert.That(structure.Model.Elements.Count, Is.EqualTo(5));

            // The line went through this point.
            ((ActualPoint)across.Points[1]).Dispose();
            Assert.That((blueprint.SupportLines.Count, blueprint.Children.Count), Is.EqualTo((0, 0)));
            Assert.That(blueprint.Shapes.Single().Line, Is.SameAs(free));
            Assert.That(structure.Model.Elements.Count, Is.EqualTo(1));

            // It is not one of the axes, but the structure follows it as well.
            ((Node)free.Segment.To).Position = new Vector3(5f, 0f, 1f);
            Assert.That(GetBounds(structure.Model.Elements[0]).Max.X, Is.EqualTo(5f));
            free.Dispose();
            Assert.That(structure.Model.Elements, Is.Empty);
            Assert.That(structure.IsDisposed, Is.False);
        }

        [Test]
        public void ContentsCanBeRemoved()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f)).AddPoints(1f);
            using var up = CreateLine(Vector3.Zero, new Vector3(0f, 3f, 0f));
            var structure = new Structure(new Model(), _window, across, up);
            var blueprint = structure.Blueprint;

            blueprint.Shapes[0].Dispose();
            Assert.That((blueprint.Shapes.Count, structure.Model.Elements.Count), Is.EqualTo((1, 4)));
            blueprint.Children[0].Dispose();
            Assert.That((blueprint.Children.Count, structure.Model.Elements.Count), Is.EqualTo((2, 3)));
            blueprint.SupportLines.First(line => line.Parent == up).Dispose();
            blueprint.SupportLines.First(line => line.Parent == up).Dispose();
            Assert.That((blueprint.Children.Count, structure.Model.Elements.Count), Is.EqualTo((1, 2)));

            blueprint.Dispose();
            Assert.That(structure.IsDisposed, Is.True);
            Assert.That(structure.Model.Elements, Is.Empty);
            Assert.That(across.IsDisposed || up.IsDisposed, Is.False);
            Assert.DoesNotThrow(() => across.AddPoints(2f));
        }

        [Test]
        public void InvalidContentsAreRejected()
        {
            using var across = CreateLine(Vector3.Zero, new Vector3(4f, 0f, 0f));
            using var structure = new Structure(new Model(), _beam, across);
            var blueprint = structure.Blueprint;
            var (gone, point) = (CreateLine(Vector3.Zero, Vector3.UnitX), across.AddPoint(new Location(1f)));
            gone.Dispose();
            point.Dispose();

            Assert.Throws<ArgumentNullException>(() => blueprint.AddLine(null));
            Assert.Throws<ArgumentException>(() => blueprint.AddLine(gone));
            Assert.Throws<ArgumentNullException>(() => blueprint.AddLine(across, null));
            Assert.Throws<ArgumentException>(() => blueprint.AddLine(across, point));
            Assert.Throws<ArgumentException>(() => blueprint.AddPoint(gone, default));
            Assert.Throws<ArgumentException>(() => blueprint.AddShape(gone, _bar));
            Assert.Throws<ArgumentNullException>(() => blueprint.AddShape(across, null));
            Assert.Throws<ArgumentNullException>(() => blueprint.AddChild(null, across));
            Assert.Throws<ArgumentException>(() => blueprint.AddChild(_beam));
            Assert.Throws<ArgumentException>(() => blueprint.AddChild(_beam, across, across));
            Assert.Throws<ArgumentException>(() => blueprint.AddChild(_beam, gone));
            Assert.Throws<ArgumentException>(() => blueprint.AddChild(new GridRule(null, null), across));
            Assert.Throws<ArgumentNullException>(() => blueprint.ForEach(across, null));
            Assert.Throws<ArgumentNullException>(() => blueprint.OnSettled(null));
            Assert.Throws<ArgumentNullException>(() => blueprint.Rule = null);
            Assert.That(blueprint.SupportLines, Is.Empty);
            Assert.That(structure.Model.Elements.Count, Is.EqualTo(1));
        }
    }
}
