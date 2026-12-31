using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Has the Designs of some Avenues and Junctions. Edits only show after an Update, which designs again what has
    /// changed.
    /// </summary>
    public class DesignManager : IDisposable
    {
        // Front
        /// <summary>
        /// Everything that there is to see since the last Update. What has not changed is still the same Design.
        /// </summary>
        public IReadOnlyList<Design> Designs { get; private set; } = Array.Empty<Design>();

        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        // In the order in which they were added.
        private readonly List<AvenueDesigner> _avenues = new();
        private readonly List<JunctionDesigner> _junctions = new();
        // Avenues that go on into each other from end to end.
        private (AvenueDesigner One, AvenueDesigner Other)[] _links =
            Array.Empty<(AvenueDesigner One, AvenueDesigner Other)>();
        private readonly Dictionary<Design, HashSet<Design>> _neighbors = new();
        // Whether there are other Avenues or Junctions than at the last Update.
        private bool _hasOthers;


        // Content --------------------
        // Scheme
        public void Add(Avenue avenue)
        {
            if (avenue == null) throw new ArgumentNullException(nameof(avenue));
            if (avenue.IsDisposed) throw new ArgumentException("The Avenue is disposed.", nameof(avenue));
            if (Find(avenue) != null) throw new ArgumentException("The Avenue is there already.", nameof(avenue));
            _avenues.Add(new AvenueDesigner(avenue));
            _hasOthers = true;
        }

        public void Add(Junction junction)
        {
            if (junction == null) throw new ArgumentNullException(nameof(junction));
            if (junction.IsDisposed) throw new ArgumentException("The Junction is disposed.", nameof(junction));
            if (Find(junction) != null) throw new ArgumentException("The Junction is there already.", nameof(junction));
            _junctions.Add(new JunctionDesigner(junction));
            _hasOthers = true;
        }

        /// <summary>
        /// Takes an Avenue out. One that is disposed goes by itself.
        /// </summary>
        public void Remove(Avenue avenue)
        {
            if (avenue == null) throw new ArgumentNullException(nameof(avenue));
            _avenues.Remove(Find(avenue) ?? throw new ArgumentException("The Avenue is not there.", nameof(avenue)));
            _hasOthers = true;
        }

        /// <summary>
        /// Takes a Junction out. One that is disposed goes by itself.
        /// </summary>
        public void Remove(Junction junction)
        {
            if (junction == null) throw new ArgumentNullException(nameof(junction));
            _junctions.Remove(
                Find(junction) ?? throw new ArgumentException("The Junction is not there.", nameof(junction)));
            _hasOthers = true;
        }

        // Designs
        /// <summary>
        /// Null as long as the Avenue has no lanes, or its line is too short for them.
        /// </summary>
        public Design GetDesign(Avenue avenue) => Find(avenue)?.Design;

        /// <summary>
        /// Null as long as fewer than two ends of Avenues lie there.
        /// </summary>
        public Design GetDesign(Junction junction) => Find(junction)?.Design;

        /// <summary>
        /// The Designs that hang together with one: those of Avenues that go on into each other, and those of a Junction
        /// with all Avenues there. Where they lie on each other they are one ground. All others only lie at the same
        /// place.
        /// </summary>
        public IReadOnlyCollection<Design> GetNeighbors(Design design) =>
            _neighbors.TryGetValue(design, out var neighbors)
                ? neighbors : (IReadOnlyCollection<Design>)Array.Empty<Design>();

        private AvenueDesigner Find(Avenue avenue) => _avenues.Find(designer => designer.Avenue == avenue);
        private JunctionDesigner Find(Junction junction) => _junctions.Find(designer => designer.Junction == junction);

        // Updates --------------------
        /// <summary>
        /// Designs again what has changed since the last time, such as once before each picture.
        /// </summary>
        public void Update()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(DesignManager));
            var hasOthers = _hasOthers | _avenues.RemoveAll(designer => designer.Avenue.IsDisposed) > 0
                | _junctions.RemoveAll(designer => designer.Junction.IsDisposed) > 0;
            _hasOthers = false;

            var designers = _avenues.ToDictionary(designer => designer.Avenue);
            if (_avenues.Count(designer => designer.Draw()) > 0) hasOthers = true;
            if (hasOthers) _links = FindLinks(designers).ToArray();
            if (_junctions.Count(junction => junction.Draw(
                avenue => designers.TryGetValue(avenue, out var found) ? found : null)) > 0) hasOthers = true;
            if (!hasOthers) return;

            var before = Designs;
            Designs = _avenues.Select(designer => designer.Design)
                .Concat(_junctions.Select(junction => junction.Design))
                .Where(design => design is { IsEmpty: false }).ToArray();
            FindNeighbors();
            foreach (var design in before.Except(Designs)) design.Dispose();
        }

        private void FindNeighbors()
        {
            _neighbors.Clear();
            foreach (var (one, other) in _links) Connect(one.Design, other.Design);
            foreach (var junction in _junctions)
                Connect(junction.Avenues.Select(avenue => avenue.Design).Append(junction.Design).ToArray());

            void Connect(params Design[] designs)
            {
                foreach (var design in designs)
                {
                    if (design is not { IsEmpty: false }) continue;
                    if (!_neighbors.TryGetValue(design, out var neighbors))
                        _neighbors.Add(design, neighbors = new HashSet<Design>());
                    neighbors.UnionWith(designs.Where(other => other != design && other is { IsEmpty: false }));
                }
            }
        }

        // By the Nodes that they have in common.
        private IEnumerable<(AvenueDesigner One, AvenueDesigner Other)> FindLinks(
            IReadOnlyDictionary<Avenue, AvenueDesigner> designers) => _avenues.SelectMany(designer =>
            designer.Avenue.Spine.Nodes.SelectMany(Lane.FindAt).Select(lane => lane.Avenue)
                .Where(avenue => avenue != null && avenue != designer.Avenue).Distinct()
                .Where(designers.ContainsKey).Select(avenue => (designer, designers[avenue])));

        /// <summary>
        /// Ends all Designs. The Avenues and Junctions stay.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            foreach (var design in Designs) design.Dispose();
            Designs = Array.Empty<Design>();
            _neighbors.Clear();
        }
    }
}
