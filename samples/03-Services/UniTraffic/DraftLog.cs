using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using BlackThunder.GeoSystem.Geometry.Planar;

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
        private const string EraseLast = "마지막 길 지우기";
        private const string AtNode = "점";
        private const string OnRoad = "길 위";
        private const string Refused = "안 됨";
        private static readonly Regex _place = new(@"\(([^,()]+), ([^,()]+)\)");


        // Content --------------------
        // Writing
        // The kind of the road only counts when something is clicked.
        public void AddClick(string kind, Vector2 place, bool isAtNode, bool isOnRoad, bool isDone)
        {
            if (_kind != kind) _entries.Add(new Entry($"{Kind} {kind}"));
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
        public void AddEraseLast() => _entries.Add(new Entry(EraseLast));

        public void Clear()
        {
            _entries.Clear();
            _kind = null;
        }

        public override string ToString() => string.Join("\n", _entries.Select(entry => entry.Text));

        private static string Write(Vector2 place) => FormattableString.Invariant($"({place.X}, {place.Y})");

        // Doing it again
        public static void Replay(string text, DraftScene draft)
        {
            const StringSplitOptions Trimmed = StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries;
            foreach (var line in text.Split('\n', Trimmed))
            {
                var places = _place.Matches(line).Select(match => new Vector2(
                    float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                    float.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture))).ToArray();

                if (line == Stop) draft.Stop();
                else if (line == EraseLast) draft.EraseLast();
                else if (line.StartsWith(Kind))
                    draft.Brush.Template = DraftScene.Templates.First(each => line == $"{Kind} {each.Name}").Template;
                else if (line.StartsWith(Click) && places.Length == 1)
                {
                    var isAtNode = line[(line.IndexOf(')') + 1)..].Split(',', Trimmed).Contains(AtNode);
                    draft.Point(places[0], isAtNode ? FindNode(places[0]) : null);
                    draft.Click();
                }
                else if (line.StartsWith(Drag) && places.Length == 2) draft.Turn(FindNode(places[0]), places[1]);
                else throw new FormatException($"Unknown action: {line}");
            }

            Node FindNode(Vector2 place) => draft.Nodes.First(node => node.Position == place);
        }
    }
}
