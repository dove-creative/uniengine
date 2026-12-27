using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BlackThunder.UniEngine.DirectMapping;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    /// <summary>
    /// Spaces as folders with one JSON for each file and space.dmap for the space itself.
    /// </summary>
    [TestFixture, Category("DirectMapping")]
    public class DirectMappingFolderTests
    {
        private static readonly int[] Places = Enumerable.Range(0, 200).ToArray();

        private readonly List<DirectMappingSpace> _spaces = new();
        private string _root;
        private string _folder;
        private DirectMappingSpace _space;
        private SingleTexture _steel;
        private SubjectTexture _glassKinds;
        private SingleModel _frame;
        private SubjectModel _window;


        // A town with its materials in one file and a window in another, which comes first in the alphabet
        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(TestContext.CurrentContext.WorkDirectory, "Spaces", Guid.NewGuid().ToString("N"));
            _folder = Path.Combine(_root, "동네");
            _space = Keep(new DirectMappingSpace());
            _steel = NewTexture(1, "steel");
            _glassKinds = new SubjectTexture(_space, 11, Id(4), "유리 종류", "재료");
            _glassKinds.Add(NewTexture(2, "clear").TextureStream, 7f);
            _glassKinds.Add(NewTexture(3, "dark").TextureStream, 3f);
            _frame = new SingleModel(_space, new SourceModel("w#frame"), _steel.TextureStream, Id(5), "창틀", "집 A");
            var pane = new SourceModel("w#glass");
            var glass = new SingleModel(_space, pane, _glassKinds.TextureStream, Id(6), "유리", "집 A");
            _window = new SubjectModel(_space, 5, Id(7), "창", "집 A");
            _window.Add(_frame.ModelStream);
            _window.Add(glass.ModelStream);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var each in _spaces) each.Dispose();
            _spaces.Clear();
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        private DirectMappingSpace Keep(DirectMappingSpace space)
        {
            _spaces.Add(space);
            return space;
        }

        private DirectMappingSpace Open(params string[] copies) => Keep(DirectMappingSpace.Open(_folder, copies));

        private static Guid Id(int number) => new(number, 0, 0, new byte[8]);
        private static SourceTexture Source(string name) =>
            new(new Dictionary<string, string> { ["color"] = $"{name}.png" });
        private SingleTexture NewTexture(int id, string name) => new(_space, Source(name), Id(id), name, "재료");

        private static string[] ShowAll(IModel model) => Places.Select(place => string.Join("; ", model.Get(place)
            .Select(each => $"{each.ModelPath} {each.Texture?.TypeTextures["color"]}"))).ToArray();
        private static string[] ShowWindow(DirectMappingSpace space) => ShowAll(space.Find<SubjectModel>(Id(7)));

        private string GetPath(string name) =>
            Path.Combine(_folder, name == "space" ? DirectMappingSpace.SpaceFile : $"{name}.json");
        private string ReadText(string name) => File.ReadAllText(GetPath(name));
        private string[] GetNames(string folder = null) => Directory.EnumerateFileSystemEntries(folder ?? _folder)
            .Select(Path.GetFileName).OrderBy(each => each, StringComparer.Ordinal).ToArray();

        // Round trips --------------------
        [Test]
        public void AFolderGivesTheSameSpaceAgain()
        {
            _space.AddFile("빈 집");
            _space.Save(_folder);
            Assert.That(GetNames(), Is.EqualTo(new[] { "space.dmap", "빈 집.json", "재료.json", "집 A.json" }));
            Assert.That(ReadText("집 A"), Does.Contain("창틀").And.Not.Contain("steel").And.Not.Contain("유리 종류"));
            Assert.That(ReadText("재료"), Does.Contain("steel.png").And.Not.Contain("창틀"));

            var opened = Open();
            Assert.That((_space.Folder, opened.Folder), Is.EqualTo((_folder, _folder)));
            Assert.That(opened.Files, Is.EqualTo(new[] { "빈 집", "재료", "집 A" }));
            Assert.That(opened.Providers.Select(each => (each.Id, each.Name, each.File)),
                Is.EquivalentTo(_space.Providers.Select(each => (each.Id, each.Name, each.File))));
            Assert.That(ShowWindow(opened), Is.EqualTo(ShowAll(_window)));
            Assert.That(ShowWindow(opened).Distinct().Count(), Is.EqualTo(2));
            Assert.That(opened.Write(), Is.EquivalentTo(_space.Write()));
        }

        [Test]
        public void FilesCanUseEachOther()
        {
            _frame.File = "재료";
            _glassKinds.File = "집 A";
            var opened = Keep(DirectMappingSpace.Open(_space.Write()));

            Assert.That(ShowWindow(opened), Is.EqualTo(ShowAll(_window)));
            Assert.That(opened.Folder, Is.Null);
        }

        [Test]
        public void TheFileOfTheSpaceHasTheAssetsAndWhatTheEditorKeeps()
        {
            _space.Assets = @"..\Assets\건물";
            _space.EditorData = "{\"창\":{\"X\":1.50},\"b\":[true,null]}";
            _space.Save(_folder);
            Assert.That(ReadText("space"), Is.EqualTo(@"{
  ""Version"": 1,
  ""Assets"": ""../Assets/건물"",
  ""Editor"": {
    ""창"": {
      ""X"": 1.50
    },
    ""b"": [
      true,
      null
    ]
  }
}".Replace("\r\n", "\n")));

            var opened = Open();
            Assert.That((opened.Assets, opened.AssetFolder),
                Is.EqualTo(("../Assets/건물", Path.Combine(_root, "Assets", "건물"))));
            Assert.That(opened.Write()["space"], Is.EqualTo(ReadText("space")));

            opened.EditorData = null;
            Assert.That(opened.Write()["space"], Does.Not.Contain("Editor"));
            Assert.That(opened.EditorData, Is.Null);
        }

        [Test]
        public void AFolderWithoutAFileOfTheSpaceIsOneToo()
        {
            _space.Save(_folder);
            File.Delete(GetPath("space"));
            File.WriteAllText(Path.Combine(_folder, "notes.txt"), "no JSON");
            Directory.CreateDirectory(Path.Combine(_folder, "old"));
            File.WriteAllText(Path.Combine(_folder, "old", "집 B.json"), "in another folder");
            var opened = Open();

            Assert.That((opened.Assets, opened.AssetFolder), Is.EqualTo((".", _folder)));
            Assert.That(opened.Files, Is.EqualTo(new[] { "재료", "집 A" }));
            Assert.That(ShowWindow(opened), Is.EqualTo(ShowAll(_window)));
        }

        [Test]
        public void TheSameContentsAreTheSameText()
        {
            var before = _space.Write();
            using var other = new DirectMappingSpace();
            foreach (var each in _space.Providers.Reverse()) each.RenewId();
            other.Restore(before);
            other.Find<SingleModel>(Id(5)).Dispose();
            other.Restore(before);

            Assert.That(other.Write(), Is.EquivalentTo(before));
            Assert.That(other.Export(), Is.EqualTo(Keep(DirectMappingSpace.Open(before)).Export()));
        }

        // Its name is that of the file of the space, so nobody could tell what it is.
        [Test]
        public void AnotherSpaceFileIsRefusedOrLeftAlone()
        {
            _space.Save(_folder);
            File.Copy(GetPath("space"), Path.Combine(_folder, "space - 복사본.dmap"));
            Assert.That(Open().Files, Is.EqualTo(new[] { "재료", "집 A" }));

            File.Move(GetPath("space"), Path.Combine(_folder, "space.json"));
            Assert.That(() => Open(), Throws.ArgumentException.With.Message.Contains("space.dmap"));
            Assert.That(GetNames(), Has.Length.EqualTo(4));
        }

        // Files --------------------
        [Test]
        public void ObjectsMoveBetweenFilesWithoutANotice()
        {
            _space.Save(_folder);
            var heard = 0;
            _window.ModelStream.Subscribe(this).OnUpdated(() => heard++);
            _steel.File = "금속";
            _glassKinds.File = "집 a"; // The file is there, and keeps its spelling.
            Assert.That((heard, _glassKinds.File), Is.EqualTo((0, "집 A")));
            Assert.That(_space.Files, Is.EqualTo(new[] { "금속", "재료", "집 A" }));

            _space.Save();
            Assert.That(ReadText("금속"), Does.Contain("steel.png"));
            Assert.That(ReadText("재료"), Does.Not.Contain("steel.png").And.Contain("clear.png"));
            Assert.That(ShowWindow(Open()), Is.EqualTo(ShowAll(_window)));
        }

        // A file that somebody asked for stays, also as part of a folder.
        [Test]
        public void AFileThatWasOnlyMadeForAnObjectGoesWithIt()
        {
            var door = new SubjectModel(_space);
            _space.AddFile("빈 집");
            Assert.That(_space.Files, Is.EqualTo(new[] { "mapping", "빈 집", "재료", "집 A" }));
            door.File = "빈 집";
            Assert.That(_space.Files, Is.EqualTo(new[] { "빈 집", "재료", "집 A" }));
            door.File = "집 B";
            Assert.That(_space.Files, Is.EqualTo(new[] { "빈 집", "재료", "집 A", "집 B" }));

            var opened = Keep(DirectMappingSpace.Open(_space.Write()));
            foreach (var each in new[] { door, opened.Find<IProvider>(door.Id) }) each.Dispose();
            Assert.That(_space.Files, Is.EqualTo(new[] { "빈 집", "재료", "집 A" }));
            Assert.That(opened.Files, Is.EqualTo(new[] { "빈 집", "재료", "집 A", "집 B" }));
        }

        [Test]
        public void AFileThatIsRenamedOrRemovedChangesOnTheDisk()
        {
            _space.Save(_folder);
            _space.RenameFile("집 a", "가게");
            _space.RenameFile("재료", "재료");
            _space.AddFile("빈 집");
            Assert.That(_window.File, Is.EqualTo("가게"));
            Assert.That(GetNames(), Is.EqualTo(new[] { "space.dmap", "재료.json", "집 A.json" }));

            _space.Save();
            Assert.That(GetNames(), Is.EqualTo(new[] { "space.dmap", "가게.json", "빈 집.json", "재료.json" }));

            var heard = 0;
            _window.ModelStream.Subscribe(this).OnUpdated(() => heard++);
            _space.RemoveFile("재료");
            Assert.That((heard, _frame.TextureStream), Is.EqualTo((1, (TextureStream)null)));
            Assert.That(_space.Providers.Select(each => each.File), Is.All.EqualTo("가게"));
            _space.Save();
            Assert.That(GetNames(), Is.EqualTo(new[] { "space.dmap", "가게.json", "빈 집.json" }));
        }

        [Test]
        public void ANameCanChangeItsCase()
        {
            _space.RenameFile("집 A", "house");
            _space.Save(_folder);
            _space.RenameFile("house", "House");
            _space.Save();

            Assert.That(GetNames(), Is.EqualTo(new[] { "House.json", "space.dmap", "재료.json" }));
            Assert.That(Open().Find<IProvider>(Id(7)).File, Is.EqualTo("House"));
        }

        [TestCase(""), TestCase("  "), TestCase("a/b"), TestCase(@"..\a"), TestCase("a:b"), TestCase("a\n")]
        [TestCase("Space"), TestCase("집 A.json")]
        public void NamesThatAreNoFilesAreRefused(string name)
        {
            Assert.That(() => _space.AddFile(name), Throws.ArgumentException);
            Assert.That(() => _space.RenameFile("재료", name), Throws.ArgumentException);
            Assert.That(() => _steel.File = name, Throws.ArgumentException);
            Assert.That(() => new SubjectModel(_space, file: name), Throws.ArgumentException);
            Assert.That(() => _space.Read("{ \"Version\": 1 }", name), Throws.ArgumentException);

            Assert.That((_steel.File, _space.Providers.Count), Is.EqualTo(("재료", 7)));
            Assert.That(_space.Files, Is.EqualTo(new[] { "재료", "집 A" }));
        }

        [Test]
        public void OnlyFilesOfTheSpaceAreRenamedOrRemoved()
        {
            Assert.That(() => _space.RenameFile("집 B", "집 C"), Throws.ArgumentException);
            Assert.That(() => _space.RenameFile("재료", "집 a"), Throws.ArgumentException);
            Assert.That(() => _space.RemoveFile("집 B"), Throws.ArgumentException);
            Assert.That(() => _space.RemoveFile(null), Throws.ArgumentException);
            Assert.That(() => _steel.File = null, Throws.ArgumentNullException);
            Assert.That(_space.Files, Is.EqualTo(new[] { "재료", "집 A" }));
        }

        [Test]
        public void ObjectsGoToTheFileThatIsGiven()
        {
            Assert.That(new SubjectModel(_space).File, Is.EqualTo("mapping"));
            using var other = new DirectMappingSpace();
            Assert.That(other.Files, Is.Empty);

            var export = _space.Export(new[] { _window });
            Assert.That(other.Load(export, "받은 것").Values.Select(each => each.File), Is.All.EqualTo("받은 것"));
            Assert.That(other.Files, Is.EqualTo(new[] { "받은 것" }));
            Assert.That(ShowWindow(other), Is.EqualTo(ShowAll(_window)));

            // What is taken over stays where it is.
            _steel.Source = Source("gold");
            var loading = other.Read(_space.Export(), "둘째");
            loading.Conflicts.Single().Choice = MappingChoice.TakeLoaded;
            Assert.That(loading.Apply()[Id(1)].File, Is.EqualTo("받은 것"));
        }

        // The disk --------------------
        [Test]
        public void OnlyFilesWithChangesAreWritten()
        {
            _space.Save(_folder);
            var past = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            foreach (var name in _space.Write().Keys) File.SetLastWriteTimeUtc(GetPath(name), past);
            _steel.Source = Source("gold");
            _space.Save();

            var written = _space.Write().Keys.Where(name => File.GetLastWriteTimeUtc(GetPath(name)) != past);
            Assert.That(written, Is.EqualTo(new[] { "재료" }));
            Assert.That(GetNames(), Has.Length.EqualTo(3));
        }

        [TestCase("changed"), TestCase("removed"), TestCase("new")]
        public void WhatAnotherProgramWroteStays(string way)
        {
            _space.Save(_folder);
            _steel.Source = Source("gold");
            if (way == "removed") _space.RemoveFile("집 A");
            if (way == "new") _space.AddFile("집 B");
            var name = way == "new" ? "집 B" : "집 A";
            if (way == "changed") _window.Name = "내 창";
            File.WriteAllText(GetPath(name), "somebody else");

            Assert.That(() => _space.Save(), Throws.TypeOf<IOException>().With.Message.Contains(name));
            Assert.That(ReadText(name), Is.EqualTo("somebody else"));
            // The other files are as they were too.
            Assert.That(ReadText("재료"), Does.Contain("steel.png"));

            File.Delete(GetPath(name));
            _space.Save();
            Assert.That(ReadText("재료"), Does.Contain("gold.png"));
            Assert.That(File.Exists(GetPath("집 A")), Is.EqualTo(way != "removed"));
        }

        [Test]
        public void AFileThatWasGivenUpIsNoLongerOwned()
        {
            _space.Save(_folder);
            var text = ReadText("집 A");
            _space.RemoveFile("집 A");
            _space.Save();
            File.WriteAllText(GetPath("집 A"), text);
            _space.Save();

            Assert.That(ReadText("집 A"), Is.EqualTo(text));
        }

        [Test]
        public void ASpaceMovesToAnotherFolder()
        {
            var second = Path.Combine(_root, "deep", "둘째");
            _space.Assets = "../Assets";
            Assert.That(_space.AssetFolder, Is.Null);
            Assert.That(() => _space.Save(), Throws.InvalidOperationException);
            _space.Save(_folder);
            _space.Save(second);
            Assert.That((_space.Folder, _space.Assets), Is.EqualTo((second, "../../Assets")));
            Assert.That(_space.AssetFolder, Is.EqualTo(Path.Combine(_root, "Assets")));
            Assert.That(ReadText("space"), Does.Contain("\"../Assets\""));

            // From here on it saves there, and leaves the first folder alone.
            _space.RemoveFile("집 A");
            _space.Save(second + Path.DirectorySeparatorChar);
            Assert.That(GetNames(second), Is.EqualTo(new[] { "space.dmap", "재료.json" }));
            Assert.That(GetNames(), Has.Length.EqualTo(3));
        }

        [Test]
        public void AFolderWithFilesOfAnotherSpaceIsRefused()
        {
            _space.Save(_folder);
            var second = Path.Combine(_root, "둘째");
            Directory.CreateDirectory(second);
            File.WriteAllText(Path.Combine(second, "다른 집.json"), "{}");

            Assert.That(() => _space.Save(second), Throws.TypeOf<IOException>());
            Assert.That(GetNames(second), Is.EqualTo(new[] { "다른 집.json" }));
            Assert.That((_space.Folder, _space.Assets), Is.EqualTo((_folder, ".")));
        }

        [Test]
        public void AnAssetFolderCanBeAnywhere()
        {
            var elsewhere = Path.Combine(Path.GetPathRoot(_root), "Pictures");
            _space.Assets = elsewhere;
            Assert.That(_space.AssetFolder, Is.EqualTo(elsewhere));
            _space.Save(_folder);
            _space.Save(Path.Combine(_root, "둘째"));

            Assert.That(_space.Assets, Is.EqualTo(elsewhere.Replace('\\', '/')));
            Assert.That(() => _space.Assets = " ", Throws.ArgumentException);
            Assert.That(() => _space.Assets = null, Throws.ArgumentNullException);
            Assert.That(() => _space.EditorData = "{", Throws.ArgumentException);
        }

        // Copies --------------------
        [Test]
        public void ACopiedFileNeedsToBeNamed()
        {
            _space.Save(_folder);
            File.Copy(GetPath("집 A"), GetPath("집 A - 복사본"));
            var error = Assert.Throws<SameIdException>(() => Open());
            Assert.That(new[] { error.File, error.OtherFile }, Is.EquivalentTo(new[] { "집 A", "집 A - 복사본" }));
            Assert.That(new[] { Id(5), Id(6), Id(7) }, Has.Member(error.Id));

            // Whichever is said to be the copy gets the new ids, and the other one keeps its own.
            foreach (var (copy, original) in new[] { ("집 A - 복사본", "집 A"), ("집 A", "집 A - 복사본") })
            {
                var opened = Open(copy);
                Assert.That(opened.Find<IProvider>(Id(7)).File, Is.EqualTo(original));
                Assert.That(opened.Providers, Has.Count.EqualTo(4 + 3 + 3));
                var other = opened.Providers.OfType<SubjectModel>().Single(each => each.File == copy);
                Assert.That(ShowAll(other), Is.EqualTo(ShowAll(_window)));

                // It has a frame of its own and the materials of the town.
                opened.Find<SingleModel>(Id(5)).Source = new SourceModel("door");
                Assert.That(ShowAll(other), Is.EqualTo(ShowAll(_window)));
                opened.Find<SingleTexture>(Id(1)).Source = Source("gold");
                Assert.That(ShowAll(other), Is.All.Contains("w#frame gold.png"));
            }

            // With their new ids they can be opened without a question.
            Open("집 A - 복사본").Save();
            Assert.That(Open().Providers, Has.Count.EqualTo(10));
        }

        [Test]
        public void ACopiedGroupPicksAsBefore()
        {
            var files = _space.Write().ToDictionary(each => each.Key, each => each.Value);
            files.Add("a", files["재료"]);
            files.Add("b", files["재료"]);
            var opened = Keep(DirectMappingSpace.Open(files, new[] { "a", "b" }));

            Assert.That(opened.Providers, Has.Count.EqualTo(4 * 3 + 3));
            Assert.That(ShowWindow(opened), Is.EqualTo(ShowAll(_window)));
            var expected = Places.Select(place => _glassKinds.Get(place).TypeTextures["color"]).ToArray();
            foreach (var kinds in opened.Providers.OfType<SubjectTexture>())
            {
                Assert.That(Places.Select(place => kinds.Get(place).TypeTextures["color"]), Is.EqualTo(expected));
                Assert.That(kinds.Streams.Select(each => each.Provider.File), Is.All.EqualTo(kinds.File));
            }
        }

        // Restoring --------------------
        [Test]
        public void ASpaceCanGoBack()
        {
            _space.Assets = "../Assets";
            _space.Save(_folder);
            var before = _space.Write();
            var expected = ShowAll(_window);
            var heard = new List<string>();
            _window.ModelStream.Subscribe(this)
                .OnUpdated(() => heard.Add("changed")).OnDisposed(() => heard.Add("end"));
            _space.Assets = "Pictures";
            _space.RemoveFile("재료");
            heard.Clear();

            _space.Restore(before);
            Assert.That(heard, Is.EqualTo(new[] { "end" }));
            Assert.That(_window.IsDisposed && _space.Find<IProvider>(Id(7)) != _window);
            Assert.That(ShowWindow(_space), Is.EqualTo(expected));
            Assert.That(_space.Write(), Is.EquivalentTo(before));
            // It is still the space of its folder.
            _space.Find<SingleTexture>(Id(1)).Source = Source("gold");
            _space.Save();
            Assert.That(ReadText("재료"), Does.Contain("gold.png"));
        }

        // Something that is wrong by itself, and something that only shows when the objects are connected
        [TestCase("\"Seed\": 11", "\"Seed\": \"x\""), TestCase("\"Id\": \"00000001-", "\"Id\": \"00000008-")]
        public void ABrokenRestoreChangesNothing(string text, string replacement)
        {
            var files = _space.Write().ToDictionary(each => each.Key, each => each.Value);
            Assert.That(files["재료"], Does.Contain(text));
            files["재료"] = files["재료"].Replace(text, replacement);

            Assert.That(() => _space.Restore(files), Throws.ArgumentException);
            Assert.That(_window.IsDisposed, Is.False);
            Assert.That(_space.Providers, Has.Count.EqualTo(7));
        }

        [Test]
        public void ASubscriberThatFailsDoesNotKeepTheSpaceFromGoingBack()
        {
            var before = _space.Write();
            _window.ModelStream.Subscribe(this).OnDisposed(() => throw new NotSupportedException());

            try
            {
                _space.Restore(before);
            }
            catch (NotSupportedException)
            {
            }

            Assert.That(_space.Write(), Is.EquivalentTo(before));
        }

        // Refusals --------------------
        [TestCase("재료", "\"Version\": 1", "\"Version\": 2", "version", TestName = "Later version of a file")]
        [TestCase("재료", "{", "", "JSON", TestName = "File without JSON")]
        [TestCase("재료", "00000001-", "00000008-", "창틀", TestName = "Missing material")]
        [TestCase("집 A", "w#frame", " ", "창틀", TestName = "Blank path")]
        [TestCase("space", "\"Version\": 1", "\"Version\": 2", "version", TestName = "Later version of the space")]
        [TestCase("space", "\"Assets\": \".\"", "\"Assets\": \"\"", "folder", TestName = "Blank folder")]
        [TestCase("space", "\"Assets\": \".\"", "\"Assets\": null", "space", TestName = "No folder")]
        [TestCase("space", "\"Assets\"", "\"Asset\"", "Asset", TestName = "Unknown value of the space")]
        public void ABrokenFileIsNamed(string name, string text, string replacement, string expected)
        {
            _space.Save(_folder);
            var changed = ReadText(name).Replace(text, replacement);
            Assert.That(changed, Is.Not.EqualTo(ReadText(name)));
            File.WriteAllText(GetPath(name), changed);

            // A material that is missing is a mistake of the house.
            var file = expected == "창틀" ? "집 A" : name;
            Assert.That(() => Open(), Throws.ArgumentException.With.Message.Contains($"'{file}'")
                .And.Message.Contains(expected).And.Property("ParamName").EqualTo("files"));
            Assert.That(ReadText(name), Is.EqualTo(changed));
        }

        [Test]
        public void FilesHaveOneNameAndAText()
        {
            KeyValuePair<string, string> New(string name, string text) => new(name, text);
            const string empty = "{ \"Version\": 1 }";

            Assert.That(() => DirectMappingSpace.Open(new[] { New("a", empty), New("A", empty) }),
                Throws.ArgumentException);
            Assert.That(() => DirectMappingSpace.Open(new[] { New("a", null) }), Throws.ArgumentException);
            Assert.That(() => DirectMappingSpace.Open(new[] { New("space.json", empty) }), Throws.ArgumentException);
            Assert.That(() => DirectMappingSpace.Open((IEnumerable<KeyValuePair<string, string>>)null),
                Throws.ArgumentNullException);
            Assert.That(() => Open(), Throws.TypeOf<DirectoryNotFoundException>());
            Assert.That(Keep(DirectMappingSpace.Open(new[] { New("a", empty) })).Files, Is.EqualTo(new[] { "a" }));
        }
    }
}
