using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.JunctionFixture;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class JunctionStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomJunctions(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => new[] { "Add", "Remove", "Road", "Turn", "Marks" },
                history => new Run().Verify(history)), seed);

        // Whatever roads meet, their lanes are connected without one that crosses another one from the same road, and
        // the Design lies where the numbers of the roads say.
        private class Run
        {
            private const float MinGap = 45f;
            private const float MaxGap = 280f;
            private readonly List<Place> _places = new();
            private (char From, char To)? _through;
            private int _marks;
            private Random _random = new(0);


            public Run()
            {
                foreach (var (name, angle) in new[] { ('A', 10f), ('B', 130f), ('C', 250f) })
                    _places.Add(CreatePlace(name, angle));
            }

            public void Verify(string[] history)
            {
                for (int step = 0; step < history.Length; step++)
                {
                    _random = new Random(step * 7919 + history[step].Sum(letter => letter));
                    Change(history[step]);
                }
                // The numbers of the roads change only before they are made.
                foreach (var place in _places) place.Distance = GetMinDistance(place) + 6f * _random.NextSingle();

                var scene = new JunctionScene(_places, _through);
                CheckLanes(scene);
                foreach (var lane in scene.Junction.Lanes.ToArray())
                    if (_random.Next(6) < _marks) scene.Junction.AddGuide(lane);

                // The roads turn one after another, without passing each other.
                foreach (var place in _places.OrderBy(_ => _random.Next()).ToArray())
                {
                    Turn(place);
                    scene.Move(place.Name, place.Angle, place.Distance);
                }
                foreach (var place in _places)
                    scene.Move(place.Name, place.Angle, GetMinDistance(place) + 6f * _random.NextSingle());
                CheckGround(scene);
                TrafficFixture.CheckWithoutGaps(scene.Designs);

                // The same as one that is made there.
                scene.Junction.HasBox = true;
                scene.Designs.Update();
                CheckLikeNew(scene);
            }

            // Changes --------------------
            private void Change(string action)
            {
                var place = _places[_random.Next(_places.Count)];
                var other = _places[_random.Next(_places.Count)];

                if (action == "Add") Add();
                else if (action == "Remove" && _places.Count > 2) Remove(place);
                else if (action == "Road") SetRoad(place);
                else if (action == "Turn") Turn(place);
                else if (action == "Marks" && _random.Next(3) == 0) SetThrough(place, other);
                else if (action == "Marks") _marks = _random.Next(4);
            }

            private Place CreatePlace(char name, float angle)
            {
                var place = new Place { Name = name, Angle = angle };
                SetRoad(place);
                return place;
            }

            private void SetRoad(Place place)
            {
                (place.Shoulder, place.IsReversed) = (_random.Next(3) * 0.75f, _random.Next(2) == 0);
                do (place.In, place.Out) = (_random.Next(4), _random.Next(4));
                while (place.In + place.Out is 0 or 6);
                // The hatching needs a lane on its other side.
                place.HasZone = place is { In: > 0, Out: > 1 } && _random.Next(4) == 0 && !IsThrough(place);
            }

            // In the middle of the widest gap.
            private void Add()
            {
                if (_places.Count == 5) return;
                var place = _places.OrderByDescending(GetGap).First();
                if (GetGap(place) < 2f * MinGap) return;

                var name = "ABCDE".First(letter => _places.All(each => each.Name != letter));
                _places.Add(CreatePlace(name, place.Angle + GetGap(place) / 2f));
            }

            private void Remove(Place place)
            {
                _places.Remove(place);
                if (_places.Any(each => GetGap(each) > MaxGap))
                {
                    _places.Add(place);
                    return;
                }

                if (IsThrough(place)) _through = null;
            }

            private void SetThrough(Place place, Place other) =>
                _through = place == other || place.HasZone || other.HasZone ? null : (place.Name, other.Name);

            private bool IsThrough(Place place) =>
                _through is { } through && (through.From == place.Name || through.To == place.Name);

            // To a random place between its neighbors.
            private void Turn(Place place)
            {
                var gap = GetGap(place);
                var before = _places.Where(each => each != place).Min(each => Modulo(place.Angle - each.Angle));
                var (low, high) = (
                    Math.Max(MinGap - before, gap - MaxGap), Math.Min(gap - MinGap, MaxGap - before));
                if (low < high) place.Angle += low + (high - low) * _random.NextSingle();
            }

            // Angles --------------------
            // To the next road, counterclockwise.
            private float GetGap(Place place) =>
                _places.Where(each => each != place).Min(each => Modulo(each.Angle - place.Angle));

            // Far enough from the middle for the outer lines of the neighbors to meet before it, with some room to
            // turn.
            private float GetMinDistance(Place place)
            {
                var (half, distance) = (place.Half + place.Shoulder, 5f);

                foreach (var other in _places.Where(each => each != place))
                {
                    var angle = Math.Abs(Modulo(other.Angle - place.Angle + 180f) - 180f);
                    if (angle > 150f) continue;
                    var (sine, cosine) = MathF.SinCos(angle * MathF.PI / 180f);
                    distance = Math.Max(distance, (other.Half + other.Shoulder + half * cosine) / sine);
                }

                return distance + 4f;
            }

            private static float Modulo(float angle) => (angle % 360f + 360f) % 360f;

            // Checks --------------------
            private static void CheckGround(JunctionScene scene)
            {
                var places = scene.SortPlaces();
                if (places.Length == 0)
                {
                    Assert.That(scene.Design, Is.Null);
                    return;
                }

                // The drawing knows nothing about a way back beside a road without a lane to the others.
                var gaps = places.Select((place, i) => Modulo(places[(i + 1) % places.Length].Angle - place.Angle));
                if (gaps.Max() <= MaxGap) scene.Check(2f, 0.07f);
            }

            private static void CheckLikeNew(JunctionScene scene)
            {
                var designs = new DesignManager();
                foreach (var end in scene.Ends.Values.Reverse()) designs.Add(end.Avenue);
                designs.Add(scene.Junction);
                designs.Update();

                foreach (var design in scene.Designs.Designs)
                {
                    var other = design == scene.Design
                        ? designs.GetDesign(scene.Junction)
                        : designs.GetDesign(scene.Ends.Values.Single(end =>
                            scene.Designs.GetDesign(end.Avenue) == design).Avenue);
                    Assert.That(other.Lines.Select(line => line.Material),
                        Is.EqualTo(design.Lines.Select(line => line.Material)));
                    foreach (var (one, line) in design.Lines.Zip(other.Lines))
                        Assert.That(line.Path.GetPoints(), Is.EqualTo(one.Path.GetPoints()));
                    foreach (var (one, area) in design.Pavement.Zip(other.Pavement))
                        Assert.That(area.Outline.SelectMany(segment => segment.Hinges),
                            Is.EqualTo(one.Outline.SelectMany(segment => segment.Hinges)));
                }
            }

            private static void CheckLanes(JunctionScene scene)
            {
                var lanes = scene.Junction.Lanes.Select(lane => Read(lane, scene.Ends)).ToArray();

                foreach (var (name, end) in scene.Ends)
                {
                    var own = lanes.Where(lane => lane.From == name).Select(lane => (
                        From: lane.In, Name: lane.To, To: lane.Out,
                        Turn: Modulo(scene.Ends[lane.To].Angle - end.Angle))).ToArray();
                    foreach (var (one, other) in own.SelectMany(one => own.Select(other => (one, other))))
                    {
                        if (one.From >= other.From) continue;
                        Assert.That(one.Turn, Is.LessThanOrEqualTo(other.Turn));
                        if (one.Name == other.Name) Assert.That(one.To, Is.LessThanOrEqualTo(other.To));
                    }

                    // Every lane goes somewhere, as long as there is a lane to go to.
                    var isOpen = scene.Ends.Any(other => other.Key != name && other.Value.Outbound.Count > 0);
                    Assert.That(own.Select(lane => lane.From).Distinct().Count(),
                        Is.EqualTo(isOpen ? end.Inbound.Count : 0));
                    Assert.That(own.All(lane => lane.Name != name));
                }
            }
        }
    }
}
