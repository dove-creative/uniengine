using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem.Planar;
using BlackThunder.UniEngine.Core;
using NUnit.Framework;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemPlanar")]
    [Category("Segment")]
    public class ShapedSegmentTests
    {
        private class Bend : IDisposable
        {
            public Planar.Node From { get; } = new(Vector2.Zero);
            public Planar.Node To { get; } = new(new Vector2(3f, 4f));
            public Planar.ControlHandle Handle { get; } = new(new Vector2(3f, 0f));
            public Planar.Segment Segment { get; }


            public Bend(float target = 100f)
            {
                var entry = new LegShaper().CreateEntry();
                entry.Values[ShaperValues.TargetSegmentLength] = target;
                entry.Handles.Add(Handle);
                Segment = new Planar.Segment(From, To, entry);
            }

            public void Dispose()
            {
                Segment.Dispose();
                Handle.Dispose();
                From.Dispose();
                To.Dispose();
            }
        }

        private class FailingShaper : IShaper<Vector2>
        {
            public bool TryShape(
                Vector2 from,
                Vector2 to,
                IReadOnlyDictionary<string, float> values,
                IReadOnlyList<Vector2> handles,
                ICollection<Vector2> positions)
            {
                positions.Add(from);
                throw new InvalidOperationException("Shape generation failed.");
            }
        }


        [Test]
        public void PublicContractsReadHingesButDoNotExposeTheirConstruction()
        {
            Assert.That(typeof(Hinge<Vector2, float>).IsVisible, Is.True);
            Assert.That(typeof(Hinge<Vector2, float>).GetProperties().Any(property => property.CanWrite), Is.False);
            Assert.That(typeof(IReadOnlySegment<Vector2, float>).GetProperty("Hinges"), Is.Not.Null);
            foreach (var type in new[] { typeof(Segment<Vector2, float>), typeof(Planar.Segment) })
                Assert.That(type.GetProperty("Hinges").CanWrite, Is.False);
        }

        [Test]
        public void AShaperOfTheUserPlacesTheHinges()
        {
            using var bend = new Bend(2f);
            var segment = bend.Segment;
            Assert.That(segment.Hinges.Select(hinge => hinge.Position), Is.EqualTo(new[]
            {
                Vector2.Zero, new Vector2(1.5f, 0f), new Vector2(3f, 0f),
                new Vector2(3f, 2f), new Vector2(3f, 4f),
            }));
            Assert.That(segment.Hinges.Select(hinge => hinge.Distance), Is.EqualTo(new[] { 0f, 1.5f, 3f, 5f, 7f }));
            Assert.That(segment.Hinges.Select(hinge => hinge.Rotation), Is.EqualTo(new[] { 0f, 0f, 90f, 90f, 90f }));
            Assert.That(segment.Length, Is.EqualTo(7f));
            Assert.That(segment.ShaperEntry.Handles.Single(), Is.SameAs(bend.Handle));
            Assert.That(segment.Hinges.Last().Distance, Is.EqualTo(segment.Length));
            Assert.Throws<NotSupportedException>(() => ((IList<Hinge<Vector2, float>>)segment.Hinges).Clear());
        }

        [TestCase(true, 0f, 0f, 0f, 0f)]
        [TestCase(true, 2f, 2f, 0f, 0f)]
        [TestCase(true, 3f, 3f, 0f, 90f)]
        [TestCase(true, 5f, 3f, 2f, 90f)]
        [TestCase(true, 7f, 3f, 4f, 90f)]
        [TestCase(false, 0f, 3f, 4f, 270f)]
        [TestCase(false, 2f, 3f, 2f, 270f)]
        [TestCase(false, 4f, 3f, 0f, 180f)]
        [TestCase(false, 5f, 2f, 0f, 180f)]
        [TestCase(false, 7f, 0f, 0f, 180f)]
        public void QueriesChooseTheOutgoingLegInEachTravelDirection(
            bool forward, float distance, float x, float y, float rotation)
        {
            using var bend = new Bend();
            var point = new Vector2(x, y);
            var location = new Location(distance, isForward: forward);
            PlanarGeoSystemTests.AssertPose(bend.Segment, location, point, rotation);
            PlanarGeoSystemTests.AssertPose(bend.Segment,
                new Location(distance / 7f, LocationKind.Rate, forward), point, rotation);
            IReadOnlySegment<Vector2, float> generic = bend.Segment;
            Assert.That(generic.TryGetTransform(location, out var position, out var angle), Is.True);
            Assert.That(position, Is.EqualTo(point));
            Assert.That(angle, Is.EqualTo(rotation));
        }

        [Test]
        public void QueriesKeepBoundsToleranceFailureOutputsAndLifetimeContracts()
        {
            using var bend = new Bend();
            var segment = bend.Segment;
            foreach (var distance in new[] { -1f, 8f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                Assert.That(segment.TryGetTransform(new Location(distance), out var position, out var angle), Is.False);
                Assert.That(position, Is.EqualTo(Vector2.Zero));
                Assert.That(angle, Is.Zero);
            }
            PlanarGeoSystemTests.AssertPose(segment, new Location(-0.000005f), Vector2.Zero, 0f);
            Assert.That(segment.TryGetPosition(new Location(-0.000005f), out _, 0f), Is.False);
            Assert.Throws<ArgumentOutOfRangeException>(() => segment.TryGetPosition(default, out _, -1f));
            segment.Epsilon = 7f;
            Assert.That(segment.TryGetPosition(default, out _), Is.False);
            Assert.That(segment.TryGetPosition(default, out _, 0f), Is.True);
            segment.Dispose();
            Assert.Throws<ObjectDisposedException>(() => segment.TryGetPosition(default, out _));
            Assert.Throws<ObjectDisposedException>(() => segment.ShaperEntry = new LegShaper().CreateEntry());
            Assert.That(segment.ShaperEntry, Is.Null);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void InvalidTargetLengthIsRejectedBeforeMutation(float value)
        {
            using var bend = new Bend();
            var updates = 0;
            bend.Segment.EventHub.Connect(new object()).OnUpdated(_ => updates++);
            Assert.Throws<ArgumentOutOfRangeException>(
                () => bend.Segment.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = value);
            Assert.That(bend.Segment.ShaperEntry.Values[ShaperValues.TargetSegmentLength], Is.EqualTo(100f));
            Assert.That(bend.Segment.Length, Is.EqualTo(7f));
            Assert.That(updates, Is.Zero);
        }

        [Test]
        public void EveryDictionaryMutationUpdatesShapeAndNoOpsStaySilent()
        {
            using var bend = new Bend();
            var segment = bend.Segment;
            var hinges = segment.Hinges;
            var updates = 0;
            segment.EventHub.Connect(new object()).OnUpdated(flags =>
            {
                Assert.That(flags, Is.EqualTo((int)GeoEvents.Shape));
                Assert.That(segment.Hinges.Last().Distance, Is.EqualTo(segment.Length));
                updates++;
            });
            segment.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 2f;
            Assert.That(hinges.Count, Is.EqualTo(5));
            segment.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 2f;
            Assert.That(segment.ShaperEntry.Values.Remove("missing"), Is.False);
            var collection = (ICollection<KeyValuePair<string, float>>)segment.ShaperEntry.Values;
            Assert.That(collection.Remove(new KeyValuePair<string, float>(ShaperValues.TargetSegmentLength, 3f)),
                Is.False);
            Assert.That(updates, Is.EqualTo(1));
            Assert.That(collection.Remove(new KeyValuePair<string, float>(ShaperValues.TargetSegmentLength, 2f)),
                Is.True);
            Assert.That(hinges.Count, Is.EqualTo(8));
            collection.Add(new KeyValuePair<string, float>(ShaperValues.TargetSegmentLength, 100f));
            Assert.That(hinges.Count, Is.EqualTo(3));
            Assert.Throws<ArgumentException>(
                () => segment.ShaperEntry.Values.Add(ShaperValues.TargetSegmentLength, 1f));
            segment.ShaperEntry.Values.Clear();
            segment.ShaperEntry.Values.Clear();
            Assert.That(hinges.Count, Is.EqualTo(8));
            Assert.That(updates, Is.EqualTo(4));
        }

        [Test]
        public void HandleEditsPublishCompletedStateAndKeepAbsoluteCoordinates()
        {
            using var bend = new Bend();
            var segment = bend.Segment;
            var updates = 0;
            segment.EventHub.Connect(new object()).OnUpdated(_ =>
            {
                Assert.That(segment.Hinges.First().Position, Is.EqualTo(bend.From.Position));
                Assert.That(segment.Hinges.Last().Position, Is.EqualTo(bend.To.Position));
                Assert.That(segment.Hinges.Any(hinge => hinge.Position == bend.Handle.Position), Is.True);
                updates++;
            });
            bend.Handle.Position = new Vector2(0f, 4f);
            bend.Handle.Position = new Vector2(0f, 4f);
            segment.ShaperEntry.Handles[0] = bend.Handle;
            segment.ShaperEntry = segment.ShaperEntry;
            Assert.That(updates, Is.EqualTo(1));
            bend.From.Position = new Vector2(-3f, 0f);
            Assert.That(bend.Handle.Position, Is.EqualTo(new Vector2(0f, 4f)));
            Assert.That(segment.Length, Is.EqualTo(8f));
            Assert.That(updates, Is.EqualTo(2));
        }

        [Test]
        public void SharedAndRepeatedHandlesUseOneSubscriptionPerSegment()
        {
            using var bend = new Bend();
            using var other = new Planar.Segment(bend.From, bend.To, new LegShaper().CreateEntry());
            bend.Segment.ShaperEntry.Handles.Add(bend.Handle);
            other.ShaperEntry.Handles.Add(bend.Handle);
            var hub = (EventHub<int>)bend.Handle.EventHub;
            Assert.That(hub.ConnectionCount, Is.EqualTo(2));
            bend.Handle.Position = new Vector2(0f, 4f);
            Assert.That(bend.Segment.Length, Is.EqualTo(7f));
            Assert.That(other.Length, Is.EqualTo(7f).Within(0.00001f));
            bend.Segment.ShaperEntry.Handles.RemoveAt(0);
            Assert.That(hub.ConnectionCount, Is.EqualTo(2));
            using var replacement = new Planar.ControlHandle(new Vector2(3f, 0f));
            bend.Segment.ShaperEntry.Handles[0] = replacement;
            Assert.That(hub.ConnectionCount, Is.EqualTo(1));
            bend.Handle.Position = new Vector2(0f, 3f);
            Assert.That(bend.Segment.Hinges[1].Position, Is.EqualTo(replacement.Position));
            other.Dispose();
            Assert.That(hub.ConnectionCount, Is.Zero);
            Assert.That(bend.Handle.IsDisposed, Is.False);
            bend.Segment.ShaperEntry.Handles.Clear();
            Assert.That(((EventHub<int>)replacement.EventHub).ConnectionCount, Is.Zero);
        }

        [Test]
        public void DisposedHandleInvalidatesOnlyItsUsersAndRemovalRecovers()
        {
            using var bend = new Bend();
            bend.Handle.Dispose();
            Assert.That(bend.Segment.IsDisposed, Is.False);
            Assert.That(bend.Segment.Hinges, Is.Empty);
            Assert.That(bend.Segment.Length, Is.Zero);
            Assert.That(bend.Segment.TryGetPosition(default, out _), Is.False);
            bend.Segment.ShaperEntry.Handles.Remove(bend.Handle);
            Assert.That(bend.Segment.Length, Is.EqualTo(5f));
            Assert.Throws<ArgumentException>(() => bend.Segment.ShaperEntry.Handles.Add(bend.Handle));
            Assert.Throws<ArgumentNullException>(() => bend.Segment.ShaperEntry.Handles.Add(null));
            Assert.Throws<ObjectDisposedException>(() => bend.Handle.Position = Vector2.Zero);
        }

        [Test]
        public void ConsecutiveDuplicatesAndZeroLengthRecoverWithoutRemovingHandles()
        {
            using var from = new Planar.Node();
            using var to = new Planar.Node();
            using var handle = new Planar.ControlHandle();
            using var segment = new Planar.Segment(from, to, new LegShaper().CreateEntry());
            segment.ShaperEntry.Handles.Add(handle);
            segment.ShaperEntry.Handles.Add(handle);
            Assert.That(segment.Hinges, Is.Empty);
            handle.Position = Vector2.UnitX;
            Assert.That(segment.Hinges.Select(hinge => hinge.Position),
                Is.EqualTo(new[] { Vector2.Zero, Vector2.UnitX, Vector2.Zero }));
            Assert.That(segment.Length, Is.EqualTo(2f));
            Assert.That(segment.ShaperEntry.Handles.Count, Is.EqualTo(2));
            segment.DisconnectNode(to);
            Assert.That(segment.Hinges, Is.Empty);
            segment.ConnectNode(ConnectionSide.To, to);
            Assert.That(segment.Length, Is.EqualTo(2f));
        }

        [Test]
        public void HandleValidationRejectsNonFinitePlanarPositionsAndInvalidatesGenericInput()
        {
            using var bend = new Bend();
            Assert.Throws<ArgumentOutOfRangeException>(
                () => bend.Handle.Position = new Vector2(float.NaN, 0f));
            Assert.That(bend.Handle.Position, Is.EqualTo(new Vector2(3f, 0f)));
            using var generic = new ControlHandle<Vector2>(Vector2.One);
            bend.Segment.ShaperEntry.Handles[0] = generic;
            generic.Position = new Vector2(float.PositiveInfinity, 0f);
            Assert.That(bend.Segment.Hinges, Is.Empty);
            generic.Position = new Vector2(3f, 0f);
            Assert.That(bend.Segment.Length, Is.EqualTo(7f));
        }

        [TestCase(2)]
        [TestCase(3)]
        public void BezierDegreeControlsInputCountAndKnownCurveSamples(int degree)
        {
            using var from = new Planar.Node();
            using var to = new Planar.Node(new Vector2(4f, 0f));
            IShaper<Vector2> shaper = degree == 2 ? new QuadraticBezierShaper() : new CubicBezierShaper();
            using var segment = new Planar.Segment(from, to, shaper.CreateEntry());
            using var first = new Planar.ControlHandle(degree == 2 ? new Vector2(2f, 4f) : new Vector2(0f, 4f));
            using var second = new Planar.ControlHandle(new Vector2(4f, 4f));
            segment.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.125f;
            Assert.That(segment.Hinges, Is.Empty);
            segment.ShaperEntry.Handles.Add(first);
            if (degree == 3)
            {
                Assert.That(segment.Hinges, Is.Empty);
                segment.ShaperEntry.Handles.Add(second);
            }
            var middle = new Vector2(2f, degree == 2 ? 2f : 3f);
            Assert.That(segment.Hinges.Any(hinge => hinge.Position == middle), Is.True);
            Assert.That(segment.Hinges.First().Position, Is.EqualTo(from.Position));
            Assert.That(segment.Hinges.Last().Position, Is.EqualTo(to.Position));
            Assert.That(segment.Hinges.Last().Rotation, Is.EqualTo(segment.Hinges[segment.Hinges.Count - 2].Rotation));
            for (int i = 1; i < segment.Hinges.Count; i++)
                Assert.That(Vector2.Distance(segment.Hinges[i - 1].Position, segment.Hinges[i].Position),
                    Is.LessThanOrEqualTo(0.12501f));

            double referenceLength = 0;
            var previous = Vector2.Zero;
            for (int step = 1; step <= 10000; step++)
            {
                var t = step / 10000d;
                var u = 1d - t;
                var point = degree == 2
                    ? new Vector2((float)(4d * t), (float)(8d * t * u))
                    : new Vector2((float)(12d * u * t * t + 4d * t * t * t), (float)(12d * t * u));
                referenceLength += Vector2.Distance(previous, point);
                previous = point;
            }
            Assert.That(segment.Length, Is.EqualTo(referenceLength).Within(0.003d));
            Assert.That(segment.TryGetPosition(new Location(0.5f, LocationKind.Rate), out var half), Is.True);
            Assert.That(Vector2.Distance(half, middle), Is.LessThan(0.00001f));
            var count = segment.Hinges.Count;
            segment.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.0625f;
            Assert.That(segment.Hinges.Count, Is.GreaterThan(count));
            segment.ShaperEntry.Handles.Add(first);
            Assert.That(segment.Hinges, Is.Empty);
            segment.ShaperEntry.Handles.RemoveAt(segment.ShaperEntry.Handles.Count - 1);
            Assert.That(segment.Hinges.Count, Is.GreaterThan(count));
        }

        // Entries --------------------
        [Test]
        public void ASegmentIsStraightWithoutAnEntry()
        {
            using var bend = new Bend(0.5f);
            var (segment, entry) = (bend.Segment, bend.Segment.ShaperEntry);
            var hinges = segment.Hinges;
            var updates = 0;
            segment.EventHub.Connect(new object()).OnUpdated(_ => updates++);

            segment.ShaperEntry = null;
            Assert.That(hinges.Select(hinge => (hinge.Position, hinge.Distance)),
                Is.EqualTo(new[] { (Vector2.Zero, 0f), (new Vector2(3f, 4f), 5f) }));
            Assert.That(segment.Length, Is.EqualTo(5f));
            bend.Handle.Position = new Vector2(0f, 4f);
            Assert.That(updates, Is.EqualTo(1));

            segment.ShaperEntry = entry;
            Assert.That(segment.Length, Is.EqualTo(7f).Within(0.00001f));
            Assert.That(segment.Hinges, Is.SameAs(hinges));
            Assert.That(updates, Is.EqualTo(2));
        }

        [Test]
        public void EachSegmentNeedsAnEntryOfItsOwn()
        {
            using var bend = new Bend();
            using var other = new Planar.Segment(bend.From, bend.To);
            var entry = bend.Segment.ShaperEntry;

            Assert.Throws<InvalidOperationException>(() => other.ShaperEntry = entry);
            Assert.Throws<InvalidOperationException>(() => new Planar.Segment(bend.From, bend.To, entry));
            Assert.That(other.ShaperEntry, Is.Null);
            Assert.That(other.Length, Is.EqualTo(5f));
            Assert.That(bend.Segment.ShaperEntry, Is.SameAs(entry));
            Assert.That(bend.From.Segments, Is.EqualTo(new[] { bend.Segment, other }));

            bend.Segment.ShaperEntry = null;
            other.ShaperEntry = entry;
            bend.Handle.Position = new Vector2(0f, 4f);
            Assert.That((bend.Segment.Length, other.Hinges[1].Position), Is.EqualTo((5f, new Vector2(0f, 4f))));

            other.Dispose();
            bend.Segment.ShaperEntry = entry;
            Assert.That(bend.Segment.Length, Is.EqualTo(7f));
        }

        [Test]
        public void AnEntryChangesOnlyItsOwnSegmentUnderACommonShaper()
        {
            var shaper = new QuadraticBezierShaper();
            using var from = new Planar.Node();
            using var to = new Planar.Node(new Vector2(4f, 0f));
            using var handle = new Planar.ControlHandle(new Vector2(2f, 4f));
            using var first = new Planar.Segment(from, to, shaper.CreateEntry());
            using var second = new Planar.Segment(from, to, shaper.CreateEntry());
            foreach (var segment in new[] { first, second }) segment.ShaperEntry.Handles.Add(handle);
            Assert.That(first.ShaperEntry.Shaper, Is.SameAs(second.ShaperEntry.Shaper));

            var (count, updates) = (second.Hinges.Count, 0);
            second.EventHub.Connect(new object()).OnUpdated(_ => updates++);
            first.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.125f;
            Assert.That(first.Hinges.Count, Is.GreaterThan(count));
            Assert.That((second.Hinges.Count, second.ShaperEntry.Values.Count, updates), Is.EqualTo((count, 0, 0)));

            first.ShaperEntry.Handles.Clear();
            Assert.That(first.Hinges, Is.Empty);
            Assert.That((second.Hinges.Count, updates), Is.EqualTo((count, 0)));
        }

        [Test]
        public void AnEntryIsEditableWithoutASegmentAndFollowsNothing()
        {
            using var bend = new Bend();
            var entry = bend.Segment.ShaperEntry;
            var hub = (EventHub<int>)bend.Handle.EventHub;
            Assert.That(hub.ConnectionCount, Is.EqualTo(1));

            bend.Segment.IsLocked = true;
            Assert.Throws<InvalidOperationException>(() => entry.Values.Clear());
            Assert.Throws<InvalidOperationException>(() => entry.Handles.Clear());
            bend.Segment.IsLocked = false;

            bend.Segment.ShaperEntry = null;
            Assert.That(hub.ConnectionCount, Is.Zero);
            entry.Values[ShaperValues.TargetSegmentLength] = 2f;
            entry.Handles.Add(bend.Handle);
            Assert.That((hub.ConnectionCount, bend.Segment.Length), Is.EqualTo((0, 5f)));
            Assert.Throws<ArgumentOutOfRangeException>(() => entry.Values[ShaperValues.TargetSegmentLength] = 0f);
            Assert.Throws<ArgumentNullException>(() => entry.Handles.Add(null));

            bend.Segment.ShaperEntry = entry;
            Assert.That((hub.ConnectionCount, bend.Segment.Hinges.Count), Is.EqualTo((1, 5)));
        }

        [Test]
        public void AnEntryHasNoShapeWhileAHandleOfItIsDisposed()
        {
            using var bend = new Bend();
            var entry = bend.Segment.ShaperEntry;
            bend.Segment.ShaperEntry = null;
            bend.Handle.Dispose();

            bend.Segment.ShaperEntry = entry;
            Assert.That(bend.Segment.ShaperEntry, Is.SameAs(entry));
            Assert.That(bend.Segment.Hinges, Is.Empty);
            entry.Handles.Clear();
            Assert.That(bend.Segment.Length, Is.EqualTo(5f));
        }

        [Test]
        public void EntriesOfOtherShapersCanReplaceEachOther()
        {
            using var bend = new Bend(0.5f);
            var (segment, entry) = (bend.Segment, bend.Segment.ShaperEntry);
            segment.ShaperEntry = CreateEntry(new CubicBezierShaper());
            Assert.That(segment.Hinges, Is.Empty);
            segment.ShaperEntry = CreateEntry(new QuadraticBezierShaper());
            Assert.That(segment.Hinges, Is.Not.Empty);
            segment.ShaperEntry = entry;
            Assert.That(segment.Length, Is.EqualTo(7f).Within(0.00001f));
            Assert.That(entry.Handles.Single(), Is.SameAs(bend.Handle));
            Assert.Throws<ArgumentNullException>(() => ((IShaper<Vector2>)null).CreateEntry());

            ShaperEntry<Vector2> CreateEntry(IShaper<Vector2> shaper)
            {
                var created = shaper.CreateEntry();
                created.Handles.Add(bend.Handle);
                return created;
            }
        }

        // Shapers and what reads the shape --------------------
        [TestCase(0)]
        [TestCase(2)]
        [TestCase(3)]
        public void UnrepresentableSubdivisionFailsWithoutPublishingPartialPositions(int degree)
        {
            IShaper<Vector2> shaper = degree == 0 ? new LegShaper()
                : degree == 2 ? new QuadraticBezierShaper() : new CubicBezierShaper();
            var values = new Dictionary<string, float> { [ShaperValues.TargetSegmentLength] = float.Epsilon };
            var handles = degree == 3 ? new[] { new Vector2(0f, 4f), new Vector2(4f, 4f) }
                : new[] { new Vector2(2f, 4f) };
            var positions = new List<Vector2> { new Vector2(-1f, -1f) };
            Assert.That(shaper.TryShape(Vector2.Zero, new Vector2(4f, 0f), values, handles, positions), Is.False);
            Assert.That(positions, Is.EqualTo(new[] { new Vector2(-1f, -1f) }));
            using var bend = new Bend();
            bend.Segment.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = float.Epsilon;
            Assert.That(bend.Segment.Hinges, Is.Empty);
            bend.Segment.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 1f;
            Assert.That(bend.Segment.Length, Is.EqualTo(7f));
        }

        [Test]
        public void PinClipRouteAndPathfindingConsumeUpdatedPolyGeometry()
        {
            using var bend = new Bend();
            using var start = new SegmentPin(bend.Segment, new Location(0.25f, LocationKind.Rate));
            using var end = new SegmentPin(bend.Segment, new Location(0.75f, LocationKind.Rate));
            using var clip = new Clip(start, end);
            using var route = new Route();
            route.Append(new SegmentView(clip));
            bend.Handle.Position = new Vector2(0f, 4f);
            Assert.That(start.Position, Is.EqualTo(new Vector2(0f, 1.75f)));
            Assert.That(end.Position, Is.EqualTo(new Vector2(1.25f, 4f)));
            Assert.That(clip.Length, Is.EqualTo(3.5f));
            Assert.That(route.Length, Is.EqualTo(3.5f));
            PlanarGeoSystemTests.AssertPose(route, default, start.Position, 90f);
            bend.To.Position = new Vector2(6f, 4f);
            Assert.That(start.Position, Is.EqualTo(new Vector2(0f, 2.5f)));
            Assert.That(end.Position, Is.EqualTo(new Vector2(3.5f, 4f)));
            Assert.That(route.Length, Is.EqualTo(5f));
            using var journey = new Route();
            journey.ConnectNode(ConnectionSide.From, bend.From);
            journey.ConnectNode(ConnectionSide.To, bend.To);
            Assert.That(journey.Views.Single().Source, Is.SameAs(bend.Segment));
            Assert.That(journey.Length, Is.EqualTo(10f));
            bend.Segment.Dispose();
            Assert.That(start.IsDisposed && clip.IsDisposed && route.IsDisposed && journey.IsDisposed, Is.True);
            Assert.That(bend.Handle.IsDisposed || bend.From.IsDisposed || bend.To.IsDisposed, Is.False);
        }

        [Test]
        public void CommonAndPlanarContractsRetainConnectionsAndRejectCycles()
        {
            using var bend = new Bend();
            IReadOnlySegment<Vector2, float> generic = bend.Segment;
            Assert.That(generic.From, Is.SameAs(bend.From));
            Assert.That(((IReadOnlyNavSegment)generic).To, Is.SameAs(bend.To));
            Assert.That(bend.From.Segments.Single(), Is.SameAs(bend.Segment));
            using var pin = new SegmentPin(bend.Segment);
            bend.Segment.DisconnectNode(bend.To);
            Assert.Throws<ArgumentException>(() => bend.Segment.ConnectNode(ConnectionSide.To, pin));
            using var foreign = new Node<Vector2>(Vector2.One);
            Assert.Throws<ArgumentException>(() => bend.Segment.ConnectNode(ConnectionSide.To, foreign));
            Assert.That(bend.Segment.To, Is.Null);
        }

        [Test]
        public void ClipsAndRoutesAreOnlyRead()
        {
            foreach (var type in new[] { typeof(Clip), typeof(Route) })
            {
                Assert.That(typeof(IReadOnlySegment<Vector2, float>).IsAssignableFrom(type), Is.True);
                Assert.That(typeof(Segment<Vector2, float>).IsAssignableFrom(type), Is.False);
                Assert.That(type.GetProperty("ShaperEntry"), Is.Null);
            }
        }

        [Test]
        public void ObserverExceptionLeavesCompletedGeometryInPlace()
        {
            using var bend = new Bend();
            var listener = new object();
            bend.Segment.EventHub.Connect(listener).OnUpdated(_ => throw new InvalidOperationException("Observer"));
            Assert.Throws<InvalidOperationException>(() => bend.Handle.Position = new Vector2(0f, 4f));
            Assert.That(bend.Segment.Hinges[1].Position, Is.EqualTo(new Vector2(0f, 4f)));
            Assert.That(bend.Segment.Length, Is.EqualTo(7f));
            bend.Segment.EventHub.Disconnect(listener);
        }

        [Test]
        public void CustomShaperFailureInvalidatesDependentsAndReplacementRecovers()
        {
            using var bend = new Bend();
            var entry = bend.Segment.ShaperEntry;
            using var pin = new SegmentPin(bend.Segment, new Location(1f));
            var updates = 0;
            bend.Segment.EventHub.Connect(new object()).OnUpdated(_ => updates++);
            Assert.Throws<InvalidOperationException>(
                () => bend.Segment.ShaperEntry = new FailingShaper().CreateEntry());
            Assert.That(bend.Segment.Hinges, Is.Empty);
            Assert.That(bend.Segment.Length, Is.Zero);
            Assert.That(pin.IsValid, Is.False);
            Assert.That(updates, Is.EqualTo(1));
            bend.Segment.ShaperEntry = entry;
            Assert.That(pin.IsValid, Is.True);
            Assert.That(bend.Segment.Length, Is.EqualTo(7f));
            Assert.That(updates, Is.EqualTo(2));
        }
    }
}
