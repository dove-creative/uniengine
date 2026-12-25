using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // What was done on a draft, with one action on each line. A person can read it, and another draft can do it again.
    // The numbers are written exactly as they are, because a road that only just fits does not fit a little beside it.
    internal class DraftLog
    {
        // Front
        public int Count => _entries.Count;

        // Internal --------------------
        private readonly List<Entry> _entries = new();
        // The one that is written already.
        private string _kind;

        // Only a drag has a Node.
        private record Entry(string Text, Node Node = null, Vector2 From = default, bool IsDone = true);

        // Words
        private const string Kind = "종류";
        private const string Click = "누름";
        private const string Stop = "끊기";
        private const string Drag = "끌기";
        private const string Erase = "지우기";
        private const string EraseLast = "마지막 길 지우기";
        private const string AtNode = "점";
        private const string OnRoad = "길 위";
        private const string Refused = "안 됨";
        private const string Shoulder = "갓길";
        private const string Forward = "앞으로";
        private const string Backward = "뒤로";
        private static readonly Regex _place = new(@"\(([^,()]+), ([^,()]+)\)");
        private static readonly Regex _shoulder = new($"^{Kind} {Shoulder} ([^,]+)");
        private static readonly Regex _lane = new($@"\(([^,()]+), ([^,()]+)\) ({Forward}|{Backward})");


        // Content --------------------
        // Writing
        // The kind of the road only counts when something is clicked.
        public void AddClick(Template template, Vector2 place, bool isAtNode, bool isOnRoad, bool isDone)
        {
            var kind = Write(template);
            if (_kind != kind) _entries.Add(new Entry(kind));
            _kind = kind;

            var notes = new[] { isAtNode ? AtNode : isOnRoad ? OnRoad : null, isDone ? null : Refused };
            _entries.Add(new Entry(
                $"{Click} {Write(place)} {string.Join(", ", notes.Where(note => note != null))}".TrimEnd()));
        }

        // Steps of the same point one after another are one drag. A place where it could not go only stays when the
        // pointer has not gone on from there.
        public void AddDrag(Node node, Vector2 from, Vector2 to, bool isDone)
        {
            if (FindLast(false) != null) _entries.RemoveAt(_entries.Count - 1);
            if (isDone && FindLast(true) is { } last)
            {
                from = last.From;
                _entries.RemoveAt(_entries.Count - 1);
            }

            var text = $"{Drag} {Write(from)} → {Write(to)}" + (isDone ? "" : $" {Refused}");
            _entries.Add(new Entry(text, node, from, isDone));

            Entry FindLast(bool isDone) => _entries.Count > 0 && _entries[^1] is var entry
                && entry.Node == node && entry.IsDone == isDone ? entry : null;
        }

        public void AddStop() => _entries.Add(new Entry(Stop));
        public void AddErase(Vector2 place) => _entries.Add(new Entry($"{Erase} {Write(place)}"));
        public void AddEraseLast() => _entries.Add(new Entry(EraseLast));

        public void Clear()
        {
            _entries.Clear();
            _kind = null;
        }

        public override string ToString() => string.Join("\n", _entries.Select(entry => entry.Text));

        private static string Write(Vector2 place) => FormattableString.Invariant($"({place.X}, {place.Y})");

        // Each lane with its place beside the Spine and its width.
        private static string Write(Template template) => string.Join(", ", template.Lanes
            .Select(lane => $"{Write(new Vector2(lane.DeltaPosition, lane.Width))} "
                + (lane.Direction == LaneDirection.Forward ? Forward : Backward))
            .Prepend(FormattableString.Invariant($"{Kind} {Shoulder} {template.Shoulder}")));

        private static Template ReadTemplate(string line) => new(
            Read(_shoulder.Match(line).Groups[1]), _lane.Matches(line).Select(match => new LaneData(
                Read(match.Groups[1]),
                match.Groups[3].Value == Forward ? LaneDirection.Forward : LaneDirection.Backward,
                Read(match.Groups[2]))).ToArray());

        private static float Read(Group number) => float.Parse(number.Value, CultureInfo.InvariantCulture);

        // Doing it again
        public static void Replay(string text, DraftScene draft)
        {
            const StringSplitOptions Trimmed = StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries;
            foreach (var line in text.Split('\n', Trimmed))
            {
                var places = _place.Matches(line)
                    .Select(match => new Vector2(Read(match.Groups[1]), Read(match.Groups[2]))).ToArray();

                if (line == Stop) draft.Stop();
                else if (line == EraseLast) draft.EraseLast();
                else if (_shoulder.IsMatch(line)) draft.Brush.Template = ReadTemplate(line);
                else if (line.StartsWith(Click) && places.Length == 1)
                {
                    draft.Tool = DraftTool.Create;
                    var isAtNode = line[(line.IndexOf(')') + 1)..].Split(',', Trimmed).Contains(AtNode);
                    draft.Point(places[0], isAtNode ? FindNode(places[0]) : null);
                    draft.Click();
                }
                else if (line.StartsWith(Drag) && places.Length == 2)
                {
                    draft.Tool = DraftTool.Move;
                    draft.Turn(FindNode(places[0]), places[1]);
                }
                else if (line.StartsWith(Erase) && places.Length == 1)
                {
                    draft.Tool = DraftTool.Erase;
                    draft.Point(places[0], null);
                    draft.Click();
                }
                else throw new FormatException($"Unknown action: {line}");
            }

            Node FindNode(Vector2 place) => draft.Nodes.First(node => node.Position == place);
        }
    }
}
