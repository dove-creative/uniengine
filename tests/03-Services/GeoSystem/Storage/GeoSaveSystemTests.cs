using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.GeoSystem.Storage;
using BlackThunder.GeoSystem.World;
using NUnit.Framework;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;
using PlanarRoutes = BlackThunder.GeoSystem.RouteSystem.Planar;
using Solid = BlackThunder.GeoSystem.Geometry.Solid;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemStorage")]
    public class GeoSaveSystemTests
    {
        // Internal
        private GeoWorldScene _scene;
        private GeoSaveSystem _system;
        private GeoAdaptor Adaptor => _scene.Adaptor;


        // Content --------------------
        // Construction
        [SetUp]
        public void SetUp()
        {
            _scene = new GeoWorldScene();
            _system = new GeoSaveSystem(_scene.World);
        }

        [TearDown]
        public void TearDown() => _scene.Dispose();

        // Whole groups --------------------
        [TestCaseSource(typeof(GeoEditTests), nameof(GeoEditTests.Kinds))]
        public void EveryKindIsLoadedAsItWasSaved(string kind, Func<object> create)
        {
            var id = _scene.Write(create())[0];
            var group = Adaptor.CreateGroup(id);
            var before = _scene.GetAll();

            using var loaded = LoadIntoNewWorld(out var system, _system.Save(group));
            Assert.That(loaded.World.TryGetKind(id, out _, out var written) ? written : null, Is.EqualTo(kind));
            AssertSame(loaded.GetAll(), before);
            Assert.That(loaded.Changes.Single().Created, Is.EqualTo(before.Keys));
            Assert.That((loaded.World.Id, loaded.World.NextId), Is.EqualTo((_scene.World.Id, _scene.World.NextId)));
            Assert.That(system.Save(group), Is.EqualTo(_system.Save(group)));

            // It is complete enough to be edited.
            loaded.Adaptor.Open(id).Apply();
            AssertSame(loaded.GetAll(), before);
        }

        [Test]
        public void AFileHasTheDocumentedShape()
        {
            var nodes = new[] { _scene.AddNode(0, 0), _scene.AddNode(10, 0) };
            // Runtimes write an Epsilon such as 1E-05 differently.
            var line = _scene.AddSegment(nodes[0], nodes[1],
                (start, end) => new Planar.Segment(start, end) { Epsilon = 0.5f });
            var hold = new PlanarRoutes.Hold();
            var ids = _scene.Write(hold);
            var group = Adaptor.CreateGroup(nodes[0], line);

            Assert.That(ids[0], Is.EqualTo(4));
            Assert.That(_system.Save(group), Is.EqualTo(Compact(@"
                {
                  'World': '@@',
                  'Group': 5,
                  'Nodes': [
                    { 'Id': 1, 'Kind': 'Planar.Node', 'Segments': [3], 'Position': { 'X': 0, 'Y': 0 } },
                    { 'Id': 2, 'Kind': 'Planar.Node', 'Segments': [3], 'Position': { 'X': 10, 'Y': 0 } }
                  ],
                  'Segments': [
                    { 'Id': 3, 'Kind': 'Planar.Segment', 'From': 1, 'To': 2, 'Length': 10,
                      'TraversalOptions': 3, 'Epsilon': 0.5 }
                  ],
                  'Handles': [], 'Shapers': [], 'ShaperEntries': [], 'Paths': [], 'Tracers': [],
                  'Groups': [
                    { 'Id': 5, 'Kind': 'Group', 'Nodes': [[1, 0]], 'Segments': [[3, 0]], 'Paths': [],
                      'ChildGroups': [], 'Handles': [], 'Shapers': [], 'Holds': [], 'Routes': [], 'Tracers': [] }
                  ]
                }")));
            Assert.That(_system.SaveWorld(), Is.EqualTo($"{{\"Id\":\"{_scene.World.Id}\",\"NextId\":6}}"));

            string Compact(string json) => JsonNode.Parse(json.Replace('\'', '"').Replace("@@", $"{_scene.World.Id}"))
                .ToJsonString();
        }

        [Test]
        public void NestedGroupsAreSavedOnce()
        {
            var node = _scene.AddNode(1, 2);
            var inner = Adaptor.CreateGroup(node);
            var left = Adaptor.CreateGroup(inner, node);
            var right = Adaptor.CreateGroup(inner);
            var outer = Adaptor.CreateGroup(left, right);
            var other = Adaptor.CreateGroup(node);

            using var loaded = LoadIntoNewWorld(out _, _system.Save(outer));
            var expected = _scene.GetAll();
            expected.Remove(other);
            AssertSame(loaded.GetAll(), expected);
        }

        [Test]
        public void AFileHasWhatItsMembersNeedButNothingElse()
        {
            var network = AddNetwork();
            var far = _scene.AddNode(50, 50);
            var branch = _scene.AddLine(network.Middle, far);
            var group = Adaptor.CreateGroup(network.Tracer);

            using var loaded = LoadIntoNewWorld(out _, _system.Save(group));
            var all = _scene.GetAll();
            foreach (var id in new[] { far, branch, network.Hold, network.Path, network.Lone, network.Group })
                all.Remove(id);
            var middle = (NodeData)all[network.Middle];
            all[network.Middle] = middle with { Segments = middle.Segments.Where(id => id != branch).ToArray() };
            AssertSame(loaded.GetAll(), all);
        }

        [Test]
        public void AShaperBringsAllThatItShapes()
        {
            var source = new Planar.Segment(new Planar.Node(), new Planar.Node(new Vector2(8, 0)));
            var shaper = new Planar.OffsetShaper(source);
            var sides = new[] { 2f, 4f }.Select(side => CreateOffset(shaper, side)).ToArray();
            var ids = _scene.Write(shaper, sides[0], sides[1]);

            using var whole = LoadIntoNewWorld(out _, _system.Save(Adaptor.CreateGroup(ids[0])));
            Assert.That(whole.Get<SegmentData>(ids[1]), Is.Not.Null);
            Assert.That(whole.Get<SegmentData>(ids[2]), Is.Not.Null);
            using var part = LoadIntoNewWorld(out _, _system.Save(Adaptor.CreateGroup(ids[1])));
            Assert.That(part.Get<ShaperData>(ids[0]), Is.Not.Null);
            Assert.That(part.Get<SegmentData>(ids[2]), Is.Null);
        }

        [Test]
        public void TheLastAppliedValuesAreSavedWhileAnEditIsOpen()
        {
            var node = _scene.AddNode(1, 2);
            var group = Adaptor.CreateGroup(node);
            var before = _system.Save(group);

            using var edit = Adaptor.Open(node);
            edit.Get<Planar.Node>(node).Position = Vector2.Zero;
            Assert.That(_system.Save(group), Is.EqualTo(before));
        }

        // Parts of groups --------------------
        [Test]
        public void PartsMakeTheSameGroupInAnyOrder()
        {
            var nodes = Enumerable.Range(0, 4).Select(index => _scene.AddNode(index, 0)).ToArray();
            var group = Adaptor.CreateGroup(nodes);
            var files = new[]
            {
                _system.Save(group, new[] { nodes[0], nodes[1], nodes[3] }),
                _system.Save(group, new[] { nodes[1], nodes[2], nodes[3] }),
            };

            foreach (var order in new[] { files, files.Reverse().ToArray() })
            {
                using var loaded = LoadIntoNewWorld(out _, order);
                AssertSame(loaded.GetAll(), _scene.GetAll());
            }
        }

        [Test]
        public void ANodeGetsTheSegmentsOfEveryPart()
        {
            var center = _scene.AddNode(0, 0);
            var lines = Enumerable.Range(1, 3)
                .Select(index => _scene.AddLine(center, _scene.AddNode(index, 5))).ToArray();
            var group = Adaptor.CreateGroup(lines);
            var first = _system.Save(group, new[] { lines[1], lines[2] });
            var second = _system.Save(group, new[] { lines[0], lines[2] });

            using var loaded = LoadIntoNewWorld(out var system, first);
            loaded.Changes.Clear();
            system.Load(second);
            Assert.That(loaded.Get<NodeData>(center).Segments, Is.EqualTo(new[] { lines[1], lines[2], lines[0] }));
            Assert.That(loaded.Get<GroupData>(group), Is.EqualTo(_scene.Get<GroupData>(group)));
            var change = loaded.Changes.Single();
            Assert.That(change.Created, Is.EqualTo(new[] { _scene.Get<SegmentData>(lines[0]).To, lines[0] }));
            Assert.That(change.Changed, Is.EqualTo(new[] { center, group }));
            Assert.That(change.Deleted, Is.Empty);
        }

        [Test]
        public void AChosenGroupStandsForItsMembers()
        {
            var nodes = Enumerable.Range(0, 3).Select(index => _scene.AddNode(index, 0)).ToArray();
            var inner = Adaptor.CreateGroup(nodes[0], nodes[1]);
            var outer = Adaptor.CreateGroup(inner, nodes[2]);

            using var loaded = LoadIntoNewWorld(out _, _system.Save(outer, new[] { inner }));
            Assert.That(loaded.GetAll().Keys, Is.EqualTo(new[] { nodes[0], nodes[1], inner, outer }));
            Assert.That(loaded.Get<GroupData>(outer).Nodes, Is.Empty);
            Assert.That(loaded.Get<GroupData>(outer).ChildGroups, Is.EqualTo(new[] { (inner, 0) }));

            Assert.Throws<ArgumentException>(() => _system.Save(inner, new[] { nodes[2] }));
            Assert.Throws<ArgumentException>(() => _system.Save(nodes[0]));
            Assert.Throws<ArgumentException>(() => _system.Save(99));
            Assert.Throws<ArgumentNullException>(() => _system.Save(inner, null));
        }

        // Merging --------------------
        [Test]
        public void LoadingTheSameFileAgainChangesNothing()
        {
            var network = AddNetwork();
            var json = _system.Save(Adaptor.CreateGroup(network.Tracer, network.Hold));
            var before = _scene.GetAll();
            _scene.Changes.Clear();

            _system.Load(json);
            AssertSame(_scene.GetAll(), before);
            Assert.That(_scene.Changes, Is.Empty);
        }

        [Test]
        public void WorkedOutValuesOfTheWorldStay()
        {
            var network = AddNetwork();
            var json = _system.Save(Adaptor.CreateGroup(network.Tracer, network.Hold));
            var before = _scene.GetAll();

            // The values are as if another version of the library had worked them out.
            var file = JsonNode.Parse(json);
            Find(file, "Segments", network.Curve)["Length"] = 99;
            Find(file, "Segments", network.Curve)["Hinges"].AsArray().RemoveAt(1);
            Find(file, "Segments", network.Route)["Length"] = 99;
            Find(file, "Nodes", network.Hold)["Position"]["X"] = 99;
            Find(file, "Tracers", network.Tracer)["Transform"]["Rotation"] = 99;
            _system.Load(file.ToJsonString());
            AssertSame(_scene.GetAll(), before);
        }

        private static IEnumerable<TestCaseData> OtherInputs()
        {
            yield return Case("Position", "Nodes", network => network.Middle, node => node["Position"]["X"] = 99);
            yield return Case("Pin", "Nodes", network => network.Hold, node => node["Pin"]["Location"]["Value"] = 3);
            yield return Case("TraversalOptions", "Segments", network => network.Line,
                segment => segment["TraversalOptions"] = 1);
            yield return Case("CostPerUnit", "Segments", network => network.Line,
                segment => segment["CostPerUnit"] = 0.5);
            yield return Case("Epsilon", "Segments", network => network.Curve, segment => segment["Epsilon"] = 1);
            yield return Case("Handle", "Handles", network => network.Handle, handle => handle["Position"]["Y"] = 99);
            yield return Case("Values", "ShaperEntries", network => network.Entry,
                entry => entry["Values"]["TargetSegmentLength"] = 4);
            yield return Case("Location", "Tracers", network => network.Tracer,
                tracer => tracer["Location"]["Value"] = 4);
            yield return Case("Wheel", "Tracers", network => network.Tracer,
                tracer => tracer["Wheel"]["ReservedRoutes"].AsArray().Add(1));

            TestCaseData Case(string name, string list, Func<Network, ulong> getId, Action<JsonNode> change) =>
                new TestCaseData(list, getId, change).SetName($"{{m}}({name})");
        }

        [TestCaseSource(nameof(OtherInputs))]
        public void AnEntityWithOtherInputsIsAnError(
            string list, Func<Network, ulong> getId, Action<JsonNode> change)
        {
            var network = AddNetwork();
            var file = JsonNode.Parse(_system.Save(network.Group));
            change(Find(file, list, getId(network)));
            AssertBroken(file);

            // The same file makes entities where they do not exist yet.
            using var loaded = LoadIntoNewWorld(out _, file.ToJsonString());
            Assert.That(loaded.GetAll().Keys, Is.EqualTo(_scene.GetAll().Keys));
        }

        [Test]
        public void ASegmentWithoutAShapeHasALengthAsInput()
        {
            var segment = new BlackThunder.GeoSystem.Navigation.NavSegment(null, null, 7);
            var id = _scene.Write(segment)[0];
            var file = JsonNode.Parse(_system.Save(Adaptor.CreateGroup(id)));
            Find(file, "Segments", id)["Length"] = 8;
            AssertBroken(file);
        }

        [Test]
        public void ASegmentWithAnotherShaperIsAnError()
        {
            var network = AddNetwork();
            var file = JsonNode.Parse(_system.Save(Adaptor.CreateGroup(network.Curve)));
            Find(file, "ShaperEntries", network.Entry)["Id"] = 1000;
            AssertBroken(file);
        }

        [Test]
        public void GroupsCannotGetIntoEachOther()
        {
            var inner = Adaptor.CreateGroup();
            var outer = Adaptor.CreateGroup(inner);
            var file = JsonNode.Parse(_system.Save(outer));
            Find(file, "Groups", outer)["ChildGroups"] = new JsonArray();
            Find(file, "Groups", inner)["ChildGroups"] = new JsonArray(new JsonArray(outer, 0));
            AssertBroken(file);
        }

        [Test]
        public void AnOpenEditKeepsItsEntities()
        {
            var center = _scene.AddNode(0, 0);
            var line = _scene.AddLine(center, _scene.AddNode(5, 5));
            var group = Adaptor.CreateGroup(line);
            var json = _system.Save(group);
            var end = _scene.Get<SegmentData>(line).To;
            Delete(line, center, end);
            var before = _scene.GetAll();

            using (Adaptor.Open(center))
            {
                Assert.Throws<InvalidOperationException>(() => _system.Load(json));
                AssertSame(_scene.GetAll(), before);
            }

            _system.Load(json);
            Assert.That(_scene.Get<NodeData>(center).Segments, Is.EqualTo(new[] { line }));

            // What it would not change can be open.
            using (Adaptor.Open(center)) Assert.DoesNotThrow(() => _system.Load(json));
        }

        // Worlds --------------------
        [Test]
        public void AWorldIsRestoredOnlyWhereItIsEmpty()
        {
            var node = _scene.AddNode(1, 2);
            Adaptor.Open(node).Get<Planar.Node>(node);
            var json = _system.SaveWorld();
            Assert.Throws<InvalidOperationException>(() => _system.LoadWorld(json));

            using var other = new GeoWorldScene();
            var system = new GeoSaveSystem(other.World);
            system.LoadWorld(json);
            Assert.That((other.World.Id, other.World.NextId), Is.EqualTo((_scene.World.Id, _scene.World.NextId)));
        }

        [TestCase("{}")]
        [TestCase("{\"Id\":\"0f8fad5b-d9cb-469f-a165-70867728950e\"}")]
        [TestCase("{\"Id\":\"nobody\",\"NextId\":1}")]
        [TestCase("{\"Id\":\"0f8fad5b-d9cb-469f-a165-70867728950e\",\"NextId\":0}")]
        [TestCase("{\"Id\":\"0f8fad5b-d9cb-469f-a165-70867728950e\",\"NextId\":-1}")]
        [TestCase("{\"Id\":\"0f8fad5b-d9cb-469f-a165-70867728950e\",\"NextId\":1,\"Other\":1}")]
        [TestCase("{")]
        public void ABrokenWorldIsAnError(string json)
        {
            var id = _scene.World.Id;
            Assert.Throws<ArgumentException>(() => _system.LoadWorld(json));
            Assert.That((_scene.World.Id, _scene.World.NextId), Is.EqualTo((id, 1UL)));
        }

        [Test]
        public void AFileOfAnotherWorldIsAnError()
        {
            var json = _system.Save(Adaptor.CreateGroup(_scene.AddNode(1, 2)));
            using var other = new GeoWorldScene();
            Assert.Throws<ArgumentException>(() => new GeoSaveSystem(other.World).Load(json));
            Assert.That(other.World.Count, Is.Zero);
        }

        [Test]
        public void AnOldWorldGetsItsNextIdFromTheFiles()
        {
            var world = _system.SaveWorld();
            var node = _scene.AddNode(1, 2);
            var group = Adaptor.CreateGroup(node);

            using var other = new GeoWorldScene();
            var system = new GeoSaveSystem(other.World);
            system.LoadWorld(world);
            Assert.That(system.Load(_system.Save(group)), Is.EqualTo(group));
            Assert.That(other.AddNode(0, 0), Is.EqualTo(group + 1));
        }

        // Broken files --------------------
        private static IEnumerable<TestCaseData> BrokenFiles()
        {
            // The file and its ids
            yield return Case("NoList", (file, _) => file.AsObject().Remove("Paths"));
            yield return Case("UnknownList", (file, _) => file["Others"] = new JsonArray());
            yield return Case("NoGroup", (file, _) => file["Group"] = 999);
            yield return Case("GroupIsANode", (file, network) => file["Group"] = network.Middle);
            yield return Case("IdOfNone", (file, network) => Find(file, "Nodes", network.Lone)["Id"] = 0);
            yield return Case("IdTwice", (file, network) => Find(file, "Nodes", network.Lone)["Id"] = network.Route);
            yield return Case("NoId", (file, network) => Remove(Find(file, "Nodes", network.Lone), "Id"));
            yield return Case("NoKind", (file, network) => Remove(Find(file, "Nodes", network.Lone), "Kind"));
            yield return Case("UnknownKind", (file, network) => Find(file, "Nodes", network.Lone)["Kind"] = "Other");
            yield return Case("KindOfAnotherList",
                (file, network) => Find(file, "Nodes", network.Lone)["Kind"] = "Planar.Handle");

            // Connections
            yield return Case("SegmentWithoutItsNode",
                (file, network) => Find(file, "Nodes", network.Middle)["Segments"].AsArray().RemoveAt(0));
            yield return Case("NodeWithoutItsSegment",
                (file, network) => Find(file, "Nodes", network.Lone)["Segments"].AsArray().Add(network.Line));
            yield return Case("SegmentTwice",
                (file, network) => Find(file, "Nodes", network.Middle)["Segments"].AsArray().Add(network.Line));
            yield return Case("RouteAtANode",
                (file, network) => Find(file, "Nodes", network.Middle)["Segments"].AsArray().Add(network.Route));
            yield return Case("NoNodeThere", (file, network) => Find(file, "Segments", network.Line)["From"] = 999);
            yield return Case("NodeIsASegment",
                (file, network) => Find(file, "Segments", network.Line)["From"] = network.Curve);
            yield return Case("NodeOfAnotherDimension", (file, network) =>
            {
                Find(file, "Nodes", network.Middle)["Kind"] = "Solid.Node";
                Find(file, "Nodes", network.Middle)["Position"]["Z"] = 0;
            });
            yield return Case("SameNodeAtBothEnds", (file, network) =>
                Find(file, "Segments", network.Line)["From"] = network.Middle);

            // Values
            yield return Case("NegativeLength", (file, network) => Find(file, "Segments", network.Line)["Length"] = -1);
            yield return Case("InfiniteLength",
                (file, network) => Find(file, "Segments", network.Line)["Length"] = 1e99);
            yield return Case("UnknownTraversalOptions",
                (file, network) => Find(file, "Segments", network.Line)["TraversalOptions"] = 4);
            yield return Case("NegativeCostPerUnit",
                (file, network) => Find(file, "Segments", network.Line)["CostPerUnit"] = -1);
            yield return Case("NegativeEpsilon",
                (file, network) => Find(file, "Segments", network.Line)["Epsilon"] = -1);
            yield return Case("NoEpsilon", (file, network) => Remove(Find(file, "Segments", network.Line), "Epsilon"));
            yield return Case("ValueOfAnotherKind", (file, network) =>
                Find(file, "Segments", network.Line)["Up"] = new JsonObject { ["X"] = 0, ["Y"] = 0, ["Z"] = 1 });
            yield return Case("NoPosition", (file, network) => Remove(Find(file, "Nodes", network.Lone), "Position"));
            yield return Case("NoY", (file, network) => Remove(Find(file, "Nodes", network.Lone)["Position"], "Y"));
            yield return Case("NoValue", (file, network) => Find(file, "Nodes", network.Lone)["Position"] = null);
            yield return Case("InfinitePosition",
                (file, network) => Find(file, "Nodes", network.Lone)["Position"]["X"] = 1e99);
            yield return Case("HingesNotFromZero",
                (file, network) => Find(file, "Segments", network.Curve)["Hinges"][0]["Distance"] = 1);
            yield return Case("HingesGoBack",
                (file, network) => Find(file, "Segments", network.Curve)["Hinges"][2]["Distance"] = 0.01);
            yield return Case("HingesOfALine", (file, network) => Find(file, "Segments", network.Line)["Hinges"] =
                Find(file, "Segments", network.Curve)["Hinges"].DeepClone());
            yield return Case("NoHinges", (file, network) => Remove(Find(file, "Segments", network.Curve), "Hinges"));

            // Shapers
            yield return Case("UnknownReference", (file, network) =>
                Find(file, "Shapers", network.Shaper)["References"]["Source"] = network.Line);
            yield return Case("UnknownValue",
                (file, network) => Find(file, "Shapers", network.Shaper)["Values"]["Size"] = 1);
            yield return Case("NoReference",
                (file, network) => Find(file, "Shapers", network.Shaper)["Kind"] = "Offset");
            yield return Case("EntryTwice", (file, network) =>
            {
                var entry = Find(file, "ShaperEntries", network.Entry).DeepClone();
                entry["Id"] = 1000;
                file["ShaperEntries"].AsArray().Add(entry);
            });
            yield return Case("NoEntry", (file, network) => file["ShaperEntries"].AsArray().Clear());
            yield return Case("EntryOfALine",
                (file, network) => Find(file, "ShaperEntries", network.Entry)["Segment"] = network.Line);
            yield return Case("NoHandleThere", (file, network) => file["Handles"].AsArray().Clear());
            yield return Case("InfiniteEntryValue", (file, network) =>
                Find(file, "ShaperEntries", network.Entry)["Values"]["TargetSegmentLength"] = 1e99);

            // Paths, Holds, Routes, Tracers
            yield return Case("PathWithAGap",
                (file, network) => Find(file, "Paths", network.Path)["From"] = network.Lone);
            yield return Case("PathOverNothing",
                (file, network) => Find(file, "Paths", network.Path)["Arrows"].AsArray().Add(999));
            yield return Case("PinnedToItself", (file, network) =>
                Find(file, "Nodes", network.Hold)["Pin"] = new JsonObject { ["Node"] = network.Hold });
            yield return Case("TwoPins",
                (file, network) => Find(file, "Nodes", network.Hold)["Pin"]["Node"] = network.Lone);
            yield return Case("PinnedToNone",
                (file, network) => Find(file, "Nodes", network.Hold)["Pin"]["Segment"] = 0);
            yield return Case("RouteWithOtherEnds",
                (file, network) => Find(file, "Segments", network.Route)["To"] = network.Lone);
            yield return Case("ViewOfThree", (file, network) =>
                Find(file, "Segments", network.Route)["Views"][0].AsArray().Add(1));
            yield return Case("RouteOverItself",
                (file, network) => Find(file, "Segments", network.Route)["Views"][0][0] = network.Route);
            yield return Case("TwoPlaces", (file, network) =>
                Find(file, "Tracers", network.Tracer)["Segment"] = network.Line);
            yield return Case("NoLocation",
                (file, network) => Remove(Find(file, "Tracers", network.Tracer), "Location"));
            yield return Case("LocationOnNothing",
                (file, network) => Remove(Find(file, "Tracers", network.Tracer), "Route"));
            yield return Case("RouteIsALine",
                (file, network) => Find(file, "Tracers", network.Tracer)["Route"] = network.Line);
            yield return Case("UnknownBasis",
                (file, network) => Find(file, "Tracers", network.Tracer)["LocationBasis"] = "Other");
            yield return Case("UnknownOption", (file, network) =>
                Find(file, "Tracers", network.Tracer)["Wheel"]["MoveFailureOption"] = "Other");

            // Groups
            yield return Case("NoMemberThere", (file, network) =>
                Find(file, "Groups", network.Group)["Nodes"].AsArray().Add(new JsonArray(999, 9)));
            yield return Case("MemberTwice", (file, network) =>
                Find(file, "Groups", network.Group)["Nodes"].AsArray().Add(new JsonArray(network.Lone, 9)));
            yield return Case("MemberInAnotherList", (file, network) =>
                Find(file, "Groups", network.Group)["Nodes"].AsArray().Add(new JsonArray(network.Hold, 9)));
            yield return Case("NegativeIndex",
                (file, network) => Find(file, "Groups", network.Group)["Nodes"][0][1] = -1);
            yield return Case("GroupInItself", (file, network) =>
                Find(file, "Groups", network.Group)["ChildGroups"].AsArray().Add(new JsonArray(network.Group, 0)));

            TestCaseData Case(string name, Action<JsonNode, Network> change) =>
                new TestCaseData(change).SetName($"{{m}}({name})");
        }

        [TestCaseSource(nameof(BrokenFiles))]
        public void ABrokenFileChangesNothing(Action<JsonNode, Network> change)
        {
            var network = AddNetwork();
            var file = JsonNode.Parse(_system.Save(network.Group));
            using (LoadIntoNewWorld(out _, file.ToJsonString())) { }
            change(file, network);

            using var other = new GeoWorldScene();
            var system = new GeoSaveSystem(other.World);
            system.LoadWorld(_system.SaveWorld());
            var nextId = other.World.NextId;
            var error = Assert.Throws<ArgumentException>(() => system.Load(file.ToJsonString()));
            Assert.That(error.InnerException, Is.InstanceOf<JsonException>());
            Assert.That((other.World.Count, other.World.NextId), Is.EqualTo((0, nextId)));
            Assert.That(other.Changes, Is.Empty);
        }

        [Test]
        public void AnythingButAFileIsAnError()
        {
            foreach (var json in new[] { "", "{", "[]", "null", "1" })
                Assert.Throws<ArgumentException>(() => _system.Load(json));
            Assert.Throws<ArgumentNullException>(() => _system.Load(null));
        }

        // What an edit can leave in the world can also be loaded.
        [Test]
        public void APlaceThatLeftItsSegmentIsKept()
        {
            var network = AddNetwork();
            var tracer = _scene.Get<TracerData>(network.Tracer);
            _scene.World.Set(network.Tracer, tracer with { Location = new Location(500) });
            var hold = _scene.Get<NodeData>(network.Hold);
            _scene.World.Set(network.Hold, hold with { Pin = new PinData(network.Line, new Location(500)) });

            using var loaded = LoadIntoNewWorld(out _, _system.Save(network.Group));
            AssertSame(loaded.GetAll(), _scene.GetAll());
        }

        // User Kinds --------------------
        private class PointsSerializer : IGeoComponentSerializer
        {
            public string Name { get; init; } = "Points";


            public bool Has(IGeoEcsWorld world, ulong id) => world.TryGetExtraBuffer<Vector2>(id, out _);
            public void Write(IGeoEcsWorld world, ulong id, Utf8JsonWriter writer)
            {
                world.TryGetExtraBuffer<Vector2>(id, out var points);
                writer.WriteStartArray();
                foreach (var value in points.SelectMany(point => new[] { point.X, point.Y }))
                    writer.WriteNumberValue(value);
                writer.WriteEndArray();
            }

            public void Read(IGeoEcsWorld world, ulong id, JsonElement value)
            {
                var numbers = value.EnumerateArray().Select(each => each.GetSingle()).ToArray();
                if (numbers.Length % 2 != 0) throw new JsonException("A point has two numbers.");
                world.SetExtraBuffer<Vector2>(id, Enumerable.Range(0, numbers.Length / 2)
                    .Select(index => new Vector2(numbers[2 * index], numbers[2 * index + 1])).ToArray());
            }

            public void CollectReferences(IGeoEcsWorld world, ulong id, ICollection<ulong> references) { }
        }

        private class GuideSerializer : IGeoComponentSerializer
        {
            public string Name => "Guide";


            public bool Has(IGeoEcsWorld world, ulong id) => world.TryGetExtra<ulong>(id, out _);
            public void Write(IGeoEcsWorld world, ulong id, Utf8JsonWriter writer) =>
                writer.WriteNumberValue(world.TryGetExtra<ulong>(id, out var guide) ? guide : 0);
            public void Read(IGeoEcsWorld world, ulong id, JsonElement value) => world.SetExtra(id, value.GetUInt64());

            public void CollectReferences(IGeoEcsWorld world, ulong id, ICollection<ulong> references)
            {
                if (world.TryGetExtra<ulong>(id, out var guide)) references.Add(guide);
            }
        }

        private (ulong Shaper, ulong Guide, ulong Group) AddUserShaper()
        {
            var guide = _scene.AddLine(_scene.AddNode(0, 0), _scene.AddNode(8, 0));
            var shaper = _scene.World.NewId();
            _scene.World.Set(shaper, new ShaperData { Kind = "User.Freehand" });
            _scene.World.SetExtraBuffer<Vector2>(shaper, new[] { new Vector2(1, 2), new Vector2(3, 4) });
            _scene.World.SetExtra(shaper, guide);
            return (shaper, guide, Adaptor.CreateGroup(shaper));
        }

        [Test]
        public void AUserKindIsSavedWithItsOwnDataAndWhatItPointsTo()
        {
            var (shaper, guide, group) = AddUserShaper();
            Assert.Throws<NotSupportedException>(() => _system.Save(group), "Nobody knows the Kind.");
            _system.AddKind("User.Freehand", GeoEntity.Shaper, new PointsSerializer(), new GuideSerializer());

            var json = _system.Save(group);
            using var loaded = Load(json, out var system);
            AssertSame(loaded.GetAll(), _scene.GetAll());
            Assert.That(loaded.World.TryGetExtraBuffer<Vector2>(shaper, out var points), Is.True);
            Assert.That(points, Is.EqualTo(new[] { new Vector2(1, 2), new Vector2(3, 4) }));
            Assert.That(loaded.World.TryGetExtra<ulong>(shaper, out var loadedGuide) ? loadedGuide : 0,
                Is.EqualTo(guide));

            // Its data are inputs as well.
            system.Load(json);
            foreach (var (part, other) in new[]
                {
                    ("[1,2,3,4]", "[1,2,3,5]"), ("[1,2,3,4]", "[1,2,3]"), ("\"Points\"", "\"Lines\""),
                })
                Assert.Throws<ArgumentException>(() => system.Load(json.Replace(part, other)));
            Assert.Throws<ArgumentException>(() => Load(json.Replace("[1,2,3,4]", "[1,2,3]"), out _));
            Assert.Throws<ArgumentException>(() => Load(json.Replace("[1,2,3,4]", "\"\""), out _));
            Assert.Throws<ArgumentException>(() => Load(json.Replace($"\"Guide\":{guide}", "\"Guide\":999"), out _));

            GeoWorldScene Load(string text, out GeoSaveSystem target)
            {
                var scene = new GeoWorldScene();
                try
                {
                    target = new GeoSaveSystem(scene.World);
                    target.AddKind("User.Freehand", GeoEntity.Shaper, new PointsSerializer(), new GuideSerializer());
                    target.LoadWorld(_system.SaveWorld());
                    target.Load(text);
                    return scene;
                }
                catch
                {
                    scene.Dispose();
                    throw;
                }
            }
        }

        [Test]
        public void AUserKindCanHaveAllComponentsOfItsSort()
        {
            _system.AddKind("User.Sign", GeoEntity.Node);
            _system.AddKind("User.Track", GeoEntity.Segment);
            _system.AddKind("User.Car", GeoEntity.Tracer);
            var (planar, solid, bare) = (_scene.World.NewId(), _scene.World.NewId(), _scene.World.NewId());
            _scene.World.Set(planar, new NodeData { Kind = "User.Sign", PlanarPosition = new Vector2(1, 2) });
            _scene.World.Set(solid, new NodeData { Kind = "User.Sign", SolidPosition = new Vector3(1, 2, 3) });
            _scene.World.Set(bare, new NodeData { Kind = "User.Sign" });
            var (track, car) = (_scene.World.NewId(), _scene.World.NewId());
            _scene.World.Set(track, new SegmentData { Kind = "User.Track", Length = 5, Epsilon = 0.1f });
            _scene.World.Set(car, new TracerData { Kind = "User.Car", Segment = track,
                LocationBasis = LocationBasis.Segment, Location = new Location(2) });

            var json = _system.Save(Adaptor.CreateGroup(planar, solid, bare, car));
            using var loaded = new GeoWorldScene();
            var system = new GeoSaveSystem(loaded.World);
            foreach (var (kind, entity) in new[]
                { ("User.Sign", GeoEntity.Node), ("User.Track", GeoEntity.Segment), ("User.Car", GeoEntity.Tracer) })
                system.AddKind(kind, entity);
            system.LoadWorld(_system.SaveWorld());
            system.Load(json);
            AssertSame(loaded.GetAll(), _scene.GetAll());
        }

        [Test]
        public void DataWithoutASerializerIsNotLostInSilence()
        {
            var node = _scene.AddNode(1, 2);
            _scene.World.SetExtra(node, 7);
            var group = Adaptor.CreateGroup(node);
            Assert.Throws<NotSupportedException>(() => _system.Save(group));
        }

        [Test]
        public void AKindIsAddedOnceWithNamesOfItsOwn()
        {
            _system.AddKind("User.Freehand", GeoEntity.Shaper, new PointsSerializer());
            Assert.Throws<ArgumentException>(() => _system.AddKind("User.Freehand", GeoEntity.Shaper));
            Assert.Throws<ArgumentException>(() => _system.AddKind(GeoKinds.PlanarNode, GeoEntity.Node));
            Assert.Throws<ArgumentException>(() => _system.AddKind("", GeoEntity.Node));
            Assert.Throws<ArgumentException>(() => _system.AddKind("User.Group", GeoEntity.Group));
            Assert.Throws<ArgumentException>(() => _system.AddKind("User.Entry", GeoEntity.ShaperEntry));
            foreach (var name in new[] { "Id", "Kind", "Values", "references", "Points" })
                Assert.Throws<ArgumentException>(() => _system.AddKind("User.Other", GeoEntity.Shaper,
                    new PointsSerializer(), new PointsSerializer { Name = name }));
        }

        // Networks --------------------
        /// <summary>
        /// A line and a curve with a Route along both. A Tracer is on the Route and a Hold on the line.
        /// </summary>
        public class Network
        {
            public ulong Middle { get; init; }
            public ulong Line { get; init; }
            public ulong Curve { get; init; }
            public ulong Handle { get; init; }
            public ulong Shaper { get; init; }
            public ulong Entry { get; init; }
            public ulong Route { get; init; }
            public ulong Tracer { get; init; }
            public ulong Hold { get; init; }
            public ulong Path { get; init; }
            /// <summary>
            /// A Node that nothing is connected to.
            /// </summary>
            public ulong Lone { get; init; }
            public ulong Group { get; init; }
        }

        private Network AddNetwork()
        {
            var middle = new Planar.Node(new Vector2(8, 0));
            var line = new Planar.Segment(new Planar.Node(), middle);
            var curve = new Planar.Segment(new Planar.QuadraticBezierShaper().CreateEntry());
            curve.ShaperEntry.Handles.Add(new Planar.ControlHandle(new Vector2(12, 8)));
            curve.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 2f;
            curve.ConnectNode(BlackThunder.GeoSystem.Navigation.ConnectionSide.From, middle);
            curve.ConnectNode(BlackThunder.GeoSystem.Navigation.ConnectionSide.To, new Planar.Node(new Vector2(16, 0)));

            var route = new PlanarRoutes.Route();
            route.Append(new PlanarRoutes.SegmentView(line));
            route.Append(new PlanarRoutes.SegmentView(curve));
            var tracer = new Tracer<Vector2, float>();
            tracer.PlaceOnRoute(route, new Location(10));
            var hold = new PlanarRoutes.Hold();
            hold.MoveTo(line, new Location(2));

            var (handle, shaper) = (curve.ShaperEntry.Handles[0], curve.ShaperEntry.Shaper);
            var ids = _scene.Write(middle, line, curve, handle, shaper, route, tracer, hold);
            var path = _scene.World.NewId();
            _scene.World.Set(path, new PathData
            {
                Kind = GeoKinds.Path, From = _scene.Get<SegmentData>(ids[1]).From, Arrows = new[] { ids[1], ids[2] },
            });
            var lone = _scene.AddNode(30, 30);
            var entries = new List<ulong>();
            _scene.World.CollectIds(GeoEntity.ShaperEntry, entries);

            return new Network
            {
                Middle = ids[0], Line = ids[1], Curve = ids[2], Handle = ids[3], Shaper = ids[4],
                Entry = entries.Single(), Route = ids[5], Tracer = ids[6], Hold = ids[7], Path = path, Lone = lone,
                Group = Adaptor.CreateGroup(ids.Append(path).Append(lone).ToArray()),
            };
        }

        private static Planar.Segment CreateOffset(Planar.OffsetShaper shaper, float side)
        {
            var segment = new Planar.Segment(new Planar.Node(), new Planar.Node(), shaper.CreateEntry());
            segment.ShaperEntry.Values[Planar.OffsetShaper.FromSide] = side;
            segment.ShaperEntry.Values[Planar.OffsetShaper.ToSide] = side;
            return segment;
        }

        private void Delete(ulong target, params ulong[] others)
        {
            var edit = Adaptor.Open(others.Prepend(target).ToArray());
            edit.Get<IDisposable>(target).Dispose();
            edit.Apply();
        }

        // Files --------------------
        private GeoWorldScene LoadIntoNewWorld(out GeoSaveSystem system, params string[] files)
        {
            var scene = new GeoWorldScene();
            system = new GeoSaveSystem(scene.World);
            system.LoadWorld(_system.SaveWorld());
            foreach (var file in files) system.Load(file);
            return scene;
        }

        private static JsonNode Find(JsonNode file, string list, ulong id) =>
            file[list].AsArray().Single(each => each["Id"].GetValue<ulong>() == id);
        private static void Remove(JsonNode node, string name) => node.AsObject().Remove(name);

        private void AssertBroken(JsonNode file)
        {
            var before = _scene.GetAll();
            _scene.Changes.Clear();
            Assert.Throws<ArgumentException>(() => _system.Load(file.ToJsonString()));
            AssertSame(_scene.GetAll(), before);
            Assert.That(_scene.Changes, Is.Empty);
        }

        private static void AssertSame(
            SortedDictionary<ulong, GeoData> actual, SortedDictionary<ulong, GeoData> expected)
        {
            Assert.That(actual.Keys, Is.EqualTo(expected.Keys));
            foreach (var (id, data) in expected) Assert.That(actual[id], Is.EqualTo(data), $"{id}: {data.Kind}");
        }
    }
}
