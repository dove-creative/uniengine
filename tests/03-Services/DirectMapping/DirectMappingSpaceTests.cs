using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.Json.Serialization;
using BlackThunder.UniEngine.DirectMapping;
using BlackThunder.UniEngine.Utilities.Json;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("DirectMapping")]
    public class DirectMappingSpaceTests
    {
        private static readonly int[] Places = Enumerable.Range(0, 2000).ToArray();

        // A file that was published once. Later versions have to read it and pick the same.
        private const string PublishedFile = @"{
  ""Version"": 1,
  ""Textures"": [
    {
      ""Id"": ""00000001-0000-0000-0000-000000000000"",
      ""Name"": ""강철"",
      ""Source"": {
        ""TypeTextures"": {
          ""color"": ""steel.png"",
          ""normal"": ""steel_n.png""
        },
        ""Size"": {
          ""X"": 2,
          ""Y"": 0.5
        }
      }
    },
    {
      ""Id"": ""00000002-0000-0000-0000-000000000000"",
      ""Name"": ""맑은 유리"",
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
      ""Id"": ""00000003-0000-0000-0000-000000000000"",
      ""Name"": ""어두운 유리"",
      ""Source"": {
        ""TypeTextures"": {
          ""color"": ""dark.png""
        },
        ""Size"": {
          ""X"": 1,
          ""Y"": 1
        }
      }
    }
  ],
  ""SubjectTextures"": [
    {
      ""Id"": ""00000004-0000-0000-0000-000000000000"",
      ""Name"": ""유리 종류"",
      ""Seed"": 11,
      ""Streams"": [
        {
          ""Id"": ""00000002-0000-0000-0000-000000000000"",
          ""Key"": ""00000002-0000-0000-0000-000000000000"",
          ""Weight"": 7
        },
        {
          ""Id"": ""00000003-0000-0000-0000-000000000000"",
          ""Key"": ""00000009-0000-0000-0000-000000000000"",
          ""Weight"": 3
        }
      ]
    }
  ],
  ""Models"": [
    {
      ""Id"": ""00000005-0000-0000-0000-000000000000"",
      ""Name"": ""창틀"",
      ""ModelPath"": ""window.fbx#frame"",
      ""Texture"": {
        ""TypeTextures"": {
          ""color"": ""own.png""
        },
        ""Size"": {
          ""X"": 1,
          ""Y"": 1
        }
      },
      ""TextureStream"": ""00000001-0000-0000-0000-000000000000""
    },
    {
      ""Id"": ""00000006-0000-0000-0000-000000000000"",
      ""Name"": ""유리"",
      ""ModelPath"": ""window.fbx#glass"",
      ""TextureStream"": ""00000004-0000-0000-0000-000000000000""
    }
  ],
  ""SubjectModels"": [
    {
      ""Id"": ""00000007-0000-0000-0000-000000000000"",
      ""Name"": ""창"",
      ""Seed"": 5,
      ""Streams"": [
        {
          ""Id"": ""00000005-0000-0000-0000-000000000000"",
          ""Key"": ""00000005-0000-0000-0000-000000000000""
        },
        {
          ""Id"": ""00000006-0000-0000-0000-000000000000"",
          ""Key"": ""00000006-0000-0000-0000-000000000000""
        }
      ]
    }
  ]
}";

        private DirectMappingSpace _space;
        private DirectMappingSpace _other;


        [SetUp]
        public void SetUp() => (_space, _other) = (new DirectMappingSpace(), new DirectMappingSpace());

        [TearDown]
        public void TearDown()
        {
            _space.Dispose();
            _other.Dispose();
        }

        private static string Published => PublishedFile.Replace("\r\n", "\n");
        private static Guid Id(int number) => new(number, 0, 0, new byte[8]);
        private static T Find<T>(DirectMappingSpace space, string name) where T : IProvider =>
            space.Providers.OfType<T>().Single(each => each.Name == name);

        private static SourceTexture Source(string name) =>
            new(new Dictionary<string, string> { ["color"] = $"{name}.png" });
        private SingleTexture NewTexture(string name) => new(_space, Source(name), name: name);
        private ModelStream NewModel(string path, ITexture texture) =>
            new SingleModel(_space, new SourceModel(path), texture.TextureStream).ModelStream;

        // Everything that a place gets, down to the files and sizes.
        private static string Show(IModel model, int place) => string.Join("; ", model.Get(place).Select(each =>
            $"{each.ModelPath} {string.Join(",", each.Texture?.TypeTextures ?? new Dictionary<string, string>())}"
            + $" {each.Texture?.Size}"));
        private static string[] ShowAll(IModel model) => Places.Select(place => Show(model, place)).ToArray();

        // Round trips --------------------
        [Test]
        public void ALoadedWindowIsTheSameAtEveryPlace()
        {
            var (steel, clear, dark, gold) =
                (NewTexture("steel"), NewTexture("clear"), NewTexture("dark"), NewTexture("gold"));
            var glassKinds = new SubjectTexture(_space);
            glassKinds.Add(dark.TextureStream, 0.3f);
            glassKinds.Add(clear.TextureStream, 0.7f);
            var plain = new SubjectTexture(_space);
            plain.Add(steel.TextureStream);
            plain.Add(glassKinds.TextureStream);
            var kinds = new SubjectModel(_space, name: "kinds");
            for (int i = 0; i < 3; i++)
            {
                var window = new SubjectModel(_space);
                window.Add(NewModel($"{i}#frame", plain));
                window.Add(NewModel($"{i}#glass", glassKinds));
                window.Add(new SingleModel(_space, new SourceModel($"{i}#seal", gold.Source)).ModelStream);
                if (i == 2) window.TextureOverride = gold.TextureStream;
                kinds.Add(window.ModelStream, i + 1f / 3f);
            }

            var loaded = _other.Load(_space.Export());

            var copy = (SubjectModel)loaded[kinds.Id];
            Assert.That((copy.Id, copy.Seed, copy.Space), Is.EqualTo((kinds.Id, kinds.Seed, _other)));
            Assert.That(ShowAll(copy), Is.EqualTo(ShowAll(kinds)));
            Assert.That(ShowAll(copy).Distinct().Count(), Is.GreaterThan(3));
            Assert.That(loaded, Has.Count.EqualTo(3 + 9 + 1 + 2 + 4));
            Assert.That(_other.Providers, Is.EquivalentTo(loaded.Values));
        }

        [Test]
        public void APublishedFileStaysReadableAndPicksTheSame()
        {
            var loaded = _space.Load(Published);
            var window = (SubjectModel)loaded[Id(7)];

            Assert.That(loaded.Keys, Is.EquivalentTo(Enumerable.Range(1, 7).Select(Id)));
            Assert.That(loaded.All(each => each.Key == each.Value.Id));
            Assert.That(Show(window, 0), Does.StartWith(
                "window.fbx#frame [color, steel.png],[normal, steel_n.png] <2, 0.5>; window.fbx#glass [color, "));
            var glass = string.Concat(Enumerable.Range(-2, 32).Select(place =>
                window.Get(place)[1].Texture.TypeTextures["color"][0]));
            Assert.That(glass, Is.EqualTo("cccccdcdcccccccccccccddcccddcccc"));
            Assert.That(_space.Export(), Is.EqualTo(Published));

            _space.Find<SingleModel>(Id(5)).TextureStream = null;
            Assert.That(Show(window, 0), Does.StartWith("window.fbx#frame [color, own.png]"));
        }

        [Test]
        public void ARenewedIdKeepsThePicksInTheFile()
        {
            _space.Load(Published);
            var (window, glassKinds) = (Find<SubjectModel>(_space, "창"), Find<SubjectTexture>(_space, "유리 종류"));
            var before = ShowAll(window);
            foreach (var each in _space.Providers) each.RenewId();

            _other.Load(_space.Export());
            Assert.That(ShowAll(Find<SubjectModel>(_other, "창")), Is.EqualTo(before));
            Assert.That(Find<SubjectTexture>(_other, "유리 종류").Id, Is.EqualTo(glassKinds.Id));
            Assert.That(glassKinds.Id, Is.Not.EqualTo(Id(4)));
        }

        [Test]
        public void AnExportHasWhatTheObjectsReceiveFromAndNoMore()
        {
            var (steel, _) = (NewTexture("steel"), NewTexture("unused"));
            var frame = new SingleModel(_space, new SourceModel("frame"), steel.TextureStream);
            new SubjectModel(_space).Add(frame.ModelStream);

            var loaded = _other.Load(_space.Export(new[] { frame }));
            Assert.That(loaded.Keys, Is.EquivalentTo(new[] { steel.Id, frame.Id }));
            Assert.That(_other.Load(_space.Export(new IProvider[] { frame, steel, frame })), Has.Count.EqualTo(2));
            Assert.That(_other.Load(_space.Export(Array.Empty<IProvider>())), Is.Empty);
            Assert.That(_other.Providers, Has.Count.EqualTo(2));
        }

        // Objects of the space --------------------
        // The house of the file above without its materials, as it is in a space where they have a file of their own
        private static string House
        {
            get
            {
                using var space = new DirectMappingSpace();
                space.Load(Published);
                foreach (var each in space.Providers.OfType<ITexture>()) each.File = "materials";
                return space.Write()[DirectMappingSpace.DefaultFile];
            }
        }

        [Test]
        public void AJsonMayUseWhatTheSpaceHas()
        {
            _space.Load(Published);
            foreach (var each in _space.Find<SubjectModel>(Id(7)).Streams.ToArray()) each.Provider.Dispose();
            _space.Find<SubjectModel>(Id(7)).Dispose();
            Assert.That(House, Does.Not.Contain("steel.png").And.Not.Contain("맑은 유리"));

            var house = (SubjectModel)_space.Load(House, "house")[Id(7)];
            _other.Load(Published);
            Assert.That(ShowAll(house), Is.EqualTo(ShowAll(_other.Find<SubjectModel>(Id(7)))));
            Assert.That(_space.Providers, Has.Count.EqualTo(7));

            var heard = 0;
            house.ModelStream.Subscribe(this).OnUpdated(() => heard++);
            Find<SingleTexture>(_space, "강철").Source = Source("gold");
            Assert.That(heard, Is.EqualTo(1));
            Assert.That(Show(house, 0), Does.StartWith("window.fbx#frame [color, gold.png]"));
        }

        [Test]
        public void WhatIsMissingIsNamedWithThoseWhoNeedIt()
        {
            _space.Load(_other.Load(Published)[Id(1)].Space.Export(new[] { _other.Find<ITexture>(Id(1)) }));

            Assert.That(() => _space.Read(House), Throws.ArgumentException
                .With.Message.Contains($"{Id(4)}").And.Message.Contains($"'유리' ({Id(6)})")
                .And.Message.Not.Contains("창틀").And.Property("ParamName").EqualTo("json"));
            Assert.That(_space.Providers, Has.Count.EqualTo(1));
        }

        // Ids that are there already --------------------
        [Test]
        public void TheSameContentsBecomeOneWithoutAQuestion()
        {
            var first = _space.Load(Published);
            first[Id(1)].Name = "내 강철";
            // The order of the roles and of what is picked does not count, and a key may be left out.
            var other = Swap(Published, "\"color\": \"steel.png\",\n          \"normal\": \"steel_n.png\"",
                "\"normal\": \"steel_n.png\",\n          \"color\": \"steel.png\"");
            other = Swap(other, $"          \"Key\": \"{Id(2)}\",\n", "");
            var clear = $"\"Id\": \"{Id(2)}\",\n          \"Weight\": 7";
            var dark = $"\"Id\": \"{Id(3)}\",\n          \"Key\": \"{Id(9)}\",\n          \"Weight\": 3";
            other = Swap(Swap(Swap(other, clear, "\"clear\""), dark, clear), "\"clear\"", dark);
            var loading = _space.Read(other);
            Assert.That(loading.Conflicts, Is.Empty);

            Assert.That(loading.Apply(), Is.EquivalentTo(first));
            Assert.That(_space.Providers, Has.Count.EqualTo(7));
            Assert.That(first[Id(1)].Name, Is.EqualTo("내 강철"));
        }

        private static string Swap(string file, string text, string replacement)
        {
            var index = file.IndexOf(text, StringComparison.Ordinal);
            Assert.That(index, Is.Not.Negative, text);
            return file.Remove(index, text.Length).Insert(index, replacement);
        }

        // Each of them changes one value in the file, at the first place where the text is found.
        [TestCase("steel_n.png", "bumps.png", "강철", TestName = "Other path")]
        [TestCase("\"normal\"", "\"height\"", "강철", TestName = "Other role")]
        [TestCase("\"Y\": 0.5", "\"Y\": 0.75", "강철", TestName = "Other size")]
        [TestCase("\"Seed\": 11", "\"Seed\": 12", "유리 종류", TestName = "Other Seed of textures")]
        [TestCase("\"Weight\": 7", "\"Weight\": 2", "유리 종류", TestName = "Other weight")]
        [TestCase("\"Key\": \"00000009", "\"Key\": \"00000008", "유리 종류", TestName = "Other key")]
        [TestCase("window.fbx#frame", "door.fbx", "창틀", TestName = "Other model")]
        [TestCase("own.png", "mine.png", "창틀", TestName = "Other texture of a model")]
        [TestCase("\"TextureStream\": \"00000001", "\"TextureStream\": \"00000003", "창틀",
            TestName = "Other connection")]
        [TestCase(",\n      \"TextureStream\": \"00000001-0000-0000-0000-000000000000\"", "", "창틀",
            TestName = "No connection")]
        [TestCase("\"Seed\": 5", "\"Seed\": 6", "창", TestName = "Other Seed of models")]
        [TestCase("\n        }\n      ]\n    }\n  ]\n}",
            "\n        }\n      ],\n      \"TextureOverride\": \"00000001-0000-0000-0000-000000000000\"\n    }\n  ]\n}",
            "창", TestName = "Override")]
        public void EachDifferenceIsAConflictThatCanBeTaken(string text, string replacement, string expected)
        {
            _space.Load(Published);
            var changed = Swap(Published, text, replacement);
            var loading = _space.Read(changed);
            Assert.That(loading.Conflicts.Select(each => each.Present.Name), Is.EqualTo(new[] { expected }));

            loading.Conflicts[0].Choice = MappingChoice.TakeLoaded;
            loading.Apply();
            Assert.That(_space.Export(), Is.EqualTo(changed));
            _other.Load(changed);
            Assert.That(ShowAll(Find<SubjectModel>(_space, "창")), Is.EqualTo(ShowAll(Find<SubjectModel>(_other, "창"))));
        }

        // Another dark glass and another steel, in a file that is the same apart from that
        private static string Changed => Published.Replace("dark.png", "black.png").Replace("steel.png", "rust.png");

        [Test]
        public void ConflictsShowBothSidesAndChangeNothing()
        {
            _space.Load(Published);
            var window = Find<SubjectModel>(_space, "창");
            var before = ShowAll(window);
            var loading = _space.Read(Changed);

            var names = loading.Conflicts.Select(each => each.Present.Name);
            Assert.That(names, Is.EqualTo(new[] { "강철", "어두운 유리" }));
            var steel = loading.Conflicts[0];
            Assert.That(steel.Present, Is.SameAs(_space.Find<IProvider>(Id(1))));
            Assert.That(((SingleTexture)steel.Loaded).Source.TypeTextures["color"], Is.EqualTo("rust.png"));
            Assert.That((steel.CanMerge, steel.Choice), Is.EqualTo((true, MappingChoice.KeepBoth)));
            Assert.That(() => steel.Choice = (MappingChoice)3, Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(_space.Providers, Has.Count.EqualTo(7));
            Assert.That(ShowAll(window), Is.EqualTo(before));
        }

        [Test]
        public void KeepingBothChangesNoLook()
        {
            _space.Load(Published);
            _other.Load(Changed);
            var (window, strange) = (Find<SubjectModel>(_space, "창"), Find<SubjectModel>(_other, "창"));
            var (before, expected) = (ShowAll(window), ShowAll(strange));
            var loaded = _space.Load(Changed);

            Assert.That(ShowAll(window), Is.EqualTo(before));
            Assert.That(ShowAll((IModel)loaded[Id(7)]), Is.EqualTo(expected).And.Not.EqualTo(before));
            // The clear glass is the same, and everything else has something in it that is not.
            Assert.That(_space.Providers, Has.Count.EqualTo(7 + 6));
            Assert.That(loaded[Id(2)], Is.SameAs(_space.Find<IProvider>(Id(2))));
            foreach (var number in new[] { 1, 3, 4, 5, 6, 7 })
                Assert.That(loaded[Id(number)].Id, Is.Not.EqualTo(Id(number)));

            // What came in stays the same in files as well.
            using var third = new DirectMappingSpace();
            var again = third.Load(_space.Export(new[] { loaded[Id(7)] }));
            Assert.That(ShowAll((IModel)again[loaded[Id(7)].Id]), Is.EqualTo(expected));
        }

        [Test]
        public void KeepingThePresentOneChangesWhatWasLoaded()
        {
            _space.Load(Published);
            var window = Find<SubjectModel>(_space, "창");
            var before = ShowAll(window);
            var loading = _space.Read(Changed);
            foreach (var each in loading.Conflicts) each.Choice = MappingChoice.KeepPresent;

            Assert.That(loading.Apply()[Id(7)], Is.SameAs(window));
            Assert.That(ShowAll(window), Is.EqualTo(before));
            Assert.That(_space.Providers, Has.Count.EqualTo(7));
        }

        [Test]
        public void TakingTheLoadedOneChangesWhatIsThere()
        {
            _space.Load(Published);
            _other.Load(Changed);
            var window = Find<SubjectModel>(_space, "창");
            var heard = new List<string>();
            window.ModelStream.Subscribe(this).OnUpdated(() => heard.Add(Show(window, 3)));
            var loading = _space.Read(Changed.Replace("\"Name\": \"강철\"", "\"Name\": \"녹슨 강철\""));
            foreach (var each in loading.Conflicts) each.Choice = MappingChoice.TakeLoaded;

            Assert.That(loading.Apply()[Id(7)], Is.SameAs(window));
            Assert.That(ShowAll(window), Is.EqualTo(ShowAll(Find<SubjectModel>(_other, "창"))));
            Assert.That(_space.Providers, Has.Count.EqualTo(7));
            Assert.That(_space.Find<IProvider>(Id(1)).Name, Is.EqualTo("녹슨 강철"));
            // Two textures changed, and the window hears of both together.
            Assert.That(heard, Is.EqualTo(new[] { Show(window, 3) }));
        }

        [Test]
        public void EachConflictHasItsOwnChoice()
        {
            _space.Load(Published);
            var window = Find<SubjectModel>(_space, "창");
            var loading = _space.Read(Changed);
            loading.Conflicts[0].Choice = MappingChoice.TakeLoaded;
            var loaded = (SubjectModel)loading.Apply()[Id(7)];

            Assert.That(loaded, Is.Not.SameAs(window));
            foreach (var place in Places)
            {
                var (mine, theirs) = (window.Get(place), loaded.Get(place));
                Assert.That(theirs[0], Is.EqualTo(mine[0]));
                Assert.That(mine[0].Texture.TypeTextures["color"], Is.EqualTo("rust.png"));
                Assert.That(theirs[1].Texture.TypeTextures["color"], Is.EqualTo(
                    mine[1].Texture.TypeTextures["color"].Replace("dark", "black")));
            }
        }

        // Groups and models with other contents, which are taken over as a whole
        [Test]
        public void GroupsAndModelsCanBeTakenToo()
        {
            _space.Load(Published);
            var glassKinds = Find<SubjectTexture>(_space, "유리 종류");
            glassKinds.SetWeight(Find<SingleTexture>(_space, "맑은 유리").TextureStream, 1f);
            var frame = Find<SingleModel>(_space, "창틀");
            frame.Source = new SourceModel("other");
            frame.TextureStream = null;
            var window = Find<SubjectModel>(_space, "창");
            window.Remove(frame.ModelStream);
            window.TextureOverride = Find<SingleTexture>(_space, "강철").TextureStream;
            var loading = _space.Read(Published);
            Assert.That(loading.Conflicts.Select(each => each.Present), Is.EqualTo(new IProvider[]
            {
                glassKinds, frame, window,
            }));

            foreach (var each in loading.Conflicts) each.Choice = MappingChoice.TakeLoaded;
            loading.Apply();
            _other.Load(Published);
            Assert.That(ShowAll(window), Is.EqualTo(ShowAll(Find<SubjectModel>(_other, "창"))));
            Assert.That(window.TextureOverride, Is.Null);
            Assert.That(_space.Read(Published).Conflicts, Is.Empty);
        }

        [Test]
        public void OtherKindsWithTheSameIdStayTwo()
        {
            var texture = new SingleTexture(_space, Source("mine"), Id(7));
            var loading = _space.Read(Published);
            var conflict = loading.Conflicts.Single();
            Assert.That(conflict.CanMerge, Is.False);
            Assert.That(() => conflict.Choice = MappingChoice.KeepPresent, Throws.InvalidOperationException);
            Assert.That(() => conflict.Choice = MappingChoice.TakeLoaded, Throws.InvalidOperationException);

            Assert.That(loading.Apply()[Id(7)], Is.InstanceOf<SubjectModel>());
            Assert.That(_space.Find<ITexture>(Id(7)), Is.SameAs(texture));
        }

        // Here a holds b, and in the file b holds a.
        [Test]
        public void ChoicesThatMakeALoopAreRefused()
        {
            SubjectModel New(DirectMappingSpace space, int id) => new(space, 1, Id(id));
            var (a, b) = (New(_space, 1), New(_space, 2));
            a.Add(b.ModelStream);
            var (otherA, otherB) = (New(_other, 1), New(_other, 2));
            otherB.Add(otherA.ModelStream);
            var loading = _space.Read(_other.Export());
            Assert.That(loading.Conflicts.Select(each => each.Present), Is.EquivalentTo(new[] { a, b }));

            loading.Conflicts.Single(each => each.Present == b).Choice = MappingChoice.TakeLoaded;
            loading.Conflicts.Single(each => each.Present == a).Choice = MappingChoice.KeepPresent;
            Assert.That(() => loading.Apply(), Throws.InvalidOperationException);
            Assert.That((a.Streams.Count, b.Streams.Count, _space.Providers.Count), Is.EqualTo((1, 0, 2)));

            // Both of them turned around is fine, though no single step would be.
            loading.Conflicts.Single(each => each.Present == a).Choice = MappingChoice.TakeLoaded;
            loading.Apply();
            Assert.That((a.Streams.Count, b.Streams.Single()), Is.EqualTo((0, a.ModelStream)));
        }

        [Test]
        public void ASpaceThatChangedMeanwhileIsReadAgain()
        {
            _space.Load(Published);
            var loading = _space.Read(Published);
            Find<SingleTexture>(_space, "강철").Source = Source("gold");
            Assert.That(() => loading.Apply(), Throws.InvalidOperationException);
            Assert.That(_space.Providers, Has.Count.EqualTo(7));

            loading = _space.Read(Published);
            loading.Apply();
            Assert.That(() => loading.Apply(), Throws.InvalidOperationException);
        }

        // A group of this space has its dark glass, and the JSON one of its own with the same id.
        [Test]
        public void AGroupOfTheSpaceIsNotMixedUpWithTheJson()
        {
            _space.Load(Published);
            var kinds = Find<SubjectTexture>(_space, "유리 종류");
            _other.Load(Changed);
            var otherKinds = Find<SubjectTexture>(_other, "유리 종류");
            var black = Find<SingleTexture>(_other, "어두운 유리");
            var model = new SingleModel(_other, new SourceModel("both"), otherKinds.TextureStream, Id(20));
            foreach (var each in _other.Providers) each.File = "others";
            (model.File, black.File) = ("house", "house");
            var file = _other.Write()["house"];

            var loading = _space.Read(file);
            Assert.That(loading.Conflicts.Single().Present.Name, Is.EqualTo("어두운 유리"));
            var loaded = (IModel)loading.Apply()[Id(20)];
            foreach (var place in Places) Assert.That(loaded.Get(place)[0].Texture, Is.SameAs(kinds.Get(place)));
        }

        // Refusals --------------------
        [Test]
        public void OnlyObjectsOfTheSpaceAreExported()
        {
            var (steel, ended, stranger) = (NewTexture("steel"), NewTexture("ended"), new SubjectModel(_other));
            ended.Dispose();

            Assert.That(() => _space.Export(new IProvider[] { null }), Throws.ArgumentException);
            Assert.That(() => _space.Export(new[] { ended }), Throws.ArgumentException);
            Assert.That(() => _space.Export(new[] { stranger }), Throws.ArgumentException);
            Assert.That(() => _space.Export(new IProvider[] { steel, stranger }), Throws.ArgumentException);
            Assert.That(() => _space.Read(null), Throws.ArgumentNullException);
        }

        // Each of them changes the first place where the text is found in the JSON of a house. The house uses the steel
        // of the space.
        [TestCase("{", "", TestName = "No JSON")]
        [TestCase("\"Version\": 1", "\"Version\": 2, \"New\": 3", TestName = "Later version")]
        [TestCase("\"Version\": 1", "\"Version\": 0", TestName = "Earlier version")]
        [TestCase("\"Version\": 1,", "", TestName = "No version")]
        [TestCase("\"Seed\": 11", "\"Seed\": 11, \"Sed\": 12", TestName = "Unknown value")]
        [TestCase("\"Seed\": 11", "\"Seed\": 11, \"Seed\": 12", TestName = "Value twice")]
        [TestCase("\"Seed\": 11,", "", TestName = "Missing value")]
        [TestCase("\"Seed\": 11", "\"Seed\": 1.5", TestName = "Wrong number")]
        [TestCase("\"color\": \"clear.png\"", "\"color\": null", TestName = "No path")]
        [TestCase("\"color\": \"clear.png\"", "\"color\": \"a\", \"color\": \"b\"", TestName = "Role twice")]
        [TestCase("\"X\": 1", "\"X\": 0", TestName = "No size")]
        [TestCase("\"ModelPath\": \"window.fbx#frame\"", "\"ModelPath\": \" \"", TestName = "Blank path")]
        [TestCase("\"Weight\": 7", "\"Weight\": -7", TestName = "Negative weight")]
        [TestCase("\"Weight\": 7", "\"Weight\": 1e99", TestName = "Endless weight")]
        [TestCase("\"Weight\": 7", "\"Weight\": null", TestName = "Only some weights")]
        [TestCase("\"Id\": \"00000002", "\"Id\": \"00000000", TestName = "Empty id")]
        [TestCase("\"Id\": \"00000002", "\"Id\": \"00000003", TestName = "Id twice")]
        [TestCase("\"Id\": \"00000002", "\"Id\": \"x", TestName = "No id")]
        [TestCase("\"TextureStream\": \"00000004", "\"TextureStream\": \"00000008", TestName = "Points to nothing")]
        [TestCase("\"TextureStream\": \"00000004", "\"TextureStream\": \"00000005", TestName = "Points to a model")]
        [TestCase("\"Key\": \"00000009", "\"Key\": \"00000002", TestName = "Key twice")]
        [TestCase("\"Id\": \"00000006-0000-0000-0000-000000000000\",\n          \"Key\"",
            "\"Id\": \"00000007-0000-0000-0000-000000000000\",\n          \"Key\"", TestName = "Loop")]
        [TestCase("\"Models\": [", "\"Models\": [ null,", TestName = "Null in a list")]
        public void ABrokenFileLeavesNothingBehind(string text, string replacement)
        {
            _other.Load(Published);
            var steel = _other.Find<SingleTexture>(Id(1));
            _space.Load(_other.Export(new[] { steel }));
            steel.File = "materials";
            var file = _other.Write()[DirectMappingSpace.DefaultFile];
            var broken = Swap(file, text, replacement);

            Assert.That(() => _space.Load(broken), Throws.ArgumentException.With.Property("ParamName").EqualTo("json"));
            Assert.That(_space.Providers, Has.Count.EqualTo(1));
            Assert.That(CountReceivers(_space.Find<ITexture>(Id(1))), Is.Zero);

            // The same file is fine without the change.
            _space.Load(file);
            Assert.That(CountReceivers(_space.Find<ITexture>(Id(1))), Is.EqualTo(1));
        }

        [TestCase("null"), TestCase("[]"), TestCase(""), TestCase("{ \"Version\": 1, \"Models\": null }")]
        public void OtherTextsAreNoFiles(string text) => Assert.That(() => _space.Read(text),
            Throws.ArgumentException.With.Property("ParamName").EqualTo("json"));

        [Test]
        public void ListsThatAreNotThereAreEmpty() => Assert.That(_space.Load("{ \"Version\": 1 }"), Is.Empty);

        // For files that people write themselves. A key that another one has already is refused and not replaced,
        // because a new one would pick differently on each computer.
        [Test]
        public void AKeyThatIsNotThereIsTheId()
        {
            string Drop(int number) => Published.Replace($"          \"Key\": \"{Id(number)}\",\n", "");
            Assert.That(Drop(2), Is.Not.EqualTo(Published));
            _space.Load(Drop(2));
            Assert.That(_space.Export(), Is.EqualTo(Published));
            Assert.That(_space.Read(Published).Conflicts, Is.Empty);

            var taken = Swap(Drop(9), $"\"Key\": \"{Id(2)}\"", $"\"Key\": \"{Id(3)}\"");
            Assert.That(() => _other.Load(taken), Throws.ArgumentException);
        }

        [Test]
        public void TheMessageTellsWhichObjectIsBroken() => Assert.That(
            () => _space.Load(Published.Replace("\"Weight\": 7", "\"Weight\": -7")),
            Throws.ArgumentException.With.Message.Contains($"'유리 종류' ({Id(4)})"));

        // Without it, a build of Unity would lose what only the serializer uses, and read files wrong.
        [Test]
        public void EverythingInAFileIsKeptInBuilds()
        {
            var types = typeof(MappingFile).Assembly.GetTypes().Where(type =>
                type.Namespace == typeof(MappingFile).Namespace
                && type.GetProperties().Any(property => property.IsDefined(typeof(JsonRequiredAttribute))));
            Assert.That(types.Count(), Is.EqualTo(14));
            foreach (var type in types)
            {
                Assert.That(type.IsDefined(typeof(PreserveAttribute), false), type.Name);
                foreach (var property in type.GetProperties().Where(property => property.CanWrite))
                    Assert.That(property.IsDefined(typeof(PreserveAttribute)), $"{type.Name}.{property.Name}");
            }
        }

        private static int CountReceivers(ITexture texture)
        {
            var field = typeof(StreamNode).GetField("_receivers", BindingFlags.Instance | BindingFlags.NonPublic);
            return ((ICollection)field.GetValue(texture.TextureStream.Node)).Count;
        }
    }
}
