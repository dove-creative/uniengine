using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Edits roads with the sentences of TDL, which are those of GDL with two kinds more: DEFINE template names the
    /// lanes of a road, and DEFINE road draws one with them from point to point. A road is a line for all other
    /// sentences. Roads that meet at a point go on into each other, and a text that leaves one too short or too near to
    /// the next one is refused as a whole.
    /// </summary>
    public class TdlEditor : GdlEditor<Vector2>
    {
        // Front
        /// <summary>
        /// The roads that are there, in the order in which they were drawn. The halves of one that is split are next to
        /// each other.
        /// </summary>
        public IReadOnlyList<Avenue> Roads => Network.Roads.Select(road => road.Avenue).ToArray();
        public IReadOnlyList<Junction> Junctions => Network.Junctions.ToArray();

        // Events
        /// <summary>
        /// Raised for each road that a text or an Undo has put on the ground. The Spine follows a Clip of the line,
        /// which leaves out what a Junction needs. One that comes back is the same Avenue as before.
        /// </summary>
        public event Action<Avenue> Drawn;
        /// <summary>
        /// Raised for each road that a text or an Undo has taken away. It is still alive as long as it can come back,
        /// but has no shape.
        /// </summary>
        public event Action<Avenue> Erased;
        /// <summary>
        /// Raised for each new Junction, after the roads that meet there. The editor disposes it when other roads meet
        /// there, or when they do not need one any more.
        /// </summary>
        public event Action<Junction> Joined;

        // Internal
        internal RoadNetwork Network { get; }
        internal RoadKind Kind { get; }
        // Raised before each text and each Undo.
        internal event Action Preparing;


        // Content --------------------
        // Construction
        public TdlEditor() : this(new RoadNetwork()) { }

        private TdlEditor(RoadNetwork network) : base(new TdlSpace(network))
        {
            (Network, Kind) = (network, ((TdlSpace)Space).Road);
            Network.GetName = GetName;
            Network.Joined += junction => Joined?.Invoke(junction);
        }

        // Query
        /// <summary>
        /// Finds the roads that a name means. It is empty when there is no such road.
        /// </summary>
        public IReadOnlyList<Avenue> FindRoads(string name) => Find(name).OfType<RoadLine>()
            .Where(line => line.IsPresent && line.Road != null).Select(line => line.Road.Avenue).ToArray();

        /// <summary>
        /// Finds the point at which a Junction lies, and behind it those at which roads branch off there. SINGLE DROP
        /// takes the Junction away with all of them, and the roads end where it has begun. It is empty for a Junction
        /// of someone else.
        /// </summary>
        public IReadOnlyList<INode<Vector2>> FindPoints(Junction junction) => Network.FindPoints(junction);

        /// <summary>
        /// Finds what a name means, or null when it is no template.
        /// </summary>
        public Template FindTemplate(string name) => Find(name) is { Count: 1 } things ? things[0] as Template : null;

        // One that has a name already and is just like it, or the same one.
        internal Template FindLike(Template template) =>
            Names.Select(FindTemplate).FirstOrDefault(known => known?.IsLike(template) == true) ?? template;

        // For a text that a tool writes. One without a name gets it there.
        internal string NameTemplate(Template template, ICollection<string> sentences)
        {
            var name = Names.FirstOrDefault(each => FindTemplate(each)?.IsLike(template) == true);
            if (name != null) return name;

            name = FindFreeNames(Kind.ValueKind.Name[..1], 1)[0];
            sentences.Add($"DEFINE {Kind.ValueKind.Name} {name} AS {template}");
            return name;
        }

        // Editing
        /// <summary>
        /// Moves a point without a sentence, such as while it is dragged. Returns false and moves nothing when a road
        /// would get too short or come too near to the next one. It is not undone: put the point back at the end and
        /// run a MOVE, so that all of the way is one text. A TdlMover does this for a pointer.
        /// </summary>
        public bool TryMove(Node point, Vector2 position)
        {
            if (point == null) throw new ArgumentNullException(nameof(point));
            if (!Network.HasRoadAt(point)) throw new ArgumentException("No road ends there.", nameof(point));
            return TryMove(new Dictionary<object, Vector2> { [point] = position });
        }

        // The same for several points and handles at once, such as those of a road that moves as a whole.
        internal bool TryMove(IReadOnlyDictionary<object, Vector2> places)
        {
            if (!Network.TryMove(places, out var joined)) return false;
            Announce(joined);
            return true;
        }

        // To where the last text has left them, whether the roads fit there or not.
        internal void PutBack(IReadOnlyDictionary<object, Vector2> places) => Announce(Network.PutBack(places));

        // Whoever changes the Network without a text tells of the new Junctions here.
        internal void Announce(IEnumerable<Junction> joined)
        {
            foreach (var junction in joined) Joined?.Invoke(junction);
        }

        // Updates
        protected override void Prepare() => Preparing?.Invoke();

        protected override string FindFault(IReadOnlyCollection<object> touched) => Network.FindFault(touched);

        protected override void Follow()
        {
            var changes = Network.Update();
            foreach (var road in changes.Erased) Erased?.Invoke(road);
            foreach (var road in changes.Drawn) Drawn?.Invoke(road);
            foreach (var junction in changes.Joined.Where(junction => !junction.IsDisposed)) Joined?.Invoke(junction);
        }
    }
}
