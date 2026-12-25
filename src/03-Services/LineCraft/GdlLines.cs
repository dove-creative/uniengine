using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// Lines that are what names mean in an editor of GDL: one line, or several ones that follow each other. The points
    /// that are attached to them are points of the Line, too. The Line stays the same object whatever the texts do with
    /// the name, and changes once when all of a text is done. It has no length while the name means anything else.
    /// </summary>
    public class GdlLines : IReadOnlyList<(string Name, Line Line)>, IDisposable
    {
        // Front
        public int Count => _entries.Count;
        public (string Name, Line Line) this[int index] => (_entries[index].Name, _entries[index].Line);

        // Property
        public bool IsDisposed { get; private set; }

        // Internal --------------------
        private readonly List<Entry> _entries = new();
        private Func<string, IReadOnlyList<ISegmentView>> _findWay;
        private Func<IReadOnlySegment, IEnumerable<object>> _findAttached;
        private Action _stop;
        private bool _isUpdating;

        private class Entry
        {
            public string Name;
            public Line Line;
            // What the name means now.
            public Route Route;
            public Dictionary<ISegmentPin, PinnedPoint> Points = new();
        }


        // Content --------------------
        // Construction
        /// <exception cref="ArgumentException">A name does not mean such lines now.</exception>
        public GdlLines(GdlEditor<Vector3> editor, params string[] names) =>
            Follow<Vector3, Quaternion>(editor, names, route => new Line(route));

        /// <summary>
        /// The lines of a plane lie on the ground.
        /// </summary>
        /// <exception cref="ArgumentException">A name does not mean such lines now.</exception>
        public GdlLines(GdlEditor<Vector2> editor, params string[] names) =>
            Follow<Vector2, float>(editor, names, route => new Line(route));

        private void Follow<TPosition, TRotation>(
            GdlEditor<TPosition> editor, string[] names, Func<Route<TPosition, TRotation>, Line> createLine)
        {
            if (editor == null) throw new ArgumentNullException(nameof(editor));
            if (names == null) throw new ArgumentNullException(nameof(names));
            if (names.Distinct().Count() != names.Length)
                throw new ArgumentException("A name can be there only once.", nameof(names));
            foreach (var name in names)
            {
                if (editor.FindWay(name).Count > 0) continue;
                throw new ArgumentException($"'{name}' is neither a line nor lines that go on.", nameof(names));
            }

            _findWay = editor.FindWay;
            _findAttached = segment => editor.FindAttached((IReadOnlySegment<TPosition>)segment);
            foreach (var name in names)
            {
                var route = new Route<TPosition, TRotation>();
                var line = createLine(route);
                line.IsWaiting = () => _isUpdating || editor.IsEditing;
                _entries.Add(new Entry { Name = name, Line = line, Route = route });
            }

            editor.Changed += Update;
            _stop = () => editor.Changed -= Update;
            Update();
        }

        // Query
        public Line this[string name] => _entries.Find(entry => entry.Name == name)?.Line
            ?? throw new ArgumentException($"There is no line '{name}'.", nameof(name));

        public IEnumerator<(string Name, Line Line)> GetEnumerator() =>
            _entries.Select(entry => (entry.Name, entry.Line)).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        // Update --------------------
        // All of the lines are at their places before the first one tells of it.
        private void Update()
        {
            _isUpdating = true;
            try
            {
                foreach (var entry in _entries.Where(entry => !entry.Line.IsDisposed)) Update(entry);
            }
            finally
            {
                _isUpdating = false;
            }

            foreach (var entry in _entries) entry.Line.Refresh();
        }

        private void Update(Entry entry)
        {
            var (way, route) = (_findWay(entry.Name), entry.Route);
            if (!way.Select(view => (view.Source, view.IsForward))
                .SequenceEqual(route.Views.Select(view => (view.Source, view.IsForward))))
            {
                route.Clear();
                foreach (var view in way) route.Append(view);
            }

            // A Hold has a pin of its own.
            var pins = way.SelectMany(view => _findAttached(view.Source))
                .Select(point => point as ISegmentPin ?? (ISegmentPin)((IHold)point).Anchor).ToArray();
            foreach (var pin in entry.Points.Keys.Except(pins).ToArray())
            {
                entry.Points[pin].Dispose();
                entry.Points.Remove(pin);
            }

            foreach (var pin in pins.Where(pin => !entry.Points.ContainsKey(pin)))
                entry.Points.Add(pin, entry.Line.AddPoint(pin));
        }

        // Lifetime
        /// <summary>
        /// Ends the Lines, and every Structure that has one as its axis. What is in the editor stays.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;

            IsDisposed = true;
            _stop();
            foreach (var entry in _entries)
            {
                entry.Line.Dispose();
                entry.Route.Dispose();
            }
        }
    }
}
