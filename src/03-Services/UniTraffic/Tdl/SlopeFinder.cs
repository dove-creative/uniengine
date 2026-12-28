using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.UniTraffic
{
    // Finds places where a road keeps the slope of one that is there, or turns from it by 45 degrees or a multiple of
    // that. Which roads count depends on what the hand has begun.
    internal class SlopeFinder
    {
        // Internal --------------------
        private readonly TdlManipulator _hand;
        private RoadNetwork Network => _hand.Editor.Network;

        // A place around which the way turns that is looked for.
        private readonly struct Pivot
        {
            // Front
            public readonly Vector2 Place;

            // Internal
            // Of length 1: how the way goes now, and how those lead away that are there besides.
            private readonly Vector2[] _own;
            private readonly Vector2[] _others;
            private readonly bool _isAlone;


            // Content
            // One that is alone can also turn from how it goes now, as long as there is nothing else to turn from.
            public Pivot(Vector2 place, IEnumerable<Vector2> own, IEnumerable<Vector2> others, bool isAlone = true)
            {
                (Place, _own, _others) = (place, Normalize(own), Normalize(others));
                _isAlone = isAlone && _others.Length == 0;
            }

            private static Vector2[] Normalize(IEnumerable<Vector2> ways) =>
                ways.Where(way => way != default).Select(Vector2.Normalize).ToArray();

            // Back over another road, or nearly so, nothing can go. The way that is there now does not have to ask.
            public IEnumerable<Vector2> FindWays()
            {
                var others = _others;
                return _own.Concat((_isAlone ? _own : others).SelectMany(Turn)
                    .Where(way => !others.Any(other => BrushJoin.IsNarrow(way, other))));
            }

            private static IEnumerable<Vector2> Turn(Vector2 way)
            {
                var slant = new Vector2(way.X - way.Y, way.X + way.Y) * MathF.Sqrt(0.5f);
                foreach (var each in new[] { way, slant })
                {
                    yield return each;
                    yield return new Vector2(-each.Y, each.X);
                    yield return -each;
                    yield return new Vector2(each.Y, -each.X);
                }
            }
        }


        // Content --------------------
        public SlopeFinder(TdlManipulator hand) => _hand = hand;

        // The nearest one, or null when there is no road to keep to.
        public Vector2? Find(Vector2 place) => FindPivots()
            .SelectMany(pivot => pivot.FindWays().Select(way =>
                (Vector2?)(pivot.Place + way * MathF.Max(Vector2.Dot(place - pivot.Place, way), 0f))))
            .OrderBy(each => Vector2.Distance(each.Value, place)).FirstOrDefault();

        // Pivots --------------------
        private IEnumerable<Pivot> FindPivots() => _hand.Step switch
        {
            // Several roads glide along the one that is held.
            TdlStep.Move when _hand.Mover.Dragged.Count == 1 || _hand.HoldsSelected => FindMoved(_hand.Mover.Held),
            TdlStep.ModifySpine => FindBent(Network.FindRoad(_hand.Bent.Road), _hand.Bent.Before, _hand.Bent.Index),
            TdlStep.DrawSpine or TdlStep.SelectLanes when _hand.Next is { Start: var start } =>
                new[] { FindNext(start) },
            _ => Enumerable.Empty<Pivot>(),
        };

        // The next road goes on from others, and the end of a curve is seen from its bend.
        private Pivot FindNext(Vector2 start)
        {
            if (_hand.Bend is { } bend) return new Pivot(bend, Array.Empty<Vector2>(), new[] { start - bend });
            return new Pivot(start, Array.Empty<Vector2>(), _hand.Brush.Creator.AnchorNode is { } anchor
                ? Network.FindWays(anchor) : Network.FindWaysAt(_hand.Lanes));
        }

        // A point is seen from the other ends of its roads, and a road glides along itself.
        private IEnumerable<Pivot> FindMoved(object thing)
        {
            var origin = _hand.Mover.Origin;
            if (thing is INode<Vector2> point)
                return Network.FindRoads(point).Select(each => FindFar(each.Road, each.Side, origin));
            if (Network.Find(thing as IReadOnlySegment<Vector2>) is not { Shape: var shape })
                return Array.Empty<Pivot>();

            return new[]
            {
                new Pivot(origin, new[] { shape.GetWay(SpineSide.Start), shape.GetWay(SpineSide.End) },
                    Array.Empty<Vector2>()),
            };
        }

        // A curve only turns with its point as far as the next handle.
        private Pivot FindFar(BrushRoad road, SpineSide side, Vector2 origin)
        {
            var (shape, isStart) = (road.Shape, side == SpineSide.Start);
            // From the point on.
            var places = shape.Handles.Prepend(shape.From).Append(shape.To).ToArray();
            if (!isStart) Array.Reverse(places);
            return new Pivot(places[1], new[] { origin - places[1] }, shape.IsStraight
                ? Network.FindWays((isStart ? road.To : road.From).Point, road) : new[] { places[2] - places[1] });
        }

        // A handle is seen from the ends that it lies beside. Without other roads there it only keeps the way from
        // before the drag.
        private IEnumerable<Pivot> FindBent(BrushRoad road, RoadShape shape, int index)
        {
            var (start, end) = (shape.GetWay(SpineSide.Start), -shape.GetWay(SpineSide.End));
            if (index == 0) yield return new Pivot(
                shape.From, new[] { start }, Network.FindWays(road.From.Point, road), isAlone: false);
            if (index >= shape.Handles.Count - 1) yield return new Pivot(
                shape.To, new[] { end }, Network.FindWays(road.To.Point, road), isAlone: false);
        }
    }
}
