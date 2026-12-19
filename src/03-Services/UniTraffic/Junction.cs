using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Where roads meet. It has no rows: the lanes that come in go on into lanes that leave, and one lane can have
    /// several ways. The roads can be edited afterwards, and a link only ends when one of its lanes does not reach the
    /// junction any more.
    /// </summary>
    public class Junction
    {
        // Front --------------------
        // Table
        public IReadOnlyList<Arm> Arms => _arms;
        public IReadOnlyList<LaneLink> Links => _links;
        /// <summary>
        /// The turns that have a dashed line on their left, which shows the way through the junction.
        /// </summary>
        public IReadOnlyList<(Arm From, Arm To)> Guides => _guides;

        // Settings
        /// <summary>
        /// The two ends of a road that goes on through the junction, if there is one. Its lines are painted on, it has
        /// no stop lines, and the other roads only join its near side, because nobody drives over its center line.
        /// </summary>
        public (Arm From, Arm To)? Through
        {
            get => _through;
            set
            {
                if (value is { } arms) CheckArms(arms.From, arms.To);
                _through = value;
            }
        }

        // Internal
        private readonly List<Arm> _arms = new();
        private readonly List<LaneLink> _links = new();
        private readonly List<(Arm From, Arm To)> _guides = new();
        private (Arm From, Arm To)? _through;


        // Content --------------------
        // Roads
        /// <summary>
        /// Puts an end of a road to the junction. The angle is the direction in which the road lies, seen from the
        /// junction, in degrees and counterclockwise. RoadLines know the one of their road.
        /// </summary>
        public Arm Add(Road road, RoadSide side, float angle)
        {
            if (road == null) throw new ArgumentNullException(nameof(road));
            if (!float.IsFinite(angle)) throw new ArgumentOutOfRangeException(nameof(angle), angle, "It is finite.");
            if (_arms.Any(arm => arm.Road == road && arm.Side == side))
                throw new ArgumentException("This end of the road lies here already.", nameof(side));

            var arm = new Arm(this, road, side, angle);
            _arms.Add(arm);

            return arm;
        }

        private void CheckArms(Arm from, Arm to)
        {
            if (from == null) throw new ArgumentNullException(nameof(from));
            if (to == null) throw new ArgumentNullException(nameof(to));
            if (from == to || from.Junction != this || to.Junction != this)
                throw new ArgumentException("These are two different roads of the junction.", nameof(to));
        }

        // Lanes
        /// <summary>
        /// Links all lanes by the rule for traffic on the right side, which only counts the angles and lanes of the
        /// roads. Links that are there already stay, and nobody turns back into the same road.
        /// </summary>
        public void ConnectLanes()
        {
            foreach (var (from, to) in _arms.SelectMany(arm => new TurnRule(arm).Turns).ToArray())
                if (!_links.Any(link => link.From == from && link.To == to)) Connect(from, to);
        }

        /// <summary>
        /// Links a lane that comes in with one that leaves.
        /// </summary>
        public LaneLink Connect(Piece from, Piece to)
        {
            if (from == null) throw new ArgumentNullException(nameof(from));
            if (to == null) throw new ArgumentNullException(nameof(to));
            var fromArm = _arms.Find(arm => arm.Inbound.Contains(from))
                ?? throw new ArgumentException("No such lane comes into the junction.", nameof(from));
            var toArm = _arms.Find(arm => arm.Outbound.Contains(to))
                ?? throw new ArgumentException("No such lane leaves the junction.", nameof(to));
            if (_links.Any(link => link.From == from && link.To == to))
                throw new InvalidOperationException("The lanes are linked already.");

            var link = new LaneLink(fromArm, from, toArm, to);
            _links.Add(link);
            from.Links.Add(link);
            to.Links.Add(link);

            return link;
        }

        public void Disconnect(LaneLink link)
        {
            if (link == null) throw new ArgumentNullException(nameof(link));
            if (!_links.Remove(link)) throw new ArgumentException("The link is not one of the junction.", nameof(link));

            link.From.Links.Remove(link);
            link.To.Links.Remove(link);
        }

        // Guides
        /// <summary>
        /// Paints a dashed line from the left side of the lanes that come in on one road to the left side of those that
        /// leave on another, such as for a left turn. Both need such a lane when the lines are made.
        /// </summary>
        public void AddGuide(Arm from, Arm to)
        {
            CheckArms(from, to);
            if (_guides.Contains((from, to))) throw new InvalidOperationException("The turn has a guide already.");
            _guides.Add((from, to));
        }

        public void RemoveGuide(Arm from, Arm to)
        {
            if (!_guides.Remove((from, to))) throw new ArgumentException("The turn has no guide.", nameof(to));
        }
    }
}
