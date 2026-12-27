#if UNITY_2022_3_OR_NEWER && UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using BlackThunder.UniEngine.DirectMapping;
using BlackThunder.UniEngine.DirectMapping.Unity;
using NUnit.Framework;
using UnityEngine.TestTools;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("DirectMappingUnity")]
    public class DirectMappingUnityTests
    {
        private static readonly Dictionary<string, string> Properties = new() { ["color"] = "_MainTex" };

        private readonly List<U.Object> _objects = new();
        private readonly ResourcesAssetFinder _finder = new();
        private DirectMappingSpace _space;
        private DirectMappingAssets _assets;
        private U.Material _template;
        private SingleTexture _steel;
        private SingleTexture _dark;
        private SubjectTexture _glassKinds;
        private SingleModel _frame;
        private SubjectModel _window;
        private SubjectTexture _bricks;
        private int _lastId;


        // A window with a steel frame and one of two kinds of glass, and two kinds of bricks
        [SetUp]
        public void SetUp()
        {
            _lastId = 0;
            _space = new DirectMappingSpace();
            _template = Keep(new U.Material(U.Shader.Find("Standard")));
            _assets = new DirectMappingAssets(_finder, _template, Properties);
            (_steel, _dark) = (NewTexture("steel"), NewTexture("dark"));
            _glassKinds = new SubjectTexture(_space, 11, NextId());
            _glassKinds.Add(NewTexture("clear").TextureStream, 7f);
            _glassKinds.Add(_dark.TextureStream, 3f);
            _frame = new SingleModel(_space, new SourceModel("window.obj#frame"), _steel.TextureStream, NextId());
            var pane = new SourceModel("window.obj#glass");
            var glass = new SingleModel(_space, pane, _glassKinds.TextureStream, NextId());
            _window = new SubjectModel(_space, 5, NextId());
            _window.Add(_frame.ModelStream);
            _window.Add(glass.ModelStream);
            _bricks = new SubjectTexture(_space, 12, NextId());
            _bricks.Add(NewTexture("red_brick", 2f, 0.5f).TextureStream, 7f);
            _bricks.Add(NewTexture("gray_brick", 1.5f, 1.5f).TextureStream, 3f);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var each in _objects) if (each) U.Object.DestroyImmediate(each);
            _objects.Clear();
            _space.Dispose();
            _assets.Dispose();
        }

        private T Keep<T>(T created) where T : U.Object
        {
            _objects.Add(created);
            return created;
        }

        private Guid NextId() => new(++_lastId, 0, 0, new byte[8]);

        private static SourceTexture Source(string name, float width = 1f, float height = 1f) =>
            new(new Dictionary<string, string> { ["color"] = $"{name}.png" }, new N.Vector2(width, height));
        private SingleTexture NewTexture(string name, float width = 1f, float height = 1f) =>
            new(_space, Source(name, width, height), NextId());

        // An object as the user has it, with a mesh and a material of its own
        private T NewObject<T>(int number, IProvider asked) where T : DirectProvider
        {
            var provider = Keep(U.GameObject.CreatePrimitive(U.PrimitiveType.Cube)).AddComponent<T>();
            provider.transform.position = new U.Vector3(number * 2f, 0f, 0f);
            (provider.Number, provider.Id) = (number, asked.Id);
            return provider;
        }

        private DirectMeshProvider[] ShowWindows(int count) => Enumerable.Range(0, count).Select(number =>
        {
            var window = NewObject<DirectMeshProvider>(number, _window);
            Assert.That(window.Connect(_space, _assets));
            return window;
        }).ToArray();

        private static U.Mesh GetMesh(U.Component target) => target.GetComponent<U.MeshFilter>().sharedMesh;
        private static U.Material[] GetMaterials(U.Component target) =>
            target.GetComponent<U.Renderer>().sharedMaterials;
        private static string Show(U.Component target) =>
            string.Join(" ", GetMaterials(target).Select(each => each.mainTexture ? each.mainTexture.name : "own"));
        private static string Expect(IModel model, int number) =>
            string.Join(" ", model.Get(number).Select(each => Name(each.Texture)));
        private static string Name(SourceTexture texture) => texture.TypeTextures["color"].Replace(".png", "");

        // Meshes --------------------
        [Test]
        public void AWindowIsOneMeshWithAMaterialForEachPart()
        {
            var windows = ShowWindows(40);
            foreach (var window in windows) Assert.That(Show(window), Is.EqualTo(Expect(_window, window.Number)));
            Assert.That(windows.Select(Show).Distinct().Count(), Is.EqualTo(2));

            var mesh = GetMesh(windows[0]);
            Assert.That(mesh.subMeshCount, Is.EqualTo(2));
            Assert.That(U.Vector3.Distance(mesh.bounds.center, new U.Vector3(0f, 0.7f, 0f)), Is.LessThan(0.001f));
            Assert.That(U.Vector3.Distance(mesh.bounds.size, new U.Vector3(1f, 1.4f, 0.1f)), Is.LessThan(0.001f));
            var (around, inside) = (mesh.GetSubMesh(0).bounds, mesh.GetSubMesh(1).bounds);
            Assert.That(around.Contains(inside.min) && around.Contains(inside.max));
            Assert.That(windows[0].transform.childCount, Is.Zero);

            // All of them share the mesh, and one material for each texture.
            Assert.That(windows.Select(GetMesh).Distinct().Count(), Is.EqualTo(1));
            Assert.That(windows.SelectMany(GetMaterials).Distinct().Count(), Is.EqualTo(3));
        }

        [Test]
        public void AModelThatIsOneMeshIsUsedAsItIs()
        {
            var frame = NewObject<DirectMeshProvider>(0, _frame);
            frame.Connect(_space, _assets);

            Assert.That(GetMesh(frame), Is.SameAs(GetMesh(_finder.FindModel("window.obj#frame").transform)));
        }

        // Files of other programs often turn and scale their root, and prefabs may have been left somewhere.
        [Test]
        public void TheRootOfAFileTurnsAndScalesButDoesNotMove()
        {
            var root = Keep(new U.GameObject("root")).transform;
            var part = U.GameObject.CreatePrimitive(U.PrimitiveType.Cube).transform;
            part.SetParent(root, false);
            part.localPosition = new U.Vector3(0f, 0f, 1f);
            var hidden = U.Object.Instantiate(part.gameObject, root);
            hidden.transform.localPosition = U.Vector3.one * 9f;
            hidden.SetActive(false);
            root.SetPositionAndRotation(new U.Vector3(50f, 0f, 0f), U.Quaternion.Euler(-90f, 0f, 0f));
            root.localScale = U.Vector3.one * 2f;
            using var assets = new DirectMappingAssets(new OneAsset(root.gameObject), _template, Properties);

            var bounds = assets.GetMesh(new[] { new SourceModel("root") }).Mesh.bounds;
            Assert.That(U.Vector3.Distance(bounds.center, new U.Vector3(0f, 2f, 0f)), Is.LessThan(0.001f));
            Assert.That(U.Vector3.Distance(bounds.size, U.Vector3.one * 2f), Is.LessThan(0.001f));
        }

        private class OneAsset : IAssetFinder
        {
            private readonly U.GameObject _model;


            public OneAsset(U.GameObject model) => _model = model;

            public U.GameObject FindModel(string path) => path == _model.name ? _model : null;
            public U.Texture FindTexture(string path) => null;
        }

        [Test]
        public void MeshesThatCannotBeReadAreToldOnce()
        {
            var closed = Keep(U.GameObject.CreatePrimitive(U.PrimitiveType.Cube));
            var filter = closed.GetComponent<U.MeshFilter>();
            filter.sharedMesh = Keep(U.Object.Instantiate(filter.sharedMesh));
            filter.sharedMesh.name = "closed";
            filter.sharedMesh.UploadMeshData(true);
            closed.name = "root";
            using var assets = new DirectMappingAssets(new OneAsset(closed), _template, Properties);
            var model = new SourceModel("root");
            Assert.That(assets.GetMesh(new[] { model }).Mesh, Is.SameAs(filter.sharedMesh));

            LogAssert.Expect(U.LogType.Warning, new Regex("'closed'.*Read/Write"));
            Assert.That(assets.GetMesh(new[] { model, model }).Mesh, Is.Null);
            Assert.That(assets.GetMesh(new[] { model, model, model }).Materials, Is.Empty);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ModelsWithoutATextureKeepTheMaterialsOfTheirFile()
        {
            var window = ShowWindows(1)[0];
            var own = _finder.FindModel("window.obj#frame").GetComponent<U.Renderer>().sharedMaterial;
            _frame.TextureStream = null;
            window.SendMessage("LateUpdate");

            Assert.That(GetMaterials(window)[0], Is.SameAs(own));
        }

        // Textures --------------------
        [Test]
        public void AWallKeepsItsMeshAndGetsItsBrick()
        {
            var walls = Enumerable.Range(0, 40)
                .Select(number => NewObject<DirectTextureProvider>(number, _bricks)).ToArray();
            var mesh = GetMesh(walls[0]);
            foreach (var wall in walls)
            {
                wall.Connect(_space, _assets);
                var brick = _bricks.Get(wall.Number);
                Assert.That(Show(wall), Is.EqualTo(Name(brick)));
                Assert.That(wall.Texture, Is.SameAs(brick));
                var expected = new U.Vector2(1f / brick.Size.X, 1f / brick.Size.Y);
                Assert.That(U.Vector2.Distance(GetMaterials(wall)[0].mainTextureScale, expected), Is.LessThan(1e-5f));
            }

            Assert.That(walls.Select(Show).Distinct().Count(), Is.EqualTo(2));
            Assert.That(walls.SelectMany(GetMaterials).Distinct().Count(), Is.EqualTo(2));
            Assert.That(GetMesh(walls[0]), Is.SameAs(mesh));

            walls[0].IsRealLength = false;
            Assert.That(GetMaterials(walls[0])[0].mainTextureScale, Is.EqualTo(U.Vector2.one));
        }

        [Test]
        public void AWallHasItsOwnMaterialWhereNothingIsPicked()
        {
            var empty = new SubjectTexture(_space);
            var wall = NewObject<DirectTextureProvider>(0, empty);
            var own = GetMaterials(wall);
            wall.Connect(_space, _assets);
            Assert.That(GetMaterials(wall), Is.EqualTo(own));

            empty.Add(_steel.TextureStream);
            wall.SendMessage("LateUpdate");
            Assert.That(Show(wall), Is.EqualTo("steel"));
        }

        // Changes --------------------
        [UnityTest]
        public IEnumerator ObjectsFollowTheSpaceAtTheEndOfTheFrame()
        {
            var windows = ShowWindows(60);
            var before = windows.Select(window => (Look: Show(window), window.Models)).ToArray();
            _glassKinds.SetWeight(_dark.TextureStream, 6f);
            Assert.That(windows.Select(Show), Is.EqualTo(before.Select(each => each.Look)));
            yield return null;

            var changed = 0;
            for (int i = 0; i < windows.Length; i++)
            {
                Assert.That(Show(windows[i]), Is.EqualTo(Expect(_window, windows[i].Number)));
                var isSame = Show(windows[i]) == before[i].Look;
                Assert.That(ReferenceEquals(windows[i].Models, before[i].Models), Is.EqualTo(isSame));
                if (!isSame) changed++;
            }

            Assert.That(changed, Is.InRange(1, 59));
        }

        [Test]
        public void AnotherNumberShowsAnotherWindow()
        {
            var window = ShowWindows(1)[0];
            window.Number = Enumerable.Range(1, 100).First(number => Expect(_window, number) != Show(window));

            Assert.That(Show(window), Is.EqualTo(Expect(_window, window.Number)));
        }

        [Test]
        public void AFileThatIsTakenChangesTheObjects()
        {
            var windows = ShowWindows(40);
            var loading = _space.Read(_space.Export().Replace("steel.png", "gold.png"));
            loading.Conflicts.Single().Choice = MappingChoice.TakeLoaded;
            loading.Apply();
            foreach (var window in windows)
            {
                window.SendMessage("LateUpdate");
                Assert.That(Show(window), Does.StartWith("gold "));
            }
        }

        // Ends --------------------
        [Test]
        public void ObjectsGetBackWhatTheyHad()
        {
            var window = NewObject<DirectMeshProvider>(0, _window);
            var wall = NewObject<DirectTextureProvider>(0, _bricks);
            var before = (GetMesh(window), GetMaterials(window)[0], GetMaterials(wall)[0]);
            for (int i = 0; i < 2; i++)
            {
                window.Connect(_space, _assets);
                wall.Connect(_space, _assets);
                Assert.That(GetMesh(window), Is.Not.SameAs(before.Item1));
                window.Disconnect();
                wall.Disconnect();
                Assert.That((GetMesh(window), GetMaterials(window)[0], GetMaterials(wall)[0]), Is.EqualTo(before));
                Assert.That(window.IsConnected || wall.IsConnected, Is.False);
            }

            window.Connect(_space, _assets);
            wall.Connect(_space, _assets);
            _space.Dispose();
            Assert.That((GetMesh(window), GetMaterials(window)[0], GetMaterials(wall)[0]), Is.EqualTo(before));
            Assert.That(window.IsConnected || wall.IsConnected, Is.False);
        }

        [UnityTest]
        public IEnumerator ADestroyedObjectNoLongerListens()
        {
            var window = ShowWindows(1)[0];
            U.Object.Destroy(window.gameObject);
            yield return null;

            _steel.Source = Source("gold");
            _space.Dispose();
            yield return null;
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void AnIdThatIsNotThereChangesNothing()
        {
            var window = NewObject<DirectMeshProvider>(0, _bricks);
            var before = GetMesh(window);
            LogAssert.Expect(U.LogType.Warning, new Regex($"'{_bricks.Id}'.*DirectMeshProvider"));
            Assert.That(window.Connect(_space, _assets), Is.False);
            Assert.That((window.IsConnected, GetMesh(window)), Is.EqualTo((false, before)));
            Assert.That(() => window.Connect(null, _assets), Throws.ArgumentNullException);
            Assert.That(() => window.Connect(_space, null), Throws.ArgumentNullException);

            window.Id = _window.Id;
            Assert.That(window.Connect(_space, _assets));
        }

        // Assets --------------------
        [Test]
        public void MissingFilesAreToldOnceAndTheRestIsShown()
        {
            _window.Add(new SingleModel(_space, new SourceModel("window.obj#door")).ModelStream);
            _steel.Source = Source("nothing");
            LogAssert.Expect(U.LogType.Warning, new Regex("model at 'window.obj#door'"));
            LogAssert.Expect(U.LogType.Warning, new Regex("texture at 'nothing.png'"));
            var windows = ShowWindows(3);

            foreach (var window in windows) Assert.That(GetMesh(window).subMeshCount, Is.EqualTo(2));
            LogAssert.NoUnexpectedReceived();
        }

        [TestCase("window.obj", "window"), TestCase("window", "window"), TestCase("window.obj#glass", "glass")]
        [TestCase("window.obj#none", null), TestCase("none.obj", null), TestCase("none.obj#glass", null)]
        public void ResourcesAreFoundByTheirPath(string path, string expected)
        {
            var model = _finder.FindModel(path);
            Assert.That(model ? model.name : null, Is.EqualTo(expected));
        }

        [UnityTest]
        public IEnumerator AssetsEndWithWhatTheyMade()
        {
            _template.color = U.Color.red;
            var steel = Source("steel");
            var material = _assets.GetMaterial(steel, false);
            var (mesh, _) = _assets.GetMesh(_window.Get(0));
            Assert.That(_assets.GetMaterial(steel, false), Is.SameAs(material));
            Assert.That((material.color, material.mainTexture.name), Is.EqualTo((U.Color.red, "steel")));
            _assets.Dispose();
            yield return null;

            Assert.That(!material && !mesh);
            Assert.That(_template && GetMesh(_finder.FindModel("window.obj#frame").transform));
            Assert.That(() => _assets.GetMaterial(steel, false), Throws.TypeOf<ObjectDisposedException>());
            var unknown = new Dictionary<string, string> { ["color"] = "_Nothing" };
            Assert.That(() => new DirectMappingAssets(_finder, _template, unknown), Throws.ArgumentException);
        }

        // Files and scenes --------------------
        [Test]
        public void ASavedSpaceShowsTheSame()
        {
            var expected = ShowWindows(40).Select(Show).ToArray();
            foreach (var texture in _space.Providers.OfType<ITexture>()) texture.File = "materials";
            var files = _space.Write().Select(each => new U.TextAsset(each.Value) { name = each.Key });
            // A space that is part of the program, in assets that have the names of its files
            using var other = DirectMappingSpace.Open(files.ToDictionary(each => Keep(each).name, each => each.text));
            Assert.That(other.Files, Is.EqualTo(new[] { "mapping", "materials" }));
            var windows = Enumerable.Range(0, 40)
                .Select(number => NewObject<DirectMeshProvider>(number, _window)).ToArray();
            foreach (var window in windows) window.Connect(other, _assets);

            Assert.That(windows.Select(Show), Is.EqualTo(expected));
            foreach (var window in windows) window.Disconnect();
        }

        [Test]
        public void CopiesKeepTheNumberAndTheId()
        {
            var window = NewObject<DirectMeshProvider>(7, _window);
            var copy = Keep(U.Object.Instantiate(window.gameObject)).GetComponent<DirectMeshProvider>();

            Assert.That((copy.Number, copy.Id), Is.EqualTo((7, _window.Id)));
        }

#if UNITY_EDITOR
        [Test]
        public void OnlyDuplicatesGetNewNumbers()
        {
            var windows = new[] { 1, 2, 1, 1 }
                .Select(number => NewObject<DirectMeshProvider>(number, _window)).ToArray();
            var wall = NewObject<DirectTextureProvider>(1, _bricks);
            UnityEditor.EditorApplication.ExecuteMenuItem("Tools/UniEngine/Direct Mapping/Renew Duplicate Numbers");

            Assert.That(windows.Select(each => each.Number), Is.Unique);
            Assert.That(windows.Take(2).Select(each => each.Number), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(wall.Number, Is.EqualTo(1));
        }
#endif
    }
}
#endif
