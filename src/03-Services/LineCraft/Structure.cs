using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// Bars along one to three axes. A bar runs along one axis from end to end, and the marks and ends of the other
    /// axes say where the bars stand. The structure follows its axes and does not own them.
    /// </summary>
    public class Structure : IDisposable
    {
        // Front
        public Model Model { get; }
        /// <summary>
        /// The first axis is at its own place. The others count from their start, which is put on the first one.
        /// </summary>
        public IReadOnlyList<Axis> Axes { get; }
        public bool IsDisposed { get; private set; }

        // Internal
        private readonly Dictionary<Axis, List<Bar>> _bars;
        private bool _isUpdating;

        // Where an axis has a mark, from its start, and its direction there.
        private readonly struct Place
        {
            public Vector3 Offset { get; }
            public Vector3 Along { get; }

            public Place(Vector3 offset, Vector3 along) => (Offset, Along) = (offset, along);
        }


        // Content --------------------
        // Construction
        public Structure(Model model, params Axis[] axes)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            if (axes == null) throw new ArgumentNullException(nameof(axes));
            if (axes.Length < 1 || axes.Length > 3)
                throw new ArgumentException("A structure has one to three axes.", nameof(axes));
            if (axes.Any(axis => axis == null || axis.IsDisposed) || axes.Distinct().Count() != axes.Length)
                throw new ArgumentException("The axes must exist and be different.", nameof(axes));
            if (model.IsDisposed) throw new ObjectDisposedException(nameof(Model));

            Axes = Array.AsReadOnly(axes.ToArray());
            _bars = axes.ToDictionary(axis => axis, _ => new List<Bar>());
            Update();

            model.EventHub.Connect(this).OnDisposing(Dispose);
            foreach (var axis in axes) axis.EventHub.Connect(this).OnUpdated(Update).OnDisposing(Dispose);
        }

        // Bars
        /// <summary>
        /// The bars along an axis, in the order of the marks of the other axes. They belong to the structure, which
        /// overwrites other changes of their shape.
        /// </summary>
        public IReadOnlyList<Element> GetBars(Axis axis)
        {
            if (axis == null) throw new ArgumentNullException(nameof(axis));
            return _bars.TryGetValue(axis, out var bars)
                ? bars.Select(bar => bar.Element).ToArray()
                : throw new ArgumentException("The axis is not a part of this structure.", nameof(axis));
        }

        private void Update()
        {
            if (_isUpdating) return;

            _isUpdating = true;
            // The scope of one bar keeps the Model from reporting each of them, so it has to be one that stays.
            IDisposable scope = null;
            var removed = new List<Bar>();

            try
            {
                // A Node can belong to several axes, and only the first of them has heard of it by now.
                foreach (var axis in Axes) axis.Refresh();

                var places = Axes.Select(GetPlaces).ToArray();
                var hasPlaces = places.All(each => each.Count > 0);

                for (int i = 0; i < Axes.Count; i++)
                {
                    var bars = _bars[Axes[i]];
                    var shapes = hasPlaces && Axes[i].Section != null
                        ? GetShapes(i, places).ToArray()
                        : Array.Empty<BarShape>();

                    for (int j = 0; j < shapes.Length; j++)
                    {
                        if (j == bars.Count) bars.Add(new Bar(Model.CreateElement()));
                        else if (bars[j].Element.IsDisposed) bars[j] = new Bar(Model.CreateElement());

                        scope ??= bars[j].Element.Edit();
                        bars[j].Update(shapes[j].Parts, Axes[i].Material);
                    }

                    removed.AddRange(bars.Skip(shapes.Length));
                    bars.RemoveRange(shapes.Length, bars.Count - shapes.Length);
                }

                foreach (var bar in removed) bar.Dispose();
            }
            finally
            {
                _isUpdating = false;
                scope?.Dispose();
            }
        }

        // Places --------------------
        private static List<Place> GetPlaces(Axis axis)
        {
            var points = axis.Points;
            var places = new List<Place>();

            for (int i = 0; i < points.Count; i++)
            {
                if (!points[i].IsMark) continue;

                var before = i > 0 ? GetAlong(i - 1) : GetAlong(i);
                var after = i < points.Count - 1 ? GetAlong(i) : before;
                var middle = before + after;
                places.Add(new Place(
                    points[i].Position - points[0].Position,
                    middle.LengthSquared() > 1e-8f ? Vector3.Normalize(middle) : after));
            }

            return places;

            Vector3 GetAlong(int index) => Vector3.Normalize(points[index + 1].Position - points[index].Position);
        }

        // One bar for every combination of places on the other axes.
        private IEnumerable<BarShape> GetShapes(int index, IReadOnlyList<Place>[] places)
        {
            var axis = Axes[index];
            var combinations = new List<int[]> { new int[Axes.Count] };

            for (int i = 0; i < Axes.Count; i++)
            {
                if (i == index) continue;
                var other = i;
                combinations = combinations.SelectMany(_ => Enumerable.Range(0, places[other].Count), (each, mark) =>
                {
                    var marks = each.ToArray();
                    marks[other] = mark;
                    return marks;
                }).ToList();
            }

            foreach (var marks in combinations)
            {
                var start = Axes[0].Points[0].Position - axis.Points[0].Position;
                for (int i = 0; i < Axes.Count; i++)
                    if (i != index) start += places[i][marks[i]].Offset;

                var points = axis.Points.Select(point =>
                    new AxisPoint(point.Position + start, point.Distance, point.IsMark, point.IsCorner)).ToArray();
                var first = marks.ToArray();
                var last = marks.ToArray();
                last[index] = places[index].Count - 1;

                yield return new BarShape(
                    points, axis.Section!, axis.Corner, GetFrame(index, first, places).X,
                    GetReach(index, first, places, -1f), GetReach(index, last, places, 1f));
            }
        }

        // How far the bars that cross this one reach out of its end. Going on to there closes the corner.
        private float GetReach(int index, int[] marks, IReadOnlyList<Place>[] places, float side)
        {
            var direction = places[index][marks[index]].Along * side;
            var reach = 0f;

            for (int i = 0; i < Axes.Count; i++)
                if (i != index && Axes[i].Section is { } section)
                    reach = Math.Max(reach, GetFrame(i, marks, places).GetRange(section, direction).Max);

            return reach;
        }

        // The first two axes span the front, and X points out of it. The third one is seen together with the first.
        private Frame GetFrame(int index, int[] marks, IReadOnlyList<Place>[] places)
        {
            var along = places[index][marks[index]].Along;
            var other = index == 0 ? 1 : 0;

            if (other < Axes.Count)
            {
                var beside = places[other][marks[other]].Along;
                var outward = index == 0 ? Vector3.Cross(beside, along) : Vector3.Cross(along, beside);
                if (outward.LengthSquared() > 1e-6f) return new Frame(along, outward);
            }

            // Without a second direction the section stands upright, and faces the front when the bar does as well.
            var upright = Vector3.Cross(Vector3.UnitY, along);
            return new Frame(along, upright.LengthSquared() > 1e-6f ? upright : -Vector3.UnitZ);
        }

        // Lifetime
        public void Dispose()
        {
            if (IsDisposed) return;

            IsDisposed = true;
            Model.EventHub.Disconnect(this);
            foreach (var axis in Axes) axis.EventHub.Disconnect(this);
            foreach (var bar in _bars.Values.SelectMany(bars => bars)) bar.Dispose();
            foreach (var bars in _bars.Values) bars.Clear();
        }
    }
}
