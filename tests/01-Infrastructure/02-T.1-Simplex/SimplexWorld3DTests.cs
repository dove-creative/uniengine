using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Simplex;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [Category("Simplex")]
    public class SimplexWorld3DTests
    {
        // Internal
        private static readonly Simplex3D Floor = new(Vector3.Zero, new Vector3(0f, 0f, 4f), new Vector3(4f, 0f, 0f));


        // Content --------------------
        // Shape
        [Test]
        public void Shape_TellsItsCorners()
        {
            var (a, b, c) = (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);

            AssertCorners(new Simplex3D(a), 1, a, a);
            AssertCorners(new Simplex3D(a, b), 2, b, b);
            AssertCorners(new Simplex3D(a, b, c), 3, b, c);
            Assert.That(() => new Simplex3D(a, new Vector3(float.NaN, 0f, 0f)),
                Throws.InstanceOf<ArgumentOutOfRangeException>());

            void AssertCorners(Simplex3D shape, int count, Vector3 second, Vector3 third) =>
                Assert.That((shape.Count, shape.A, shape.B, shape.C), Is.EqualTo((count, a, second, third)));
        }

        [Test]
        public void Nearest_IsOnTheAreaASideOrACorner()
        {
            AssertNearest(new Vector3(1f, 3f, 1f), new Vector3(1f, 0f, 1f), 3f);
            AssertNearest(new Vector3(-2f, 0f, 1f), new Vector3(0f, 0f, 1f), 2f);
            AssertNearest(new Vector3(-3f, 4f, 0f), Vector3.Zero, 5f);
            AssertNearest(new Vector3(4f, 0f, 4f), new Vector3(2f, 0f, 2f), MathF.Sqrt(8f));

            static void AssertNearest(Vector3 position, Vector3 expected, float distance)
            {
                Assert.That(Vector3.Distance(Floor.GetNearest(position), expected), Is.LessThan(1e-5f));
                Assert.That(Floor.GetDistance(position), Is.EqualTo(distance).Within(1e-5f));
            }
        }

        [Test]
        public void Nearest_OfATriangleWithoutArea_IsOnItsLine()
        {
            var flat = new Simplex3D(Vector3.Zero, new Vector3(4f, 0f, 0f), new Vector3(2f, 0f, 0f));

            Assert.That(flat.GetNearest(new Vector3(3f, 2f, 0f)), Is.EqualTo(new Vector3(3f, 0f, 0f)));
            Assert.That(flat.GetDistance(new Vector3(3f, 2f, 0f)), Is.EqualTo(2f));
        }

        [Test]
        public void Nearest_OfALineWithoutLength_IsItsPlace()
        {
            var line = new Simplex3D(Vector3.UnitX, Vector3.UnitX);

            Assert.That(line.GetNearest(new Vector3(1f, 2f, 0f)), Is.EqualTo(Vector3.UnitX));
            Assert.That(line.GetDistance(new Vector3(1f, 2f, 0f)), Is.EqualTo(2f));
        }

        // Crossing
        [Test]
        public void Crossing_TellsBothEndsAndTheShorterWayOut()
        {
            // Up by a half, or down by three and a half, or sideways by one or three.
            var wall = new Simplex3D(
                new Vector3(1f, -0.5f, 1f), new Vector3(1f, 3.5f, 1f), new Vector3(1f, 3.5f, 9f));

            Assert.That(wall.TryCross(Floor, out var crossing), Is.True);
            AssertEnds(crossing, new Vector3(1f, 0f, 1f), new Vector3(1f, 0f, 2f));
            Assert.That(crossing.Depth, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(Vector3.Distance(crossing.Normal, Vector3.UnitY), Is.LessThan(1e-5f));
        }

        [Test]
        public void Crossing_IsTheSameFromBothSides()
        {
            var wall = new Simplex3D(
                new Vector3(1f, -0.5f, 1f), new Vector3(1f, 3.5f, 1f), new Vector3(1f, 3.5f, 9f));

            Assert.That(wall.TryCross(Floor, out var crossing), Is.True);
            Assert.That(Floor.TryCross(wall, out var other), Is.True);
            AssertEnds(other, crossing.From, crossing.To);
            Assert.That(other.Depth, Is.EqualTo(crossing.Depth));
            Assert.That(Vector3.Distance(other.Normal, -crossing.Normal), Is.LessThan(1e-5f));
        }

        [Test]
        public void Crossing_LeavesOutWhatOnlyTouches()
        {
            // A corner on the area, a side on the area, a shared side, a shared corner from which both go apart, the
            // same plane, the same place.
            AssertApart(new Vector3(1f, 0f, 1f), new Vector3(1f, 2f, 1f), new Vector3(1f, 2f, 2f));
            AssertApart(new Vector3(1f, 0f, 1f), new Vector3(1f, 0f, 2f), new Vector3(1f, 2f, 1f));
            AssertApart(Floor.A, Floor.B, new Vector3(0f, 2f, 0f));
            AssertApart(Floor.A, new Vector3(-1f, 2f, 0f), new Vector3(-1f, -2f, 0f));
            AssertApart(Floor.A, new Vector3(-2f, 2f, -2f), new Vector3(-2f, -2f, -2f));
            AssertApart(new Vector3(1f, 0f, 1f), new Vector3(1f, 0f, 9f), new Vector3(9f, 0f, 1f));
            AssertApart(Floor.A, Floor.B, Floor.C);

            static void AssertApart(Vector3 a, Vector3 b, Vector3 c)
            {
                Assert.That(new Simplex3D(a, b, c).TryCross(Floor, out _), Is.False);
                Assert.That(Floor.TryCross(new Simplex3D(a, b, c), out _), Is.False);
            }
        }

        [TestCase(0f, 5e-6f)]
        [TestCase(1000f, 5e-4f)]
        public void Crossing_LeavesOutWhatIsWithinRounding(float offset, float sunk)
        {
            var place = new Vector3(offset, 0f, offset);
            var floor = new Simplex3D(Floor.A + place, Floor.B + place, Floor.C + place);

            Assert.That(GetWall(sunk).TryCross(floor, out _), Is.False);
            Assert.That(GetWall(sunk * 10f).TryCross(floor, out _), Is.True);

            Simplex3D GetWall(float depth) => new(
                place + new Vector3(1f, -depth, 1f), place + new Vector3(1f, -depth, 2f),
                place + new Vector3(1f, 2f, 1f));
        }

        [Test]
        public void Crossing_FromASharedCorner_GoesOnIntoTheArea()
        {
            var wall = new Simplex3D(Floor.B, new Vector3(1f, 2f, 1f), new Vector3(1f, -2f, 1f));

            Assert.That(wall.TryCross(Floor, out var crossing), Is.True);
            AssertEnds(crossing, Floor.B, new Vector3(1f, 0f, 1f));
        }

        [Test]
        public void Crossing_NeedsTwoTrianglesWithAnArea()
        {
            var (low, high) = (new Vector3(1f, -1f, 1f), new Vector3(1f, 1f, 1f));

            Assert.That(new Simplex3D(low, high).TryCross(Floor, out _), Is.False);
            Assert.That(new Simplex3D(low, high, Vector3.Lerp(low, high, 0.3f)).TryCross(Floor, out _), Is.False);

            // Narrower than rounding, and so flat that it still shares a long line with the floor.
            var sliver = new Simplex3D(
                new Vector3(0.5f, -3e-5f, 1f), new Vector3(2.5f, 3e-5f, 1f), new Vector3(2f, 8e-6f, 1f));
            Assert.That(sliver.TryCross(Floor, out _), Is.False);
            Assert.That(Floor.TryCross(sliver, out _), Is.False);
        }

        // Items
        [Test]
        public void Items_AreSetChangedAndRemoved()
        {
            var world = new SimplexWorld3D<string>();
            world.Set("a", new Simplex3D(Vector3.Zero));
            world.Set("b", new Simplex3D(new Vector3(5f, 0f, 0f)));

            world.Set("a", new Simplex3D(new Vector3(5f, 1f, 0f)));

            Assert.That(world.Count, Is.EqualTo(2));
            Assert.That(world.OverlapSphere(Vector3.Zero, 1f), Is.Empty);
            Assert.That(world.OverlapSphere(new Vector3(5f, 0f, 0f), 1f), Is.EqualTo(new[] { "a", "b" }));

            Assert.That(world.Remove("a"), Is.True);
            Assert.That(world.Remove("a"), Is.False);
            Assert.That(world.OverlapSphere(new Vector3(5f, 0f, 0f), 1f), Is.EqualTo(new[] { "b" }));
        }

        [Test]
        public void Arguments_AreChecked()
        {
            var world = new SimplexWorld3D<int>();
            var invalid = new Vector3(float.PositiveInfinity, 0f, 0f);

            AssertRejected(() => world.OverlapSphere(invalid, 1f));
            AssertRejected(() => world.OverlapSphere(Vector3.Zero, -1f));
            AssertRejected(() => world.OverlapSphere(Vector3.Zero, float.NaN));
            AssertRejected(() => world.OverlapCapsule(Vector3.Zero, invalid, 1f));
            AssertRejected(() => world.OverlapBox(Vector3.Zero, Quaternion.Identity, -Vector3.One));
            AssertRejected(() => world.OverlapBox(Vector3.Zero, default, Vector3.One));
            AssertRejected(() => world.Raycast(Vector3.Zero, Vector3.Zero));
            AssertRejected(() => world.Raycast(Vector3.Zero, Vector3.UnitX, -1f));

            static void AssertRejected(Action action) =>
                Assert.That(() => action(), Throws.InstanceOf<ArgumentOutOfRangeException>());
        }

        [Test]
        public void Capsule_ReachesFromBothEnds()
        {
            var world = new SimplexWorld3D<string>();
            world.Set("floor", Floor);
            var (near, far) = (new Vector3(1f, 0.5f, 1f), new Vector3(1f, 5f, 1f));

            Assert.That(world.OverlapCapsule(near, far, 0.6f), Is.EqualTo(new[] { "floor" }));
            Assert.That(world.OverlapCapsule(far, near, 0.6f), Is.EqualTo(new[] { "floor" }));
            Assert.That(world.OverlapCapsule(near, near, 0.6f), Is.EqualTo(new[] { "floor" }));
            Assert.That(world.OverlapCapsule(far, near, 0.4f), Is.Empty);
        }

        [Test]
        public void EmptyWorld_FindsNothing()
        {
            var world = new SimplexWorld3D<int>();

            Assert.That(world.OverlapSphere(Vector3.Zero, 100f), Is.Empty);
            Assert.That(world.Raycast(Vector3.Zero, Vector3.UnitX), Is.Empty);
            Assert.That(world.FindCrossings(), Is.Empty);
        }

        // Ray
        [Test]
        public void Ray_HitsBothSidesOfATriangle()
        {
            var world = new SimplexWorld3D<string>();
            world.Set("point", new Simplex3D(new Vector3(1f, 1f, 1f)));
            world.Set("line", new Simplex3D(new Vector3(0f, 1f, 1f), new Vector3(2f, 1f, 1f)));
            world.Set("floor", Floor);

            var down = world.Raycast(new Vector3(1f, 2f, 1f), new Vector3(0f, -3f, 0f)).Single();
            var up = world.Raycast(new Vector3(1f, -3f, 1f), Vector3.UnitY).Single();

            Assert.That((down.Item, down.Distance, down.Normal), Is.EqualTo(("floor", 2f, Vector3.UnitY)));
            Assert.That(down.Point, Is.EqualTo(new Vector3(1f, 0f, 1f)));
            Assert.That((up.Item, up.Distance, up.Normal), Is.EqualTo(("floor", 3f, -Vector3.UnitY)));
            Assert.That(world.Raycast(new Vector3(0f, 2f, 1f), -Vector3.UnitY).Single().Item, Is.EqualTo("floor"));
            Assert.That(world.Raycast(new Vector3(1f, 2f, 1f), -Vector3.UnitY, 1.9f), Is.Empty);
            Assert.That(world.Raycast(new Vector3(3f, 2f, 3f), -Vector3.UnitY), Is.Empty);
        }

        // Tree
        [Test]
        public void Tree_StaysShallowAndTight()
        {
            var tree = new SimplexTree3D<int>();
            var nodes = Enumerable.Range(0, 1024).Select(_ => new SimplexTree3D<int>.Node()).ToArray();
            for (var i = 0; i < nodes.Length; i++) Place(nodes[i], i);

            for (var i = 0; i < 512; i++)
            {
                tree.Remove(nodes[i]);
                Place(nodes[i], 1024 + i);
            }
            Assert.That(nodes.Max(GetDepth), Is.LessThanOrEqualTo(20));

            for (var i = 256; i < 512; i++) tree.Remove(nodes[i]);
            var boxes = new List<SimplexBounds3D>();
            var left = tree.Find(box => { boxes.Add(box); return true; }).ToArray();

            Assert.That(left, Is.EquivalentTo(nodes.Where((_, i) => i < 256 || i >= 512)));
            Assert.That(left.Max(GetDepth), Is.LessThanOrEqualTo(20));
            Assert.That((boxes[0].Min.X, boxes[0].Max.X), Is.EqualTo((512d, 1279d)));

            void Place(SimplexTree3D<int>.Node node, int x)
            {
                node.Bounds = new SimplexBounds3D(new Simplex3D(new Vector3(x, 0f, 0f)));
                tree.Add(node);
            }

            static int GetDepth(SimplexTree3D<int>.Node node)
            {
                var depth = 0;
                for (var parent = node.Parent; parent != null; parent = parent.Parent) depth++;
                return depth;
            }
        }

        // Comparison with calculations that go over everything
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void Searches_FindTheSameAsGoingOverEverything(int seed)
        {
            var random = new Random(seed);
            var world = new SimplexWorld3D<int>();
            var shapes = new SortedDictionary<int, Simplex3D>();

            for (int step = 0; step < 1500; step++)
            {
                // Set adds and changes, and most of what is removed comes back later.
                var item = random.Next(300);
                if (random.Next(4) == 0) Assert.That(world.Remove(item), Is.EqualTo(shapes.Remove(item)));
                else world.Set(item, shapes[item] = CreateShape(random, 10f, 3f));

                if (step % 10 == 0) Compare();
            }

            void Compare()
            {
                Assert.That(world.Count, Is.EqualTo(shapes.Count));
                var (from, to, radius) = (GetPosition(random, 10f), GetPosition(random, 10f), random.NextSingle() * 4f);

                var near = shapes.Where(pair => pair.Value.GetDistance(from) <= radius).Select(pair => pair.Key);
                Assert.That(world.OverlapSphere(from, radius), Is.EquivalentTo(near));

                // The distance from a line segment is at most the one from any place on it.
                var capsule = world.OverlapCapsule(from, to, radius).ToHashSet();
                foreach (var (item, shape) in shapes)
                {
                    var distance = GetSampledDistance(shape, from, to);
                    if (distance <= radius) Assert.That(capsule, Does.Contain(item));
                    if (distance > radius + 0.01f) Assert.That(capsule, Does.Not.Contain(item));
                }

                var hits = shapes.Where(pair => IsCut(pair.Value, from, to)).Select(pair => pair.Key);
                var found = world.Raycast(from, to - from, Vector3.Distance(from, to));
                Assert.That(found.Select(hit => hit.Item), Is.EquivalentTo(hits));
                Assert.That(found.Select(hit => hit.Distance), Is.Ordered);

                var pairs = shapes.SelectMany(pair => shapes
                    .Where(other => other.Key > pair.Key && Crosses(pair.Value, other.Value))
                    .Select(other => (pair.Key, other.Key)));
                var crossings = world.FindCrossings();
                Assert.That(crossings.Select(pair => Sort(pair.First, pair.Second)), Is.EquivalentTo(pairs));
                foreach (var pair in crossings) AssertCrossing(shapes[pair.First], shapes[pair.Second], pair.Crossing);
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        public void Box_FindsTheSameAsItsSides(int seed)
        {
            var random = new Random(seed);

            for (int i = 0; i < 3000; i++)
            {
                var shape = CreateShape(random, 3f, 3f);
                var world = new SimplexWorld3D<int>();
                world.Set(0, shape);
                var center = GetPosition(random, 2f);
                var size = Vector3.Abs(GetPosition(random, 3f)) + new Vector3(0.5f);
                var rotation = Quaternion.CreateFromYawPitchRoll(
                    random.NextSingle() * 6f, random.NextSingle() * 6f, random.NextSingle() * 6f);

                Assert.That(world.OverlapBox(center, rotation, size).Count == 1,
                    Is.EqualTo(ReachesInto(shape, center, rotation, size)), $"{i}");
            }

            // A shape reaches into a box with a corner in it, or where its sides or those of the box pass through.
            static bool ReachesInto(Simplex3D shape, Vector3 center, Quaternion rotation, Vector3 size)
            {
                var corners = Enumerable.Range(0, 8).Select(index => center + Vector3.Transform(size * new Vector3(
                    (index & 1) - 0.5f, ((index >> 1) & 1) - 0.5f, ((index >> 2) & 1) - 0.5f), rotation)).ToArray();
                var own = new[] { shape.A, shape.B, shape.C };
                var inverse = Quaternion.Conjugate(rotation);
                if (own.Any(corner => IsIn(Vector3.Transform(corner - center, inverse)))) return true;

                var sides = new[] { (shape.A, shape.B), (shape.B, shape.C), (shape.C, shape.A) };
                var quads = new[]
                {
                    (0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5),
                };
                var halves = quads.SelectMany(quad => new[]
                {
                    new Simplex3D(corners[quad.Item1], corners[quad.Item2], corners[quad.Item3]),
                    new Simplex3D(corners[quad.Item1], corners[quad.Item3], corners[quad.Item4]),
                });
                if (halves.Any(half => sides.Any(side => IsCut(half, side.Item1, side.Item2)))) return true;

                return Enumerable.Range(0, 8).Any(index => new[] { 1, 2, 4 }.Any(bit =>
                    (index & bit) == 0 && IsCut(shape, corners[index], corners[index | bit])));

                bool IsIn(Vector3 offset) => MathF.Abs(offset.X) <= size.X / 2f
                    && MathF.Abs(offset.Y) <= size.Y / 2f && MathF.Abs(offset.Z) <= size.Z / 2f;
            }
        }

        // Support
        private static Simplex3D CreateShape(Random random, float range, float size)
        {
            var origin = GetPosition(random, range);
            var count = random.Next(5);
            if (count == 0) return new Simplex3D(origin);
            if (count == 1) return new Simplex3D(origin, origin + GetPosition(random, size));
            return new Simplex3D(origin, origin + GetPosition(random, size), origin + GetPosition(random, size));
        }

        private static Vector3 GetPosition(Random random, float range) => new Vector3(
            random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 2f * range;

        private static (int, int) Sort(int a, int b) => (Math.Min(a, b), Math.Max(a, b));

        // The distance to a line segment has one lowest place, so the range around it can be narrowed down.
        private static float GetSampledDistance(Simplex3D shape, Vector3 from, Vector3 to)
        {
            var (low, high) = (0f, 1f);

            for (int i = 0; i < 40; i++)
            {
                var (first, second) = (low + (high - low) / 3f, high - (high - low) / 3f);
                if (Get(first) < Get(second)) high = second;
                else low = first;
            }

            return Get((low + high) / 2f);

            float Get(float rate) => shape.GetDistance(Vector3.Lerp(from, to, rate));
        }

        // By the signs of the volumes the line segment makes with the corners.
        private static bool IsCut(Simplex3D shape, Vector3 from, Vector3 to)
        {
            if (shape.Count < 3) return false;
            var isAbove = GetVolume(from, shape.A, shape.B, shape.C) > 0d;
            if (isAbove == GetVolume(to, shape.A, shape.B, shape.C) > 0d) return false;

            var first = GetVolume(from, to, shape.A, shape.B) > 0d;
            return first == GetVolume(from, to, shape.B, shape.C) > 0d
                && first == GetVolume(from, to, shape.C, shape.A) > 0d;

            static double GetVolume(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                var (x1, y1, z1) = ((double)b.X - a.X, (double)b.Y - a.Y, (double)b.Z - a.Z);
                var (x2, y2, z2) = ((double)c.X - a.X, (double)c.Y - a.Y, (double)c.Z - a.Z);
                var (x3, y3, z3) = ((double)d.X - a.X, (double)d.Y - a.Y, (double)d.Z - a.Z);
                return x1 * (y2 * z3 - z2 * y3) - y1 * (x2 * z3 - z2 * x3) + z1 * (x2 * y3 - y2 * x3);
            }
        }

        // Two triangles in general positions cross where a side of one cuts the other.
        private static bool Crosses(Simplex3D first, Simplex3D second)
        {
            if (first.Count < 3 || second.Count < 3) return false;
            return HasCut(first, second) || HasCut(second, first);

            static bool HasCut(Simplex3D shape, Simplex3D other) =>
                IsCut(shape, other.A, other.B) || IsCut(shape, other.B, other.C) || IsCut(shape, other.C, other.A);
        }

        private static void AssertCrossing(Simplex3D first, Simplex3D second, SimplexCrossing3D crossing)
        {
            foreach (var end in new[] { crossing.From, crossing.To })
            {
                Assert.That(first.GetDistance(end), Is.LessThan(1e-4f));
                Assert.That(second.GetDistance(end), Is.LessThan(1e-4f));
            }

            // Moving by a little more than the depth takes the first one out.
            var way = crossing.Normal * (crossing.Depth + 1e-3f);
            Assert.That(crossing.Normal.Length(), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(new Simplex3D(first.A + way, first.B + way, first.C + way).TryCross(second, out _), Is.False);
        }

        private static void AssertEnds(SimplexCrossing3D crossing, Vector3 first, Vector3 second)
        {
            var isTurned = Vector3.Distance(crossing.From, first) > Vector3.Distance(crossing.To, first);
            var (from, to) = isTurned ? (crossing.To, crossing.From) : (crossing.From, crossing.To);
            Assert.That(Vector3.Distance(from, first), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(to, second), Is.LessThan(1e-5f));
        }
    }
}
