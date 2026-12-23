using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Has the Designs of some Avenues and Junctions. Where lanes go on from one Avenue into another, it also designs
    /// the joint between both. Edits only show after an Update, which designs again what has changed.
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
        // In the order in which they were added, which also counts for the joints between them.
        private readonly List<AvenueDesigner> _avenues = new();
        private readonly List<JunctionDesigner> _junctions = new();
        private readonly Dictionary<(AvenueDesigner One, AvenueDesigner Other), JointDesigner> _joints = new();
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
        /// What lies between two Avenues whose lanes go on into each other, or that go on from the same place of a
        /// third one. Null for any others.
        /// </summary>
        public Design GetJointDesign(Avenue one, Avenue other) => _joints
            .Where(each => (each.Key.One.Avenue, each.Key.Other.Avenue) is var pair
                && (pair == (one, other) || pair == (other, one)))
            .Select(each => each.Value.Design).FirstOrDefault();

        /// <summary>
        /// The Designs that hang together with one: those of a joint with both Avenues, and those of a Junction with
        /// all Avenues there. Where they lie on each other they are one ground. All others only lie at the same place.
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
            if (hasOthers) PlaceJoints(designers);
            var contacts = _joints.Values.SelectMany(joint => joint.Contacts).ToArray();
            if (_junctions.Count(junction => junction.Draw(
                avenue => designers.TryGetValue(avenue, out var found) ? found : null, contacts)) > 0) hasOthers = true;
            if (!hasOthers) return;

            var before = Designs;
            Designs = _avenues.Select(designer => designer.Design)
                .Concat(_joints.Values.Select(joint => joint.Design))
                .Concat(_junctions.Select(junction => junction.Design))
                .Where(design => design is { IsEmpty: false }).ToArray();
            FindNeighbors();
            foreach (var design in before.Except(Designs)) design.Dispose();
        }

        private void FindNeighbors()
        {
            _neighbors.Clear();
            foreach (var ((one, other), joint) in _joints) Connect(one.Design, other.Design, joint.Design);
            foreach (var junction in _junctions)
                Connect(junction.Avenues.Select(avenue => avenue.Design)
                    .Concat(_joints.Where(each => junction.Avenues.Contains(each.Key.One)
                        && junction.Avenues.Contains(each.Key.Other)).Select(each => each.Value.Design))
                    .Append(junction.Design).ToArray());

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

        private void PlaceJoints(IReadOnlyDictionary<Avenue, AvenueDesigner> designers)
        {
            var pairs = FindJoints(designers);
            var before = _joints.ToDictionary(each => each.Key, each => each.Value);
            _joints.Clear();

            foreach (var pair in pairs)
            {
                var joint = before.TryGetValue(pair, out var known) ? known : new JointDesigner();
                joint.Draw(pair.One.Shape, pair.Other.Shape);
                _joints.Add(pair, joint);
            }
        }

        // A joint is made of the ends of lanes that go on into each other. When several Avenues go on from the same
        // place of one, each of them also has a joint with the others.
        private IEnumerable<(AvenueDesigner One, AvenueDesigner Other)> FindJoints(
            IReadOnlyDictionary<Avenue, AvenueDesigner> designers)
        {
            var order = _avenues.Select((designer, i) => (designer, i))
                .ToDictionary(each => each.designer, each => each.i);
            var pairs = new HashSet<(AvenueDesigner One, AvenueDesigner Other)>();

            foreach (var designer in _avenues)
            {
                var spine = designer.Avenue.Spine;

                foreach (var place in spine.Nodes.GroupBy(node => spine.GetPlace(node).Along))
                {
                    var beside = place.SelectMany(Lane.FindAt).Select(lane => lane.Avenue)
                        .Where(avenue => avenue != null && designers.ContainsKey(avenue))
                        .Select(avenue => designers[avenue]).Append(designer).Distinct()
                        .OrderBy(each => order[each]).ToArray();
                    for (int i = 0; i < beside.Length; i++)
                        for (int j = i + 1; j < beside.Length; j++) pairs.Add((beside[i], beside[j]));
                }
            }

            return pairs.OrderBy(pair => order[pair.One]).ThenBy(pair => order[pair.Other]).ToArray();
        }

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
