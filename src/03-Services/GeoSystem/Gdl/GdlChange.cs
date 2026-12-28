using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // What one text does. Every object is remembered as it was before its first change, so that all of the text can be
    // taken back, whether a sentence of it fails or it is undone later.
    internal class GdlChange<TPosition>
    {
        // Front --------------------
        public GdlNetwork<TPosition> Network { get; }
        // The sentences as they were run, with a name for everything that they are about.
        public IReadOnlyList<string> Log => _log;
        public IEnumerable<object> Added => _created.Except(_dropped);
        public IEnumerable<object> Removed => _dropped.Except(_created);
        public IReadOnlyCollection<object> Touched => _before.Keys;
        // Where the sentence stands that is run now. Clicks are not from a text and have no place.
        public SentenceToken Token { get; private set; }
        // Called when the change was undone.
        public Action TakenBack { get; }

        // Internal --------------------
        // What was made here has no state before.
        private readonly Dictionary<object, GdlState<TPosition>> _before = new();
        private readonly Dictionary<string, IReadOnlyList<object>> _namesBefore = new();
        private readonly List<object> _created = new();
        private readonly List<object> _dropped = new();
        private readonly List<string> _log = new();
        // Names that things got by themselves although they are not in the sentence that is run now.
        private readonly List<string> _partNames = new();
        // Empty as long as the text is not complete.
        private readonly Dictionary<object, GdlState<TPosition>> _after = new();

        private delegate bool Factory<T>(out T made);


        // Content --------------------
        // Construction
        public GdlChange(GdlNetwork<TPosition> network, Action takenBack) =>
            (Network, TakenBack) = (network, takenBack);

        public void Run(GdlSentence<TPosition> sentence)
        {
            Token = sentence.Token;
            _partNames.Clear();
            sentence.Run(this);
            if (Network.Space != null) _log.Add(sentence.Write(Network.Space) + WriteParts());
        }

        // Nobody could speak of the parts without knowing their names.
        private string WriteParts()
        {
            const int maximum = 8;
            if (_partNames.Count == 0) return "";

            var names = _partNames.Count <= maximum
                ? _partNames
                : _partNames.Take(maximum - 1).Append("...").Append(_partNames[_partNames.Count - 1]);
            return $"  -- {string.Join(", ", names)}";
        }

        public GdlException Fail(string message) => Fail(Token, message);
        public GdlException Fail(GdlTerm term, string message) => Fail(term.Token, message);
        public GdlException Fail(SentenceToken token, string message) => new(message, token.Line, token.Column);

        // Things --------------------
        public IReadOnlyList<object> Find(IEnumerable<GdlTerm> terms) => terms.SelectMany(Find).Distinct().ToArray();

        public IReadOnlyList<object> Find(GdlTerm term)
        {
            var things = term.Name == null ? FindUnnamed(term) : Network.Find(term.Name);
            if (things.Count == 0)
            {
                throw Fail(term, term.Name == null ? "Nothing is selected."
                    : Network.GetMeaning(term.Name) == null ? $"Nothing has the name '{term.Name}'."
                    : $"Nothing is left of '{term.Name}'.");
            }

            if (term.Part == null) return things;
            if (things.Count != 1 || things[0] is not IReadOnlySegment<TPosition> line)
                throw Fail(term, $"Only a line has {term.Part}, and this is {Describe(things)}.");

            return new[] { FindPart(term, line) };
        }

        private object FindPart(GdlTerm term, IReadOnlySegment<TPosition> line)
        {
            if (term.Part != GdlTerm.Handles)
            {
                return (term.Part == GdlTerm.From ? line.From : line.To) as INode<TPosition>
                    ?? throw Fail(term, "The line has no point at this end.");
            }

            var handle = new GdlHandle<TPosition>(line, term.Index);
            return handle.Find() != null ? handle : throw Fail(term, $"The line has no handle {term.Index}.");
        }

        // What is selected or clicked is written into the log by its name.
        private IReadOnlyList<object> FindUnnamed(GdlTerm term)
        {
            var things = term.Clicked != null ? new[] { term.Clicked() }
                : Network.Selection?.Invoke()?.Where(thing => thing != null && !Network.IsGone(thing)).Distinct()
                    .ToArray() ?? Array.Empty<object>();

            foreach (var thing in things)
            {
                // It was still there when it was clicked.
                if (Network.IsGone(thing))
                    throw new InvalidOperationException("A factory disposed an endpoint during creation.");
                if (thing is not (INode<TPosition> or IReadOnlySegment<TPosition> or ControlHandle<TPosition>)
                    && Network.Space?.FindValueKind(thing) == null)
                    throw Fail(term, $"The selection has a {thing.GetType().Name}, which is no point, line or handle.");
            }

            if (Network.Space != null) term.FoundNames = things.Select(GetName).ToArray();
            return things;
        }

        // What can be edited. A value is only there to be named and used.
        public IReadOnlyList<object> FindParts(IReadOnlyList<GdlTerm> terms)
        {
            var things = Find(terms);
            return things.Select(Network.Space.FindValueKind).FirstOrDefault(kind => kind != null) is { } found
                ? throw Fail(
                    terms[0], $"A {found.Name} is no part of the network, so it can neither move nor be dropped.")
                : things;
        }

        public object FindValue(GdlTerm term, GdlValueKind kind)
        {
            var things = Find(term);
            return things.Count == 1 && kind.Includes(things[0])
                ? things[0]
                : throw Fail(term, $"{term} is {Describe(things)}, not a {kind.Name}.");
        }

        public IReadOnlySegment<TPosition> FindLine(GdlTerm term) => FindOne<IReadOnlySegment<TPosition>>(term, "line");
        public INode<TPosition> FindPoint(GdlTerm term) => FindOne<INode<TPosition>>(term, "point");

        private T FindOne<T>(GdlTerm term, string expected) where T : class
        {
            var things = Find(term);
            return things.Count == 1 && things[0] is T found
                ? found
                : throw Fail(term, $"{term} is {Describe(things)}, not a {expected}.");
        }

        // Several things are called by their names, because whoever reads it has to choose one of them.
        public string Describe(IReadOnlyList<object> things)
        {
            if (things.Count > 1)
            {
                var names = things.Select(Network.GetName).ToArray();
                return things.Count > 5 || names.Contains(null)
                    ? $"{things.Count} things"
                    : $"{string.Join(", ", names.SkipLast(1))} and {names[^1]}";
            }

            return $"a {Network.Space.GetKindName(things[0])}";
        }

        // Names --------------------
        // Without a given name, a thing gets one that is still free. Returns the name that it has then.
        public string SetName(string name, object thing)
        {
            if (Network.Space == null) return null;
            name ??= Network.CreateName(thing);
            SetName(name, new[] { thing });

            return name;
        }

        // Gives a name to what a sentence has made. Several things get names of their own as well.
        public string SetNewName(string name, IReadOnlyList<object> things)
        {
            if (things.Count == 1) return SetName(name, things[0]);

            SetName(name, things);
            NameParts(things);
            return name;
        }

        public void NameParts(IEnumerable<object> things)
        {
            foreach (var thing in things) _partNames.Add(SetName(null, thing));
        }

        public void SetName(string name, IReadOnlyList<object> things)
        {
            var before = Network.GetMeaning(name);
            if (!_namesBefore.ContainsKey(name)) _namesBefore.Add(name, before);
            Network.SetMeaning(name, things);
            if (before == null || before.Count != 1) return;

            // Whatever loses its only name gets another one. Otherwise the log could not speak of it any more.
            var loser = before[0];
            if (loser is GdlHandle<TPosition> || Network.Space.FindValueKind(loser) != null || Network.IsGone(loser)
                || Network.GetName(loser) != null) return;
            _log.Add($"DEFINE {SetName(null, loser)} AS {name}");
        }

        // The name of something that is there. What was made without GDL gets its first one here.
        public string GetName(object thing)
        {
            if (Network.GetName(thing) is { } known) return known;

            var name = SetName(null, thing);
            if (Network.Space.FindValueKind(thing) is { } kind)
            {
                _log.Add($"DEFINE {kind.Name} {name} AS {kind.Write(thing)}");
                return name;
            }

            var place = thing is IReadOnlySegment<TPosition> line
                ? $"{WritePlace(line.From)} to {WritePlace(line.To)}"
                : WritePlace(thing);
            _log.Add($"DEFINE {name} AS {GdlTerm.Selected}  -- {place}");
            return name;

            string WritePlace(object target) =>
                target is IPositioned<TPosition> positioned ? Network.Space.Write(positioned.Position) : "nothing";
        }

        // Making --------------------
        public INode<TPosition> CreatePoint(Detection<TPosition> detection) => Create(
            (out INode<TPosition> made) => Network.NodeFactory(detection, out made),
            "No point can be made there.",
            "The node factory must return a live new node on success.");

        // Without a side the point lies on the line.
        public INode<TPosition> AttachPoint(
            IReadOnlySegment<TPosition> line, Location location, float? side = null)
        {
            var point = Create(
                (out INode<TPosition> made) => side is { } beside
                    ? Network.Space.TryAttachPoint(line, location, beside, out made)
                    : Network.Space.TryAttachPoint(line, location, out made),
                "No point can be attached there.",
                "The space must return a live new point on success.");
            if (GdlNetwork<TPosition>.GetPin(point)?.AnchorSegment != line)
                throw new InvalidOperationException("The space must attach the point to the line.");

            Network.AddAttached(point);
            return point;
        }

        // Without a kind it is an ordinary line.
        public IReadOnlySegment<TPosition> CreateLine(
            INode<TPosition> from, INode<TPosition> to, GdlLineKind<TPosition> kind = null, object value = null)
        {
            const string rule = "The factory must return a live segment connecting the requested endpoints.";
            var line = Create(
                (out IReadOnlySegment<TPosition> made) => kind != null
                    ? kind.TryCreateLine(from, to, value, out made)
                    : Network.SegmentFactory(from, to, out made),
                "No line can be made there.",
                rule);
            if (line.From != from || line.To != to) throw new InvalidOperationException(rule);
            if (from.IsDisposed || to.IsDisposed)
                throw new InvalidOperationException("A factory disposed an endpoint during creation.");

            return line;
        }

        // Whatever comes out belongs to this change, also when it is refused or something is thrown.
        private T Create<T>(Factory<T> factory, string refusal, string rule) where T : class, ILifecycleSubject
        {
            T made = null;
            bool isMade;
            try
            {
                isMade = factory(out made);
            }
            finally
            {
                if (made != null && _before.TryAdd(made, null)) _created.Add(made);
            }

            if (!isMade) throw Fail(refusal);
            return made is { IsDisposed: false } ? made : throw new InvalidOperationException(rule);
        }

        // Changing --------------------
        private void Remember(object target)
        {
            if (!_before.ContainsKey(target)) _before.Add(target, new GdlState<TPosition>(target));
        }

        public void Move(IMovable<TPosition> target, TPosition position)
        {
            Remember(target);
            target.Position = position;
        }

        // The point takes the place of the one that is at the end now.
        public void Connect(NavSegment line, ConnectionSide side, INavNode point)
        {
            Disconnect(line, side);
            Remember(line);
            Remember(point);
            line.ConnectNode(side, point);
        }

        public void Disconnect(NavSegment line, ConnectionSide side)
        {
            var point = side == ConnectionSide.From ? line.From : line.To;
            if (point == null) return;

            Remember(line);
            Remember(point);
            line.DisconnectNode(side);
        }

        public void SetShape(IShapedSegment<TPosition> line, ShaperEntry<TPosition> entry)
        {
            Remember(line);
            line.ShaperEntry = entry;
        }

        public void Attach(ISegmentPin pin, IReadOnlySegment<TPosition> line, Location location)
        {
            Remember(pin);
            pin.Connect(line, location);
        }

        // Puts an ordinary point in the place of one that is attached to a line. It takes over the lines and the names.
        public INode<TPosition> Release(INode<TPosition> attached, TPosition place)
        {
            var point = CreatePoint(new Detection<TPosition>(place));
            foreach (NavSegment line in ((INavNode)attached).Segments.ToArray())
                Connect(line, line.From == attached ? ConnectionSide.From : ConnectionSide.To, point);
            Drop(attached);
            Rename(attached, point);

            return point;
        }

        // Puts a line with another value in the place of one of a kind, between the same points. It takes over the
        // shape, the names and the points that are attached.
        public void Replace(
            GdlTerm term, IReadOnlySegment<TPosition> line, GdlLineKind<TPosition> kind, object value)
        {
            if (line.From is not INode<TPosition> from || line.To is not INode<TPosition> to)
                throw Fail(term, $"{Network.GetName(line) ?? term.ToString()} has no point at one of its ends.");

            var made = CreateLine(from, to, kind, value);
            Network.Space.CopySettings(line, made);
            var entry = (line as IShapedSegment<TPosition>)?.ShaperEntry;
            if (entry != null) SetShape((IShapedSegment<TPosition>)made, Copy(entry));
            kind.Replace(line, made);
            foreach (var pin in Network.FindAttached(line).Select(GdlNetwork<TPosition>.GetPin))
                Attach(pin, made, pin.Location);
            Drop(line);
            Rename(line, made);
            for (int i = 0; i < (entry?.Handles.Count ?? 0); i++)
            {
                var handle = new GdlHandle<TPosition>(line, i);
                Rename(handle, handle.MoveTo(made));
            }
        }

        // The names of something mean something else from now on.
        private void Rename(object thing, object other)
        {
            foreach (var name in Network.FindNames(thing).ToArray())
                SetName(name, Network.GetMeaning(name).Select(each => Equals(each, thing) ? other : each).ToArray());
        }

        // With handles of its own, so that the line which has the first one can come back.
        private ShaperEntry<TPosition> Copy(ShaperEntry<TPosition> entry)
        {
            var copy = entry.Shaper.CreateEntry();
            foreach (var (name, value) in entry.Values) copy.Values[name] = value;
            foreach (var handle in entry.Handles) copy.Handles.Add(Network.Space.CreateHandle(handle.Position));
            return copy;
        }

        // Dropping --------------------
        // Only the thing itself. The lines of a point stay and lose this end.
        public void Drop(object thing)
        {
            GeoLock.ThrowIfLocked(thing);
            Remember(thing);
            _dropped.Add(thing);
            Network.SetDropped(thing, true);

            if (thing is NavNode point)
            {
                foreach (NavSegment each in point.Segments.ToArray())
                    Disconnect(each, each.From == point ? ConnectionSide.From : ConnectionSide.To);
            }

            if (thing is not NavSegment line) return;
            Disconnect(line, ConnectionSide.From);
            Disconnect(line, ConnectionSide.To);
        }

        // Together with what cannot be there without it: the lines of a point, and the points attached to a line.
        public void DropAll(object thing)
        {
            var pending = new Queue<object>();
            pending.Enqueue(thing);

            while (pending.Count > 0)
            {
                var next = pending.Dequeue();
                if (Network.IsGone(next)) continue;

                var hanging = next is INavNode point ? point.Segments : Network.FindAttached(next).Cast<object>();
                foreach (var each in hanging) pending.Enqueue(each);
                Drop(next);
            }
        }

        // Ending --------------------
        // Remembers how everything is now, so that it shows later whether someone else has changed it.
        public void Complete()
        {
            foreach (var target in _before.Keys) _after.Add(target, new GdlState<TPosition>(target));
        }

        public bool CanTakeBack() =>
            _after.All(each => each.Value.HoldsStill(isGoing: _before[each.Key] == null))
            // A line that is about to go would take the points of others with it.
            && Network.FindAttached().All(point => _before.ContainsKey(point)
                || !_before.TryGetValue(GdlNetwork<TPosition>.GetPin(point).AnchorSegment, out var state)
                || state != null);

        // Everything is tried, whatever fails on the way. The cause is why it has to be taken back. What was made here
        // is only out of the network then, and stays until EndCreated.
        public void TakeBack(Exception cause = null)
        {
            var errors = new List<Exception>();
            var states = _before.Where(each => each.Value != null).ToArray();
            foreach (var (_, state) in states) Try(state.Disconnect);
            foreach (var (target, state) in states)
                Try(() => state.Restore(_after.TryGetValue(target, out var after) ? after : null));
            foreach (var line in _created.OfType<INavSegment>()) Try(line.ClearNodes);
            foreach (var (_, state) in states) Try(state.Connect);
            foreach (var (_, state) in states) Try(state.Sort);

            foreach (var thing in _dropped) Network.SetDropped(thing, false);
            foreach (var thing in _created) Network.SetDropped(thing, true);
            foreach (var (name, things) in _namesBefore) Network.SetMeaning(name, things);
            if (errors.Count > 0) throw new AggregateException(cause == null ? errors : errors.Prepend(cause));

            void Try(Action action)
            {
                try { action(); }
                catch (Exception error) { errors.Add(error); }
            }
        }

        // What was dropped cannot come back any more. Lines let go of their points first.
        public void EndDropped() => End(_dropped.OrderBy(thing => thing is INavNode));

        // Only after everything was taken back.
        public void EndCreated() => End(_created.AsEnumerable().Reverse());

        private void End(IEnumerable<object> things)
        {
            var errors = new List<Exception>();

            foreach (var thing in things)
            {
                try
                {
                    (thing as IDisposable)?.Dispose();
                    Network.SetDropped(thing, false);
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
            }

            if (errors.Count > 0) throw new AggregateException(errors);
        }
    }
}
