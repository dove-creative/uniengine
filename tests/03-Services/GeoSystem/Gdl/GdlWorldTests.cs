using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.World;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.GdlFixture;
using Hold = BlackThunder.GeoSystem.RouteSystem.Planar.Hold;
using Node = BlackThunder.GeoSystem.Geometry.Planar.Node;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Tests
{
    // GDL edits objects of the domain. A part of an ECS World becomes such objects in a GeoEdit.
    [Category("GeoSystem")]
    [Category("GeoSystemWorld")]
    [Category("Gdl")]
    public class GdlWorldTests
    {
        private GeoWorldScene _scene;

        [SetUp]
        public void SetUp() => _scene = new GeoWorldScene();

        [TearDown]
        public void TearDown() => _scene.Dispose();

        private static GdlEditor<Vector2> CreateEditor(GeoEdit edit)
        {
            var editor = GdlFixture.CreateEditor();
            // A new point without a line is written as well.
            editor.Added += edit.Include;
            editor.Others = () => edit.Objects;
            return editor;
        }

        private static void Name(GdlEditor<Vector2> editor, string name, object thing)
        {
            editor.Selection = () => new[] { thing };
            editor.Run($"DEFINE {name} AS selected");
        }

        // The Hold stands for something on the line that nobody has told the editor of by a name.
        [Test]
        public void WhatWasEditedIsWrittenBack()
        {
            var (from, to) = (new Node(), new Node(new Vector2(10, 0)));
            var line = new Segment(from, to) { CostPerUnit = 3f };
            var hold = new Hold();
            hold.MoveTo(line, new Location(8));
            var ids = _scene.Write(from, to, line, hold);

            var edit = _scene.Adaptor.Open(ids);
            using (var editor = CreateEditor(edit))
            {
                Name(editor, "a", edit.Get<Segment>(ids[2]));
                editor.Run("DEFINE point r ON a AT 5 SPLIT a AT r INTO a, b MOVE r TO (5, 5)");
                editor.Run("DEFINE point far AS (50, 50) DEFINE point gone AS (1, 1) DROP gone");
                editor.Run("DEFINE line c FROM a.from, b.to WITH quadratic((5, -5))");
                editor.Run("DEFINE point wrong AS (9, 9)");
                editor.Undo();
            }

            var created = edit.Apply();
            Assert.That(created.Count(each => each.Key is Node), Is.EqualTo(2));

            var all = _scene.GetAll().Values.ToArray();
            var positions = all.OfType<NodeData>().Where(node => node.Pin == null)
                .Select(node => node.PlanarPosition.Value);
            Assert.That(positions, Is.EquivalentTo(new[]
            {
                Vector2.Zero, new Vector2(10, 0), new Vector2(5, 5), new Vector2(50, 50),
            }));
            var lines = all.OfType<SegmentData>().Where(each => each.Views == null && each.Hinges == null).ToArray();
            Assert.That(lines.Select(each => each.CostPerUnit), Is.EqualTo(new[] { 3f, 3f }));
            Assert.That(all.OfType<SegmentData>().Count(each => each.Hinges != null), Is.EqualTo(1));

            // Three fifths of the back part, which is longer now.
            var pin = _scene.Get<NodeData>(ids[3]).Pin.Value;
            Assert.That((pin.Segment != ids[2], pin.Location), Is.EqualTo((true, new Location(3))));
            var data = _scene.Get<SegmentData>(pin.Segment);
            Assert.That((data.From, data.To), Is.EqualTo((_scene.Get<SegmentData>(ids[2]).To, ids[1])));
        }

        [Test]
        public void WhatWasDroppedIsDeleted()
        {
            var nodes = new[] { new Node(), new Node(new Vector2(10, 0)), new Node(new Vector2(10, 10)) };
            var lines = new[] { new Segment(nodes[0], nodes[1]), new Segment(nodes[1], nodes[2]) };
            var ids = _scene.Write(nodes.Concat<object>(lines).ToArray());

            var edit = _scene.Adaptor.Open(ids);
            using (var editor = CreateEditor(edit))
            {
                Name(editor, "corner", edit.Get<Node>(ids[1]));
                editor.Run("DROP corner");
                Assert.That(edit.Get<Node>(ids[1]).IsDisposed, Is.False);
            }

            edit.Apply();
            Assert.That(_scene.GetAll().Keys, Is.EqualTo(new[] { ids[0], ids[2] }));
        }

        // Only a part of the network was taken out. The rest of it can be read, but not changed.
        [Test]
        public void WhatIsOnlyReadCannotBeEdited()
        {
            var nodes = new[] { new Node(), new Node(new Vector2(10, 0)), new Node(new Vector2(10, 10)) };
            var lines = new[] { new Segment(nodes[0], nodes[1]), new Segment(nodes[1], nodes[2]) };
            var ids = _scene.Write(nodes.Concat<object>(lines).ToArray());
            var before = _scene.GetAll();

            var edit = _scene.Adaptor.Open(ids[3]);
            using (var editor = CreateEditor(edit))
            {
                Name(editor, "a", edit.Get<Segment>(ids[3]));
                foreach (var text in new[] { "MOVE ^a.to TO (1, 1)", "MOVE ^a BY (1, 1)", "DROP ^a" })
                {
                    var error = Assert.Throws<GdlException>(() => editor.Run(text.Replace("^", "")));
                    Assert.That(error.InnerException, Is.TypeOf<InvalidOperationException>());
                }

                Assert.That(edit.Get<Segment>(ids[3]).Length, Is.EqualTo(10f));
            }

            edit.Apply();
            Assert.That(_scene.GetAll().Keys, Is.EqualTo(before.Keys));
        }
    }
}
