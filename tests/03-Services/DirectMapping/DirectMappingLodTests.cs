using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BlackThunder.UniEngine.DirectMapping;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("DirectMapping")]
    public class DirectMappingLodTests
    {
        private static readonly int[] Places = Enumerable.Range(0, 2000).ToArray();

        private DirectMappingSpace _space;
        private int _lastId;


        [SetUp]
        public void SetUp() => (_space, _lastId) = (new DirectMappingSpace(), 0);

        [TearDown]
        public void TearDown() => _space.Dispose();

        // The picks depend on the ids, so every run has the same ones.
        private static Guid Id(int number) => new(number, 0, 0, new byte[8]);
        private Guid NextId() => Id(++_lastId);

        private static SourceTexture Source(string name) => new(new Dictionary<string, string> { ["color"] = name });
        private SingleTexture NewTexture(string name) => new(_space, Source(name), NextId(), name);
        private SingleModel NewModel(string path, ITexture texture = null) =>
            new(_space, new SourceModel(path), texture?.TextureStream, NextId(), path);

        // One picture or model for each of the levels, named after it: "a0 a2" for 0 and 2
        private LodTexture NewTextures(string name, params int[] levels)
        {
            var lod = new LodTexture(_space, NextId(), name);
            foreach (var level in levels) lod.Add(NewTexture($"{name}{level}").TextureStream, level);
            return lod;
        }

        private LodModel NewModels(string name, ITexture texture, params int[] levels)
        {
            var lod = new LodModel(_space, NextId(), name);
            foreach (var level in levels) lod.Add(NewModel($"{name}{level}", texture).ModelStream, level);
            return lod;
        }

        private SubjectModel NewGroup(params IModel[] models)
        {
            var group = new SubjectModel(_space, 5, NextId(), "group");
            foreach (var model in models) group.Add(model.ModelStream);
            return group;
        }

        private static string Name(SourceTexture texture) => texture?.TypeTextures["color"];
        private static string Show(IModel model, int level, int place = 0) => string.Join(" ",
            model.Get(place, level).Select(each => $"{each.ModelPath}:{Name(each.Texture) ?? "none"}"));

        // Levels --------------------
        // The window of the documents: a frame and a glass from near, and one simple model from far, whose picture
        // shows the whole window.
        [Test]
        public void AWindowKeepsItsGlassAtEveryLevel()
        {
            var kinds = new SubjectTexture(_space, 11, NextId());
            kinds.Add(NewTextures("clear", 0, 1).TextureStream, 7f);
            kinds.Add(NewTextures("dark", 0, 1).TextureStream, 3f);
            var window = new LodModel(_space);
            window.Add(NewGroup(NewModel("frame", NewTexture("steel")), NewModel("glass", kinds)).ModelStream, 0);
            window.Add(NewModel("simple", kinds).ModelStream, 1);

            var darkCount = 0;
            foreach (var place in Places)
            {
                var isDark = Show(window, 0, place) == "frame:steel glass:dark0";
                Assert.That(Show(window, 0, place), Is.EqualTo($"frame:steel glass:{(isDark ? "dark0" : "clear0")}"));
                Assert.That(Show(window, 1, place), Is.EqualTo($"simple:{(isDark ? "dark1" : "clear1")}"));
                Assert.That(window.Get(place), Is.EqualTo(window.Get(place, 0)));
                if (isDark) darkCount++;
            }

            Assert.That(darkCount, Is.InRange(500, 700));
        }

        [Test]
        public void APlaceKeepsItsKindOfWindowAtEveryLevel()
        {
            var kinds = new SubjectModel(_space, 3, NextId());
            kinds.Add(NewModels("a", null, 0, 1).ModelStream, 7f);
            kinds.Add(NewModels("b", null, 0, 1).ModelStream, 3f);
            var near = Places.Select(place => Show(kinds, 0, place)).ToArray();

            Assert.That(near.Distinct(), Is.EquivalentTo(new[] { "a0:none", "b0:none" }));
            Assert.That(Places.Select(place => Show(kinds, 1, place)),
                Is.EqualTo(near.Select(each => each.Replace("0", "1"))));
        }

        [TestCase(new[] { 0, 1 }, "0 1 1 1 1"), TestCase(new[] { 0, 2 }, "0 0 2 2 2")]
        [TestCase(new[] { 1, 3 }, "1 1 1 3 3"), TestCase(new[] { 2 }, "2 2 2 2 2")]
        public void AnEmptyLevelIsTakenFromTheNearerSide(int[] levels, string expected)
        {
            // Whatever the order in which they came
            foreach (var order in new[] { levels, levels.Reverse().ToArray() })
            {
                var (texture, model) = (NewTextures("", order), NewModels("", null, order));
                var requests = Enumerable.Range(0, 5).ToArray();
                Assert.That(string.Join(" ", requests.Select(level => Name(texture.Get(0, level)))),
                    Is.EqualTo(expected));
                Assert.That(string.Join(" ", requests.Select(level => model.Get(0, level).Single().ModelPath)),
                    Is.EqualTo(expected));
                Assert.That(texture.Streams.Select(texture.GetLevel), Is.EqualTo(levels));
            }
        }

        [Test]
        public void WithoutLevelsThereIsNothing()
        {
            var (texture, model) = (new LodTexture(_space), new LodModel(_space));
            Assert.That(texture.Get(0, 1), Is.Null);
            Assert.That(model.Get(0, 1), Is.Empty);

            // A model has its own texture then.
            var wall = new SingleModel(_space, new SourceModel("wall", Source("own")), texture.TextureStream);
            Assert.That(Show(wall, 1), Is.EqualTo("wall:own"));
        }

        // Models with their textures --------------------
        [TestCase(new[] { 0, 1 }, new[] { 0, 1, 2 }, 2, "m1:t1")]
        [TestCase(new[] { 0, 1, 2 }, new[] { 0, 1 }, 2, "m2:t1")]
        [TestCase(new[] { 0, 2 }, new[] { 0, 1, 2 }, 1, "m0:t0")]
        [TestCase(new[] { 1 }, new[] { 0, 1 }, 0, "m1:t1")]
        public void ATextureGoesByTheLevelOfItsModel(int[] models, int[] textures, int level, string expected) =>
            Assert.That(Show(NewModels("m", NewTextures("t", textures), models), level), Is.EqualTo(expected));

        [Test]
        public void EachPartOfAGroupHasALevelOfItsOwn()
        {
            var texture = NewTextures("t", 0, 1, 2);
            var group = NewGroup(NewModels("a", texture, 0, 1), NewModels("b", texture, 0, 1, 2));

            Assert.That(Show(group, 2), Is.EqualTo("a1:t1 b2:t2"));
        }

        [Test]
        public void WhatHasNoLevelsPassesThemOn()
        {
            var kinds = new SubjectTexture(_space);
            kinds.Add(NewTextures("t", 0, 1, 2).TextureStream);
            var group = NewGroup(NewGroup(NewModel("wall", kinds)));

            Assert.That(Enumerable.Range(0, 4).Select(level => Show(group, level)),
                Is.EqualTo(new[] { "wall:t0", "wall:t1", "wall:t2", "wall:t2" }));
        }

        [Test]
        public void LevelsInsideOfALevelGoByTheOneThatWasPicked()
        {
            var outer = new LodModel(_space);
            outer.Add(NewModel("near").ModelStream, 0);
            outer.Add(NewModels("far", null, 0, 1, 2, 3).ModelStream, 2);

            Assert.That(Enumerable.Range(0, 5).Select(level => Show(outer, level)),
                Is.EqualTo(new[] { "near:none", "near:none", "far2:none", "far2:none", "far2:none" }));
        }

        [Test]
        public void AnOverrideGoesByTheLevelOfEachModel()
        {
            var group = NewGroup(NewModels("a", null, 0, 1), NewModels("b", null, 0, 1, 2), NewModel("c"));
            group.TextureOverride = NewTextures("in", 0, 1, 2).TextureStream;
            Assert.That(Show(group, 2), Is.EqualTo("a1:in1 b2:in2 c:in2"));

            // An outer one goes first, but not where it has nothing.
            var outer = NewGroup(group);
            var cover = new LodTexture(_space);
            outer.TextureOverride = cover.TextureStream;
            Assert.That(Show(outer, 2), Is.EqualTo("a1:in1 b2:in2 c:in2"));
            cover.Add(NewTexture("out0").TextureStream, 0);
            cover.Add(NewTexture("out2").TextureStream, 2);
            Assert.That(Show(outer, 2), Is.EqualTo("a1:out0 b2:out2 c:out2"));
        }

        // Refusals --------------------
        [Test]
        public void LevelsBeginAtZero()
        {
            var (texture, model) = (NewTextures("t", 0), NewModels("m", null, 0));
            var group = NewGroup(model);
            var kinds = new SubjectTexture(_space);
            var other = NewTexture("other");
            Assert.That(() => texture.Add(other.TextureStream, -1), Throws.TypeOf<ArgumentOutOfRangeException>());
            foreach (var each in new ITexture[] { texture, other, kinds })
                Assert.That(() => each.Get(0, -1), Throws.TypeOf<ArgumentOutOfRangeException>());
            foreach (var each in new IModel[] { model, group, NewModel("wall") })
                Assert.That(() => each.Get(0, -1), Throws.TypeOf<ArgumentOutOfRangeException>());

            Assert.That(texture.Streams, Has.Count.EqualTo(1));
        }

        [Test]
        public void EachLevelAndEachStreamIsThereOnce()
        {
            var texture = NewTextures("t", 0, 2);
            var (known, other) = (texture.Streams[0], NewTexture("other").TextureStream);
            Assert.That(() => texture.Add(null, 1), Throws.ArgumentNullException);
            Assert.That(() => texture.Add(other, 2), Throws.ArgumentException);
            Assert.That(() => texture.Add(known, 1), Throws.ArgumentException);
            Assert.That(() => texture.Remove(other), Throws.ArgumentException);
            Assert.That(() => texture.GetLevel(other), Throws.ArgumentException);
            Assert.That(texture.Streams.Select(texture.GetLevel), Is.EqualTo(new[] { 0, 2 }));

            // What was refused is not connected.
            Assert.That(CountReceivers(other.Node), Is.Zero);
            Assert.That(CountReceivers(known.Node), Is.EqualTo(1));
        }

        [Test]
        public void LevelsCannotComeBackToThemselvesOrToAnotherSpace()
        {
            var (lod, group) = (new LodModel(_space), NewGroup());
            group.Add(lod.ModelStream);
            Assert.That(() => lod.Add(group.ModelStream, 0), Throws.InvalidOperationException);
            Assert.That(() => lod.Add(lod.ModelStream, 0), Throws.InvalidOperationException);
            using var other = new DirectMappingSpace();
            var stranger = new SingleModel(other, new SourceModel("wall"));
            Assert.That(() => lod.Add(stranger.ModelStream, 0), Throws.ArgumentException);
            Assert.That(lod.Streams, Is.Empty);

            lod.Add(NewModel("wall").ModelStream, 0);
            Assert.That(Show(group, 0), Is.EqualTo("wall:none"));
        }

        // Changes and ends --------------------
        [Test]
        public void EachChangeOfALevelIsHeardOnce()
        {
            var texture = NewTextures("t", 0, 1);
            var model = NewModels("m", texture, 0, 1);
            var heard = 0;
            var last = "";
            NewGroup(model).ModelStream.Subscribe(this).OnUpdated(() => (heard, last) = (heard + 1, Show(model, 5)));

            // Both models have the same texture, so the change comes on two ways.
            var far = NewTexture("far");
            texture.Add(far.TextureStream, 4);
            Assert.That((heard, last), Is.EqualTo((1, "m1:t1")));
            var simple = NewModel("simple", texture);
            model.Add(simple.ModelStream, 4);
            Assert.That((heard, last), Is.EqualTo((2, "simple:far")));
            far.Source = Source("farther");
            Assert.That((heard, last), Is.EqualTo((3, "simple:farther")));
            model.Remove(simple.ModelStream);
            Assert.That((heard, last), Is.EqualTo((4, "m1:t1")));

            simple.Source = new SourceModel("other");
            Assert.That(() => model.Add(simple.ModelStream, 1), Throws.ArgumentException);
            Assert.That(heard, Is.EqualTo(4));
        }

        [Test]
        public void ALevelThatEndsLeavesTheOthersWhereTheyAre()
        {
            var (texture, model) = (NewTextures("t", 0, 1, 2), new LodModel(_space));
            var parts = Enumerable.Range(0, 3).Select(level => NewModel($"m{level}", texture)).ToArray();
            for (int i = 0; i < 3; i++) model.Add(parts[i].ModelStream, i);
            var heard = 0;
            model.ModelStream.Subscribe(this).OnUpdated(() => heard++);

            parts[1].Dispose();
            Assert.That(heard, Is.EqualTo(1));
            Assert.That(Enumerable.Range(0, 3).Select(level => Show(model, level)),
                Is.EqualTo(new[] { "m0:t0", "m0:t0", "m2:t2" }));
            texture.Streams[2].Provider.Dispose();
            Assert.That((heard, Show(model, 2)), Is.EqualTo((2, "m2:t1")));

            // The level is free again.
            model.Add(NewModel("new", texture).ModelStream, 1);
            Assert.That(Show(model, 1), Is.EqualTo("new:t1"));
        }

        [Test]
        public void ReceiversAndProvidersOutliveTheLevels()
        {
            var (texture, near) = (NewTextures("t", 0), NewModel("near"));
            var (wall, lod) = (NewModel("wall", texture), new LodModel(_space));
            lod.Add(near.ModelStream, 0);
            var group = NewGroup(lod, near);
            var ends = 0;
            lod.ModelStream.Subscribe(this).OnDisposed(() => ends++);
            var picture = texture.Streams[0];

            texture.Dispose();
            lod.Dispose();
            lod.Dispose();
            Assert.That(ends, Is.EqualTo(1));
            Assert.That((Show(wall, 0), wall.TextureStream), Is.EqualTo(("wall:none", (TextureStream)null)));
            Assert.That(Show(group, 0), Is.EqualTo("near:none"));
            Assert.That(Name(picture.Get(0)), Is.EqualTo("t0"));
            Assert.That(CountReceivers(picture.Node), Is.Zero);
            Assert.That(CountReceivers(near.ModelStream.Node), Is.EqualTo(1));

            Assert.That(() => lod.Get(0), Throws.TypeOf<ObjectDisposedException>());
            Assert.That(() => lod.Add(near.ModelStream, 0), Throws.TypeOf<ObjectDisposedException>());
            Assert.That(() => lod.Remove(near.ModelStream), Throws.TypeOf<ObjectDisposedException>());
        }

        [Test]
        public void ARenewedIdChangesNoLevel()
        {
            var model = NewModels("m", NewTextures("t", 0, 1), 0, 1);
            foreach (var each in _space.Providers) each.RenewId();

            Assert.That((Show(model, 0), Show(model, 1)), Is.EqualTo(("m0:t0", "m1:t1")));
        }

        private static int CountReceivers(StreamNode node)
        {
            var field = typeof(StreamNode).GetField("_receivers", BindingFlags.Instance | BindingFlags.NonPublic);
            return ((ICollection)field.GetValue(node)).Count;
        }

        // Files --------------------
        // The levels of a window as they were published once. Later versions have to read them.
        private const string PublishedFile = @"{
  ""Version"": 1,
  ""Textures"": [
    {
      ""Id"": ""00000001-0000-0000-0000-000000000000"",
      ""Name"": ""유리"",
      ""Source"": {
        ""TypeTextures"": {
          ""color"": ""clear.png""
        },
        ""Size"": {
          ""X"": 1,
          ""Y"": 1
        }
      }
    },
    {
      ""Id"": ""00000002-0000-0000-0000-000000000000"",
      ""Name"": ""창 전체"",
      ""Source"": {
        ""TypeTextures"": {
          ""color"": ""window.png""
        },
        ""Size"": {
          ""X"": 1,
          ""Y"": 1
        }
      }
    }
  ],
  ""SubjectTextures"": [],
  ""Models"": [
    {
      ""Id"": ""00000004-0000-0000-0000-000000000000"",
      ""Name"": ""가까운 창"",
      ""ModelPath"": ""window.fbx"",
      ""TextureStream"": ""00000003-0000-0000-0000-000000000000""
    },
    {
      ""Id"": ""00000005-0000-0000-0000-000000000000"",
      ""Name"": ""간단한 창"",
      ""ModelPath"": ""window_far.fbx"",
      ""TextureStream"": ""00000003-0000-0000-0000-000000000000""
    }
  ],
  ""SubjectModels"": [],
  ""LodTextures"": [
    {
      ""Id"": ""00000003-0000-0000-0000-000000000000"",
      ""Name"": ""유리의 단계"",
      ""Levels"": [
        {
          ""Level"": 0,
          ""Id"": ""00000001-0000-0000-0000-000000000000""
        },
        {
          ""Level"": 2,
          ""Id"": ""00000002-0000-0000-0000-000000000000""
        }
      ]
    }
  ],
  ""LodModels"": [
    {
      ""Id"": ""00000006-0000-0000-0000-000000000000"",
      ""Name"": ""창의 단계"",
      ""Levels"": [
        {
          ""Level"": 0,
          ""Id"": ""00000004-0000-0000-0000-000000000000""
        },
        {
          ""Level"": 2,
          ""Id"": ""00000005-0000-0000-0000-000000000000""
        }
      ]
    }
  ]
}";

        private static string Published => PublishedFile.Replace("\r\n", "\n");

        private static string Swap(string file, string text, string replacement)
        {
            var index = file.IndexOf(text, StringComparison.Ordinal);
            Assert.That(index, Is.Not.Negative, text);
            return file.Remove(index, text.Length).Insert(index, replacement);
        }

        private static string[] ShowLevels(IModel model) =>
            Enumerable.Range(0, 4).Select(level => Show(model, level)).ToArray();

        [Test]
        public void PublishedLevelsStayReadable()
        {
            var window = (LodModel)_space.Load(Published)[Id(6)];
            Assert.That(ShowLevels(window), Is.EqualTo(new[]
            {
                "window.fbx:clear.png", "window.fbx:clear.png", "window_far.fbx:window.png",
                "window_far.fbx:window.png",
            }));
            Assert.That((window.Name, _space.Export()), Is.EqualTo(("창의 단계", Published)));

            // Also in files of their own, and with only what the window needs
            window.File = "house";
            using var other = DirectMappingSpace.Open(_space.Write());
            Assert.That(ShowLevels(other.Find<IModel>(Id(6))), Is.EqualTo(ShowLevels(window)));
            Assert.That(other.Export(new[] { other.Find<IProvider>(Id(6)) }), Is.EqualTo(Published));
            Assert.That(other.Export(new[] { other.Find<IProvider>(Id(1)) }), Does.Not.Contain("Lod"));
        }

        [TestCase("\"Level\": 2,\n          \"Id\": \"00000002", "\"Level\": 1,\n          \"Id\": \"00000002",
            "유리의 단계", TestName = "Other level of a texture")]
        [TestCase("\"Level\": 0,\n          \"Id\": \"00000004-0000-0000-0000-000000000000\"\n        },\n        {",
            "\"Level\": 1,\n          \"Id\": \"00000004-0000-0000-0000-000000000000\"\n        },\n        {",
            "창의 단계", TestName = "Other level of a model")]
        [TestCase("\"Level\": 0,\n          \"Id\": \"00000001-0000-0000-0000-000000000000\"\n        },\n        {"
            + "\n          ", "", "유리의 단계", TestName = "Level less")]
        public void EachDifferenceInTheLevelsIsAConflictThatCanBeTaken(string text, string replacement, string expected)
        {
            var window = (IModel)_space.Load(Published)[Id(6)];
            var changed = Swap(Published, text, replacement);
            var loading = _space.Read(changed);
            Assert.That(loading.Conflicts.Select(each => each.Present.Name), Is.EqualTo(new[] { expected }));

            loading.Conflicts[0].Choice = MappingChoice.TakeLoaded;
            loading.Apply();
            Assert.That(_space.Export(), Is.EqualTo(changed));
            using var other = new DirectMappingSpace();
            Assert.That(ShowLevels(window), Is.EqualTo(ShowLevels((IModel)other.Load(changed)[Id(6)])));
        }

        [Test]
        public void TheOrderOfTheLevelsIsNoDifference()
        {
            _space.Load(Published);
            const string near = "\"Level\": 0,\n          \"Id\": \"00000004-";
            const string far = "\"Level\": 2,\n          \"Id\": \"00000005-";
            var turned = Swap(Swap(Swap(Published, near, "near"), far, near), "near", far);

            Assert.That(_space.Read(turned).Conflicts, Is.Empty);
        }

        // What is there twice has levels of its own on both sides, although only a picture is different.
        [Test]
        public void KeepingBothKeepsTheLevelsOfBoth()
        {
            var present = (IModel)_space.Load(Published)[Id(6)];
            var before = ShowLevels(present);
            var loaded = (IModel)_space.Load(Published.Replace("window.png", "other.png"))[Id(6)];

            Assert.That(ShowLevels(present), Is.EqualTo(before));
            Assert.That(ShowLevels(loaded), Is.EqualTo(before.Select(each => each.Replace("window.png", "other.png"))));
        }

        [TestCase("\"Level\": 2", "\"Level\": -2", TestName = "Negative level")]
        [TestCase("\"Level\": 2", "\"Level\": 0", TestName = "Level twice")]
        [TestCase("\"Level\": 2", "\"Level\": 0.5", TestName = "Half a level")]
        [TestCase("\"Level\": 2,", "", TestName = "No level")]
        [TestCase("\"Level\": 2,\n          \"Id\": \"00000002", "\"Level\": 2,\n          \"Id\": \"00000001",
            TestName = "Stream twice")]
        [TestCase("\"Level\": 2,\n          \"Id\": \"00000002", "\"Level\": 2,\n          \"Id\": \"00000004",
            TestName = "Model for a level of a texture")]
        [TestCase("\"Level\": 2,\n          \"Id\": \"00000005", "\"Level\": 2,\n          \"Id\": \"00000001",
            TestName = "Texture for a level of a model")]
        [TestCase("\"Level\": 2,\n          \"Id\": \"00000005", "\"Level\": 2,\n          \"Id\": \"00000006",
            TestName = "Level in itself")]
        [TestCase("\"Level\": 2,\n          \"Id\": \"00000005", "\"Level\": 2,\n          \"Id\": \"00000009",
            TestName = "Level that is nowhere")]
        [TestCase("\"Levels\": [", "\"Levels\": [ null,", TestName = "Null for a level")]
        [TestCase("\"LodModels\": [", "\"LodModels\": [ null,", TestName = "Null in the list of models")]
        [TestCase("\"LodTextures\": [", "\"LodTextures\": [ null,", TestName = "Null in the list of textures")]
        public void BrokenLevelsLeaveNothingBehind(string text, string replacement)
        {
            var broken = Swap(Published, text, replacement);
            Assert.That(() => _space.Load(broken), Throws.ArgumentException.With.Property("ParamName").EqualTo("json"));
            Assert.That(_space.Providers, Is.Empty);
        }
    }
}
