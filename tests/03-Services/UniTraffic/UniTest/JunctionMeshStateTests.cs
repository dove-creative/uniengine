using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using Place = BlackThunder.UniEngine.Tests.JunctionScene.Place;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("UniTraffic")]
    public class JunctionMeshStateTests
    {
        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomJunctions(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(
                _ => new[] { "Add", "Remove", "Road", "Turn", "Marks" },
                history => new Run().Verify(history)), seed);

        // Whatever roads meet, their lanes are linked without a way that crosses another one from the same road, and
        // the meshes lie where the numbers of the roads say.
        private class Run
        {
            private const float MinGap = 45f;
            private const float MaxGap = 280f;
            private readonly List<Place> _places = new();
            private readonly HashSet<(char From, char To)> _guides = new();
            private (char From, char To)? _through;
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

                using var scene = new JunctionScene(_places);
                var (junction, arms) = (scene.Junction, scene.Arms);
                if (_through is { } through) junction.Through = (arms[through.From], arms[through.To]);
                foreach (var (from, to) in _guides) junction.AddGuide(arms[from], arms[to]);
                junction.ConnectLanes();
                CheckLinks(junction);
                scene.Build();
                using var box = new CenterBox(new Model(), scene.Lines);

                // The roads turn one after another, without passing each other.
                foreach (var place in _places.OrderBy(_ => _random.Next()).ToArray())
                {
                    Turn(place);
                    scene.Move(place.Name, place.Angle, place.Distance);
                }
                foreach (var place in _places)
                    scene.Move(place.Name, place.Angle, GetMinDistance(place) + 6f * _random.NextSingle());
                scene.Check(2f, 0.07f);

                // The box has the same corners as one that is made there, which can start at another side.
                using var lines = new JunctionLines(junction, scene.Roads.Values.Reverse().ToArray());
                using var other = new CenterBox(new Model(), lines);
                CheckCorners(box, other);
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
                else if (action == "Marks" && place != other && !_guides.Remove((place.Name, other.Name)))
                    _guides.Add((place.Name, other.Name));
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
                place.HasZone = place.Out > 1 && _random.Next(4) == 0 && !IsThrough(place);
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
                _guides.RemoveWhere(guide => guide.From == place.Name || guide.To == place.Name);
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
            // Every corner is at a corner of the other one.
            private static void CheckCorners(CenterBox box, CenterBox other)
            {
                var (corners, others) = (GetCorners(box), GetCorners(other));
                foreach (var corner in corners)
                    Assert.That(others.Min(each => Vector3.Distance(each, corner)), Is.LessThan(1e-3f), $"{corner}");
                foreach (var corner in others)
                    Assert.That(corners.Min(each => Vector3.Distance(each, corner)), Is.LessThan(1e-3f), $"{corner}");

                static Vector3[] GetCorners(CenterBox box) => box.Structure.Blueprint.BaseLines[0].Path.Stops
                    .Skip(1).SkipLast(1).Select(stop => stop.Position).ToArray();
            }

            private static void CheckLinks(Junction junction)
            {
                foreach (var arm in junction.Arms)
                {
                    var links = junction.Links.Where(link => link.FromArm == arm).Select(link => (
                        From: IndexOf(arm.Inbound, link.From), To: IndexOf(link.ToArm.Outbound, link.To), link.ToArm,
                        Turn: Modulo(link.ToArm.Angle - arm.Angle))).ToArray();
                    foreach (var (one, other) in links.SelectMany(one => links.Select(other => (one, other))))
                    {
                        if (one.From > other.From) continue;
                        if (one.From < other.From) Assert.That(one.Turn, Is.LessThanOrEqualTo(other.Turn));
                        if (one.From < other.From && one.ToArm == other.ToArm)
                            Assert.That(one.To, Is.LessThanOrEqualTo(other.To));
                    }

                    // Every lane goes somewhere, as long as there is a lane to go to.
                    var isOpen = junction.Arms.Any(other => other != arm && other.Outbound.Count > 0);
                    Assert.That(links.Select(link => link.From).Distinct().Count(),
                        Is.EqualTo(isOpen ? arm.Inbound.Count : 0));
                    Assert.That(links.All(link => link.ToArm != arm && link.From >= 0 && link.To >= 0));
                }

                static int IndexOf(IReadOnlyList<Piece> lanes, Piece lane) => lanes.ToList().IndexOf(lane);
            }
        }
    }
}
