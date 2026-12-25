using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using NUnit.Framework;
using Node = BlackThunder.GeoSystem.Geometry.Planar.Node;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    internal static class GdlFixture
    {
        // Editors --------------------
        public static GdlEditor<Vector2> CreateEditor(params string[] texts)
        {
            var editor = new GdlEditor<Vector2>(new PlanarGdlSpace());
            foreach (var text in texts) editor.Run(text);

            return editor;
        }

        public static T Get<T>(this GdlEditor<Vector2> editor, string name) => (T)editor.Find(name).Single();
        public static Node GetNode(this GdlEditor<Vector2> editor, string name) => editor.Get<Node>(name);
        public static Segment GetLine(this GdlEditor<Vector2> editor, string name) => editor.Get<Segment>(name);

        // Runs a text that has a mark in front of the word that is wrong, and checks that nothing has changed.
        public static GdlException Fail(this GdlEditor<Vector2> editor, string text)
        {
            var before = text.Substring(0, text.IndexOf('^'));
            var place = (before.Count(each => each == '\n') + 1, before.Length - before.LastIndexOf('\n'));
            var picture = new Picture(editor);
            var error = Assert.Throws<GdlException>(() => editor.Run(text.Replace("^", "")), text);

            Assert.That((error.Line, error.Column), Is.EqualTo(place), error.Message);
            picture.CheckSame(new Picture(editor));
            return error;
        }

        // Networks --------------------
        // Describes everything that has a name by names and exact values, so that two networks can be compared.
        public static string[] Describe(this GdlEditor<Vector2> editor)
        {
            var names = editor.Names.OrderBy(name => name, StringComparer.Ordinal).ToArray();
            return names.Select(name =>
                $"{name}: {string.Join("; ", editor.Find(name).Select(each => DescribeOne(each, GetName)))}").ToArray();

            string GetName(object target) => target == null ? "nothing"
                : names.FirstOrDefault(name => editor.Find(name) is { Count: 1 } things && things[0] == target) ?? "?";
        }

        private static string DescribeOne(object target, Func<object, string> getName) => target switch
        {
            ISegmentPin pin => $"on {getName(pin.AnchorSegment)} {pin.Location} {pin.IsValid} {DescribeLines(pin)}",
            INode<Vector2> node => $"at {Write(node.Position)} {DescribeLines(node)}",
            Segment line => $"from {getName(line.From)} to {getName(line.To)} {line.TraversalOptions} "
                + $"{Write(line.CostPerUnit)} {Write(line.Epsilon)} {line.ShaperEntry?.Shaper.GetType().Name} "
                + string.Join(" ", line.Hinges.Select(hinge => Write(hinge.Position))),
            ControlHandle<Vector2> handle => $"handle {Write(handle.Position)}",
            _ => target.GetType().Name,
        };

        // The number of lines tells whether there is one that no name leads to.
        private static string DescribeLines(INavNode node) => $"with {node.Segments.Count()}";

        public static string Write(Vector2 position) => $"({Write(position.X)}, {Write(position.Y)})";
        public static string Write(float value) => value.ToString("R", CultureInfo.InvariantCulture);

        // Both sides of every connection agree, and nothing that is gone is connected with something that is there.
        public static void CheckConnections(GdlEditor<Vector2> editor)
        {
            foreach (var thing in editor.Names.SelectMany(editor.Find).Distinct())
            {
                if (thing is Segment line)
                    foreach (INavNode end in line.Nodes) Assert.That(end.Segments.Contains(line) && !end.IsDisposed);
                if (thing is INavNode node)
                    foreach (var each in node.Segments) Assert.That(each.Nodes.Contains(node) && !each.IsDisposed);
                if (thing is ISegmentPin pin) Assert.That(!pin.AnchorSegment.IsDisposed);
            }
        }

        public static void CheckNear(Vector2 actual, Vector2 expected, float tolerance = 1e-4f) =>
            Assert.That(Vector2.Distance(actual, expected), Is.LessThanOrEqualTo(tolerance), $"{actual} {expected}");
    }

    // What an editor and its network are like at one time. The objects themselves have to be the same, too.
    internal class Picture
    {
        // Internal
        private readonly string[] _sentences;
        private readonly string[] _description;
        private readonly object[] _objects;
        private readonly object[][] _connections;


        // Content
        public Picture(GdlEditor<Vector2> editor)
        {
            _sentences = editor.Sentences.ToArray();
            _description = editor.Describe();
            _objects = editor.Names.OrderBy(name => name, StringComparer.Ordinal).SelectMany(editor.Find).ToArray();
            _connections = _objects.Select(each => each switch
            {
                // The order of the segments decides which way a node leads first.
                INavNode node => node.Segments.Cast<object>().ToArray(),
                Segment line => new object[] { line.From, line.To, line.ShaperEntry },
                _ => Array.Empty<object>(),
            }).ToArray();
        }

        public void CheckSame(Picture other)
        {
            Assert.That(other._description, Is.EqualTo(_description));
            Assert.That(other._sentences, Is.EqualTo(_sentences));
            Assert.That(AreSame(other._objects, _objects), "objects");
            foreach (var (now, before) in other._connections.Zip(_connections))
                Assert.That(AreSame(now, before), "connections");
        }

        private static bool AreSame(object[] one, object[] other) =>
            one.Length == other.Length && one.Zip(other, ReferenceEquals).All(isSame => isSame);
    }
}
