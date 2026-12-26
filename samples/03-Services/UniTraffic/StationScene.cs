using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // The roads around City Hall Station in Seoul, drawn by a Brush through the points where they turn and meet. The
    // points and the directions follow the data of OpenStreetMap, simplified to one line for each road.
    internal class StationScene : BrushScene
    {
        // Front --------------------
        public override Vector2 Size => new(640f, 470f);
        public override IReadOnlyList<(string Text, Vector2 Place)> Labels => _labels;
        public override IReadOnlyList<Vector2> Lawn => _lawn;
        // Those of the roads would only hide them, because there is so much to see at once.
        public override IReadOnlyList<(char Group, Lane Lane)> Lanes =>
            base.Lanes.Where(each => each.Lane.Junction != null).ToArray();

        // Internal --------------------
        // In meters to the east and to the north of the station.
        private static readonly Vector2 _middle = new(25f, -24f);
        private static readonly Dictionary<string, Vector2> _places = new()
        {
            // Sejong-daero, from the north to the south
            ["Gwanghwamun"] = new(-20.5f, 202f),
            ["Press"] = new(-20.5f, 168f),
            ["Cathedral"] = new(-20.5f, 125f),
            ["Plaza"] = new(-22f, -64f),
            ["Side"] = new(-30f, -100f),
            ["Station"] = new(-44f, -170f),
            ["Sungnyemun"] = new(-67f, -250f),
            // Seosomun-ro, to the west
            ["Court"] = new(-123f, -190f),
            ["Seosomun"] = new(-245f, -249f),
            // Sogong-ro, to the east and then to the southeast
            ["Corner"] = new(92f, -64f),
            ["Gate"] = new(138f, -122f),
            ["Hotel"] = new(177f, -168f),
            ["Bank"] = new(234f, -252f),
            // Euljiro, to the northeast and then to the east
            ["Mugyo"] = new(136f, 50f),
            ["Euljiro"] = new(335f, 58f),
            // Mugyo-ro, to the north
            ["Hall"] = new(154f, 92f),
            ["Back"] = new(159f, 166f),
            ["Cheonggye"] = new(161f, 202f),
            // The streets between them
            ["Front"] = new(57f, -118f),
            ["Near"] = new(2f, -97f),
            ["South"] = new(37f, -184f),
            ["Southeast"] = new(114f, -186f),
            ["Palace"] = new(-60f, -73f),
            ["Wall"] = new(-190f, -72f),
            ["Embassy"] = new(-110f, 123f),
            ["Theater"] = new(-80f, 181f),
            ["Market"] = new(245f, -168f),
        };
        private static readonly (string Text, Vector2 Place)[] _labels = new (string Text, Vector2 Place)[]
        {
            ("세종대로", new(-20.5f, 30f)), ("서소문로", new(-185f, -220f)), ("소공로", new(35f, -64f)),
            ("을지로", new(240f, 54f)), ("무교로", new(157f, 130f)), ("세종대로18길", new(75f, -185f)),
            ("세종대로20길", new(70f, 167f)), ("덕수궁길", new(-125f, -72f)),
            ("서울광장", new(48f, -8f)), ("서울시청", new(65f, 105f)), ("덕수궁", new(-120f, 30f)),
        }.Select(label => (label.Text, label.Place - _middle)).ToArray();
        // The oval in front of the city hall.
        private static readonly Vector2[] _lawn = Enumerable.Range(0, 48).Select(i => MathF.SinCos(i * MathF.Tau / 48f))
            .Select(turn => new Vector2(48f + 48f * turn.Cos, -8f + 36f * turn.Sin) - _middle).ToArray();
        private readonly Dictionary<string, Node> _nodes = new();
        private Detection<Vector2> _pointed;


        // Content --------------------
        // Construction
        public StationScene() : base(Create(4, 4))
        {
            using var brush = new Brush(Create(4, 4), () => _pointed, Editor);
            brush.Creator.Begin();

            // The large roads first, because two roads alone do not turn farther than a right angle.
            Draw(Create(4, 4), "Gwanghwamun", "Press", "Cathedral", "Plaza", "Side", "Station");
            Draw(Create(4, 3), "Station", "Sungnyemun");
            Draw(Create(3, 3), "Plaza", "Corner", "Mugyo", "Euljiro");
            Draw(Create(2, 2), "Corner", "Gate", "Hotel", "Bank");
            Draw(Create(2, 2), "Station", "Court", "Seosomun");

            // One way
            Draw(Create(3, 0), "Station", "South", "Southeast", "Hotel");
            Draw(Create(2, 0), "Gate", "Front", "Near", "Side");
            Draw(Create(2, 0), "Mugyo", "Hall", "Back", "Cheonggye");
            Draw(Create(2, 0), "Back", "Press");
            Draw(Create(1, 0), "Press", "Theater");
            Draw(Create(1, 0), "Plaza", "Palace", "Wall");
            Draw(Create(1, 0), "Market", "Hotel");
            Draw(Create(1, 1), "Cathedral", "Embassy");

            // Nobody drives over the center line of Sejong-daero from a small street.
            LeadThrough("Press", "Gwanghwamun", "Cathedral");
            LeadThrough("Cathedral", "Press", "Plaza");
            LeadThrough("Side", "Plaza", "Station");
            // By the rule two lanes go straight on into the single one beside the palace. The outer one only turns
            // right.
            var plaza = Find("Plaza");
            var (outer, palace) = (FindEnd(plaza, "Corner").Inbound[0], FindEnd(plaza, "Palace").Outbound[0]);
            plaza.RemoveLane(outer.Next.Single(lane => lane.End == palace.Start));
            foreach (var place in new[] { "Plaza", "Station", "Corner", "Mugyo", "Hotel" }) Find(place).HasBox = true;
            Refresh();
            Editor.Changed += Refresh;
            Manipulator.Jobs = TdlJobs.Move;

            void Draw(Template template, params string[] places)
            {
                brush.Template = template;
                foreach (var name in places)
                {
                    var place = _places[name] - _middle;
                    _pointed = new Detection<Vector2>(place, _nodes.GetValueOrDefault(name));
                    brush.Creator.Update();
                    if (!brush.Creator.TryConfirm(out var creation))
                        throw new InvalidOperationException($"No road can be drawn to {name}.");
                    _nodes[name] = (Node)creation.Node;
                }
                brush.Creator.Cancel();
            }
        }

        // The numbers of lanes along the way and back. The Spine is the center line, or the middle of a one-way road.
        private static Template Create(int along, int back)
        {
            var middle = back == 0 ? along / 2f : 0f;
            return new Template(Shoulder, Enumerable.Range(-back, along + back).Select(i => new LaneData(
                (i + 0.5f - middle) * LaneWidth, i < 0 ? Backward : Forward, LaneWidth)).ToArray());
        }

        // Junctions --------------------
        private Junction Find(string name) =>
            Junctions.Single(junction => junction.Ends.Any(end => GetPoint(end) == _nodes[name]));

        private static Node GetPoint(AvenueEnd end, bool isFar = false)
        {
            var line = GetLine(end.Avenue);
            return (Node)(end.Side == SpineSide.Start != isFar ? line.From : line.To);
        }

        // The road between two neighbors of a point goes on there.
        private void LeadThrough(string name, string from, string to)
        {
            var junction = Find(name);
            var ends = junction.Ends.ToArray();
            junction.Through = (FindEnd(junction, from), FindEnd(junction, to));
            foreach (var lane in junction.Lanes.ToArray()) junction.RemoveLane(lane);
            junction.ConnectLanes(ends);
        }

        // The end of the road that comes from another point.
        private AvenueEnd FindEnd(Junction junction, string from) =>
            junction.Ends.Single(end => GetPoint(end, true) == _nodes[from]);
    }
}
