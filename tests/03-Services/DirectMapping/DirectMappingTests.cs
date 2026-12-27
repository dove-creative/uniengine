using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using BlackThunder.UniEngine.DirectMapping;
using BlackThunder.UniEngine.Infrastructure;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("DirectMapping")]
    public class DirectMappingTests
    {
        private static readonly int[] Places = Enumerable.Range(0, 2000).ToArray();

        private DirectMappingSpace _space;
        private int _lastId;


        [SetUp]
        public void SetUp() => (_space, _lastId) = (new DirectMappingSpace(), 0);

        [TearDown]
        public void TearDown()
        {
            _space.Dispose();
            ExceptionHandler.SetHandler(null);
        }

        // The picks depend on the ids, so every run has the same ones.
        private Guid NextId() => new(++_lastId, 0, 0, new byte[8]);

        private static SourceTexture Source(string name) => new(new Dictionary<string, string> { ["color"] = name });
        private SingleTexture NewTexture(string name) => new SingleTexture(_space, Source(name), NextId());
        private SingleModel NewModel(string path, TextureStream texture = null) =>
            new SingleModel(_space, new SourceModel(path), texture, NextId());

        private SubjectTexture NewSubject(int seed, params (SingleTexture Texture, float Weight)[] streams)
        {
            var subject = new SubjectTexture(_space, seed);
            foreach (var (texture, weight) in streams) subject.Add(texture.TextureStream, weight);
            return subject;
        }

        private static string Name(SourceTexture texture) => texture?.TypeTextures["color"];
        private static string[] Pick(ITexture texture) => Places.Select(place => Name(texture.Get(place))).ToArray();
        private static string Show(IModel model, int place = 0) =>
            string.Join(" ", model.Get(place).Select(each => $"{each.ModelPath}:{Name(each.Texture) ?? "none"}"));

        // Sources --------------------
        [Test]
        public void ASourceTextureKeepsItsFilesAndItsSize()
        {
            var files = new Dictionary<string, string> { ["color"] = "brick.png", ["normal"] = "brick_n.png" };
            var texture = new SourceTexture(files, new Vector2(2f, 1f));
            files["color"] = "other.png";

            Assert.That(texture.TypeTextures["color"], Is.EqualTo("brick.png"));
            Assert.That(texture.TypeTextures["normal"], Is.EqualTo("brick_n.png"));
            Assert.That(texture.Size, Is.EqualTo(new Vector2(2f, 1f)));
            Assert.That(Source("a").Size, Is.EqualTo(Vector2.One));
        }

        [TestCase(0f, 1f), TestCase(1f, -1f), TestCase(float.NaN, 1f), TestCase(1f, float.PositiveInfinity)]
        public void ASourceTextureNeedsARealSize(float width, float height)
        {
            var files = new Dictionary<string, string> { ["color"] = "brick.png" };
            var size = new Vector2(width, height);
            Assert.That(() => new SourceTexture(files, size), Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test]
        public void SourcesNeedPaths()
        {
            Assert.That(() => new SourceTexture(null), Throws.ArgumentNullException);
            Assert.That(() => new SourceTexture(new Dictionary<string, string>()), Throws.ArgumentException);
            Assert.That(() => Source(" "), Throws.ArgumentException);
            Assert.That(() => new SourceModel(""), Throws.ArgumentException);
            Assert.That(() => new SingleTexture(_space, null), Throws.ArgumentNullException);
            Assert.That(() => new SingleModel(_space, null), Throws.ArgumentNullException);
        }

        [Test]
        public void SourceModelsAreEqualWhenPathAndTextureAreTheSame()
        {
            var brick = Source("brick");
            Assert.That(new SourceModel("wall", brick), Is.EqualTo(new SourceModel("wall", brick)));
            Assert.That(new SourceModel("wall", brick), Is.Not.EqualTo(new SourceModel("wall", Source("brick"))));
            Assert.That(new SourceModel("wall", brick), Is.Not.EqualTo(new SourceModel("door", brick)));
        }

        // Textures of a model --------------------
        [Test]
        public void ATextureGivesTheSameToEveryPlace() =>
            Assert.That(Pick(NewTexture("brick")).Distinct(), Is.EqualTo(new[] { "brick" }));

        [Test]
        public void AConnectedTextureGoesBeforeTheOneOfTheSource()
        {
            var brick = NewTexture("brick");
            var model = new SingleModel(_space, new SourceModel("wall", Source("own")));
            Assert.That(Show(model), Is.EqualTo("wall:own"));

            model.TextureStream = brick.TextureStream;
            Assert.That(model.TextureStream, Is.SameAs(brick.TextureStream));
            Assert.That(Show(model), Is.EqualTo("wall:brick"));

            model.TextureStream = null;
            Assert.That(Show(model), Is.EqualTo("wall:own"));
        }

        [Test]
        public void AModelKeepsItsOwnTextureWhereNothingIsPicked()
        {
            var empty = NewSubject(1);
            var model = new SingleModel(_space, new SourceModel("wall", Source("own")), empty.TextureStream);

            Assert.That(empty.Get(3), Is.Null);
            Assert.That(Show(model), Is.EqualTo("wall:own"));
            Assert.That(Show(NewModel("plain")), Is.EqualTo("plain:none"));
        }

        [Test]
        public void AnOverrideCoversTheWholeGroupAndTheOuterOneGoesFirst()
        {
            var (steel, gold, red) = (NewTexture("steel"), NewTexture("gold"), NewTexture("red"));
            var window = new SubjectModel(_space);
            window.Add(NewModel("frame", steel.TextureStream).ModelStream);
            window.Add(NewModel("glass").ModelStream);
            var house = new SubjectModel(_space);
            house.Add(window.ModelStream);
            house.Add(NewModel("door").ModelStream);
            Assert.That(Show(house), Is.EqualTo("frame:steel glass:none door:none"));

            window.TextureOverride = gold.TextureStream;
            Assert.That(Show(house), Is.EqualTo("frame:gold glass:gold door:none"));

            house.TextureOverride = red.TextureStream;
            Assert.That(Show(house), Is.EqualTo("frame:red glass:red door:red"));
            Assert.That(Show(window), Is.EqualTo("frame:gold glass:gold"));

            (house.TextureOverride, window.TextureOverride) = (null, null);
            Assert.That(Show(house), Is.EqualTo("frame:steel glass:none door:none"));
        }

        [Test]
        public void AnOverrideIsPickedForEachPlace()
        {
            var windows = new SubjectModel(_space, 4, NextId());
            windows.Add(NewModel("a", NewTexture("own").TextureStream).ModelStream, 1f);
            windows.Add(NewModel("b").ModelStream, 1f);
            var paths = Places.Select(place => windows.Get(place).Single().ModelPath).ToArray();
            var cover = NewSubject(7, (NewTexture("light"), 1f), (NewTexture("dark"), 1f));
            windows.TextureOverride = cover.TextureStream;

            Assert.That(Places.Select(place => Show(windows, place)),
                Is.EqualTo(paths.Zip(Pick(cover), (path, name) => $"{path}:{name}")));
            Assert.That(Places.Select(place => Show(windows, place)).Distinct().Count(), Is.EqualTo(4));
        }

        // Picking --------------------
        [Test]
        public void TheSameNumberAlwaysPicksTheSame()
        {
            var (a, b, c) = (NewTexture("a"), NewTexture("b"), NewTexture("c"));
            var subject = NewSubject(7, (a, 7f), (b, 2f), (c, 1f));
            var picks = Pick(subject);

            Assert.That(Pick(subject), Is.EqualTo(picks));
            Assert.That(Pick(NewSubject(7, (a, 7f), (b, 2f), (c, 1f))), Is.EqualTo(picks));
            // The weights only count in comparison.
            Assert.That(Pick(NewSubject(7, (a, 14f), (b, 4f), (c, 2f))), Is.EqualTo(picks));
        }

        // Written down once, so that a change of the picking does not go unnoticed: saved files would show others.
        [Test]
        public void ThePicksStayTheSameInLaterVersions()
        {
            var subject = NewSubject(7, (NewTexture("a"), 7f), (NewTexture("b"), 2f), (NewTexture("c"), 1f));
            var picks = string.Concat(new[] { -2, -1 }.Concat(Enumerable.Range(0, 30))
                .Select(place => Name(subject.Get(place))));
            Assert.That(picks, Is.EqualTo("caaaaaacaacaaaabbaaabaaaabaaaaaa"));
        }

        [Test]
        public void TheOrderOfAddingDoesNotMatter()
        {
            var (a, b, c) = (NewTexture("a"), NewTexture("b"), NewTexture("c"));
            var picks = Pick(NewSubject(7, (a, 7f), (b, 2f), (c, 1f)));

            Assert.That(Pick(NewSubject(7, (c, 1f), (a, 7f), (b, 2f))), Is.EqualTo(picks));
            var subject = NewSubject(7, (b, 5f), (a, 7f));
            subject.Remove(b.TextureStream);
            subject.Add(c.TextureStream, 1f);
            subject.Add(b.TextureStream, 2f);
            Assert.That(Pick(subject), Is.EqualTo(picks));
        }

        [TestCase(0), TestCase(1), TestCase(2), TestCase(-5), TestCase(int.MaxValue)]
        public void ThePicksFollowTheWeights(int seed)
        {
            var subject = NewSubject(seed, (NewTexture("a"), 7f), (NewTexture("b"), 2f), (NewTexture("c"), 1f));
            var picks = Pick(subject);

            // Four standard deviations of 2000 draws are about 0.04, 0.036 and 0.027.
            Assert.That(Share("a"), Is.EqualTo(0.7).Within(0.041));
            Assert.That(Share("b"), Is.EqualTo(0.2).Within(0.036));
            Assert.That(Share("c"), Is.EqualTo(0.1).Within(0.027));

            double Share(string name) => picks.Count(pick => pick == name) / (double)picks.Length;
        }

        [Test]
        public void WithoutWeightsAllTexturesAreEquallyLikely()
        {
            var subject = new SubjectTexture(_space, 3);
            foreach (var name in new[] { "a", "b", "c", "d" }) subject.Add(NewTexture(name).TextureStream);

            Assert.That(subject.HasWeights, Is.False);
            foreach (var group in Pick(subject).GroupBy(pick => pick))
                Assert.That(group.Count() / 2000.0, Is.EqualTo(0.25).Within(0.039), group.Key);
        }

        [Test]
        public void GroupsPickIndependentlyOfEachOther()
        {
            var (a, b) = (NewTexture("a"), NewTexture("b"));
            var first = Pick(NewSubject(0, (a, 1f), (b, 1f)));
            foreach (var seed in new[] { 1, 2, 3 })
            {
                var second = Pick(NewSubject(seed, (a, 1f), (b, 1f)));
                var alike = first.Zip(second, (one, other) => one == other).Count(same => same);
                Assert.That(alike / 2000.0, Is.EqualTo(0.5).Within(0.045), $"seed {seed}");
            }

            Assert.That(new SubjectTexture(_space).Seed, Is.Not.EqualTo(new SubjectTexture(_space).Seed));
        }

        [Test]
        public void ANewTextureOnlyTakesPlacesForItself()
        {
            var subject = NewSubject(5, (NewTexture("a"), 7f), (NewTexture("b"), 2f));
            var before = Pick(subject);
            var added = NewTexture("d");
            subject.Add(added.TextureStream, 3f);
            var during = Pick(subject);

            var changed = Places.Where(place => before[place] != during[place]).ToArray();
            Assert.That(changed, Is.Not.Empty);
            Assert.That(changed.Select(place => during[place]).Distinct(), Is.EqualTo(new[] { "d" }));

            subject.Remove(added.TextureStream);
            Assert.That(Pick(subject), Is.EqualTo(before));
        }

        [Test]
        public void AHeavierTextureOnlyTakesPlacesAndALighterOneOnlyGivesThem()
        {
            var (a, b, c) = (NewTexture("a"), NewTexture("b"), NewTexture("c"));
            var subject = NewSubject(5, (a, 3f), (b, 2f), (c, 1f));
            var before = Pick(subject);

            subject.SetWeight(b.TextureStream, 6f);
            var heavier = Pick(subject);
            Assert.That(subject.GetWeight(b.TextureStream), Is.EqualTo(6f));
            Assert.That(Places.Where(place => before[place] != heavier[place]), Is.Not.Empty);
            Assert.That(Places.Where(place => before[place] != heavier[place]).All(place => heavier[place] == "b"));

            subject.SetWeight(b.TextureStream, 0f);
            var without = Pick(subject);
            Assert.That(without, Has.No.Member("b"));
            Assert.That(Places.Where(place => before[place] != without[place]).All(place => before[place] == "b"));
        }

        [Test]
        public void NothingIsPickedWhenNothingHasWeight()
        {
            var a = NewTexture("a");
            Assert.That(NewSubject(1, (a, 0f)).Get(0), Is.Null);

            var kinds = new SubjectModel(_space, 1);
            Assert.That(kinds.Get(0), Is.Empty);
            kinds.Add(NewModel("window").ModelStream, 0f);
            Assert.That(kinds.Get(0), Is.Empty);
        }

        // Ids and names --------------------
        [Test]
        public void EachObjectHasAnIdOfItsOwnAndAName()
        {
            var texture = new SingleTexture(_space, Source("a"));
            var others = new IProvider[]
            {
                new SingleTexture(_space, Source("a")), new SingleModel(_space, new SourceModel("a")),
                new SubjectTexture(_space), new SubjectModel(_space),
            };
            var ids = others.Append(texture).Select(each => each.Id).ToArray();
            Assert.That(ids, Is.Unique);
            Assert.That(ids, Has.No.Member(Guid.Empty));

            Assert.That(texture.Name, Is.Empty);
            texture.Name = "강철";
            Assert.That(texture.Name, Is.EqualTo("강철"));
            texture.Name = null;
            Assert.That(texture.Name, Is.Empty);

            var known = NextId();
            Assert.That(new SingleTexture(_space, Source("a"), known, "steel").Id, Is.EqualTo(known));
            Assert.That(() => new SingleTexture(_space, Source("a"), Guid.Empty), Throws.ArgumentException);
            Assert.That(_space.Find<ITexture>(known).Name, Is.EqualTo("steel"));
            Assert.That(_space.Find<IModel>(known), Is.Null);
            Assert.That(_space.Find<ITexture>(Guid.NewGuid()), Is.Null);
        }

        [Test]
        public void ASpaceHasEachIdOnce()
        {
            var (known, fresh) = (Guid.NewGuid(), Guid.NewGuid());
            new SingleTexture(_space, Source("a"), known);
            Assert.That(() => new SubjectModel(_space, id: known),
                Throws.ArgumentException.With.Message.Contains("has the id"));

            var draws = new Queue<Guid>(new[] { known, Guid.Empty, fresh });
            Assert.That(_space.Accept(null, draws.Dequeue), Is.EqualTo(fresh));
            Assert.That(draws, Is.Empty);

            using var other = new DirectMappingSpace();
            Assert.That(new SubjectModel(other, id: known).Id, Is.EqualTo(known));
        }

        [Test]
        public void ARenewedIdChangesNothingElse()
        {
            var (a, b) = (NewTexture("a"), NewTexture("b"));
            var subject = NewSubject(5, (a, 7f), (b, 3f));
            var (picks, old, count) = (Pick(subject), a.Id, 0);
            subject.TextureStream.Subscribe(this).OnUpdated(() => count++);
            a.RenewId();
            a.Name = "other";

            Assert.That(a.Id, Is.Not.EqualTo(old));
            Assert.That(_space.Find<ITexture>(a.Id), Is.SameAs(a));
            Assert.That(_space.Find<ITexture>(old), Is.Null);
            Assert.That(Pick(subject), Is.EqualTo(picks));
            Assert.That(count, Is.Zero);
        }

        // A changed copy and the one that it was made from
        [Test]
        public void AnObjectWithTheOldIdPicksForItself()
        {
            var copy = NewTexture("copy");
            var old = copy.Id;
            var subject = NewSubject(5, (copy, 1f), (NewTexture("b"), 1f));
            var before = Pick(subject);
            Assert.That(() => new SingleTexture(_space, Source("original"), old), Throws.ArgumentException);
            copy.RenewId();
            var original = new SingleTexture(_space, Source("original"), old);
            subject.Add(original.TextureStream, 1f);
            var after = Pick(subject);
            foreach (var name in new[] { "copy", "original", "b" })
                Assert.That(after.Count(pick => pick == name) / 2000.0, Is.EqualTo(1 / 3.0).Within(0.043), name);
            Assert.That(Places.Where(place => before[place] != after[place]).All(place => after[place] == "original"));
        }

        // Groups of models --------------------
        [Test]
        public void AWindowHasItsFrameAndAGlassOfItsOwn()
        {
            var glass = NewSubject(11, (NewTexture("clear"), 7f), (NewTexture("dark"), 3f));
            var window = new SubjectModel(_space);
            window.Add(NewModel("frame", NewTexture("steel").TextureStream).ModelStream);
            window.Add(NewModel("glass", glass.TextureStream).ModelStream);

            Assert.That(window.HasWeights, Is.False);
            foreach (var place in Places)
                Assert.That(Show(window, place), Is.EqualTo($"frame:steel glass:{Name(glass.Get(place))}"));
        }

        [Test]
        public void KindsOfWindowsGiveOneWholeWindow()
        {
            var kinds = new SubjectModel(_space, 4);
            foreach (var (name, weight) in new[] { ("a", 7f), ("b", 3f) })
            {
                var window = new SubjectModel(_space, id: NextId());
                window.Add(NewModel(name + "Frame").ModelStream);
                window.Add(NewModel(name + "Glass").ModelStream);
                kinds.Add(window.ModelStream, weight);
            }

            var windows = Places.Select(place => Show(kinds, place)).ToArray();
            Assert.That(kinds.HasWeights, Is.True);
            Assert.That(
                windows.Distinct(), Is.EquivalentTo(new[] { "aFrame:none aGlass:none", "bFrame:none bGlass:none" }));
            Assert.That(windows.Count(each => each[0] == 'a') / 2000.0, Is.EqualTo(0.7).Within(0.041));
        }

        [Test]
        public void PartsThatShareASubjectGetTheSameTexture()
        {
            var glass = NewSubject(11, (NewTexture("clear"), 1f), (NewTexture("dark"), 1f));
            var window = new SubjectModel(_space);
            window.Add(NewModel("left", glass.TextureStream).ModelStream);
            window.Add(NewModel("right", glass.TextureStream).ModelStream);

            foreach (var place in Places)
                Assert.That(window.Get(place)[0].Texture, Is.SameAs(window.Get(place)[1].Texture));
        }

        // Refusals --------------------
        [Test]
        public void EitherAllStreamsHaveAWeightOrNone()
        {
            var (a, b) = (NewTexture("a").TextureStream, NewTexture("b").TextureStream);
            var subject = new SubjectTexture(_space);
            subject.Add(a);
            Assert.That(() => subject.Add(b, 1f), Throws.InvalidOperationException);
            Assert.That(() => subject.SetWeight(a, 1f), Throws.InvalidOperationException);
            Assert.That(subject.GetWeight(a), Is.Null);

            subject.Remove(a);
            subject.Add(a, 1f);
            Assert.That(() => subject.Add(b), Throws.InvalidOperationException);
            Assert.That(subject.Streams, Is.EqualTo(new[] { a }));
        }

        [TestCase(-1f), TestCase(float.NaN), TestCase(float.PositiveInfinity)]
        public void AWeightIsAFiniteNumberFromZero(float weight)
        {
            var a = NewTexture("a").TextureStream;
            var subject = new SubjectTexture(_space);
            Assert.That(() => subject.Add(a, weight), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(subject.Streams, Is.Empty);

            subject.Add(a, 2f);
            Assert.That(() => subject.SetWeight(a, weight), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(subject.GetWeight(a), Is.EqualTo(2f));
        }

        [Test]
        public void AGroupHasEachStreamOnce()
        {
            var (a, b) = (NewTexture("a").TextureStream, NewTexture("b").TextureStream);
            var subject = new SubjectTexture(_space);
            subject.Add(a, 1f);

            Assert.That(() => subject.Add(a, 1f), Throws.ArgumentException);
            Assert.That(() => subject.Add(null), Throws.ArgumentNullException);
            Assert.That(() => subject.Remove(b), Throws.ArgumentException);
            Assert.That(() => subject.SetWeight(b, 1f), Throws.ArgumentException);
            Assert.That(subject.Streams, Is.EqualTo(new[] { a }));
        }

        [Test]
        public void AConnectionCannotComeBackToItself()
        {
            var (inner, middle, outer) =
                (new SubjectModel(_space), new SubjectModel(_space), new SubjectModel(_space));
            middle.Add(inner.ModelStream);
            outer.Add(middle.ModelStream);

            Assert.That(() => inner.Add(inner.ModelStream), Throws.InvalidOperationException);
            Assert.That(() => inner.Add(outer.ModelStream), Throws.InvalidOperationException);
            Assert.That(inner.Streams, Is.Empty);
            Assert.That(outer.Get(0), Is.Empty);

            inner.Add(NewModel("a").ModelStream);
            Assert.That(Show(outer), Is.EqualTo("a:none"));
        }

        [Test]
        public void SpacesAreNotConnected()
        {
            using var other = new DirectMappingSpace();
            var (steel, stranger) = (NewTexture("steel"), new SingleTexture(other, Source("other")));
            var subject = NewSubject(1);
            var model = NewModel("wall", steel.TextureStream);

            Assert.That(() => subject.Add(stranger.TextureStream), Throws.ArgumentException);
            Assert.That(() => model.TextureStream = stranger.TextureStream, Throws.ArgumentException);
            Assert.That(model.TextureStream, Is.SameAs(steel.TextureStream));
            var count = _space.Providers.Count;
            Assert.That(() => NewModel("door", stranger.TextureStream), Throws.ArgumentException);
            Assert.That(() => new SingleTexture(_space, null), Throws.ArgumentNullException);
            Assert.That(() => new SubjectModel(null), Throws.ArgumentNullException);
            Assert.That(_space.Providers, Has.Count.EqualTo(count));
        }

        // Changes --------------------
        [Test]
        public void EachChangeIsHeardOnceEvenWhenItComesOnTwoWays()
        {
            var steel = NewTexture("steel");
            var window = new SubjectModel(_space);
            window.Add(NewModel("frame", steel.TextureStream).ModelStream);
            window.Add(NewModel("handle", steel.TextureStream).ModelStream);
            var heard = new List<string>();
            window.ModelStream.Subscribe(this).OnUpdated(() => heard.Add(Show(window)));

            steel.Source = Source("gold");
            Assert.That(heard, Is.EqualTo(new[] { "frame:gold handle:gold" }));

            steel.Source = Source("red");
            Assert.That(heard, Has.Count.EqualTo(2));

            window.ModelStream.Unsubscribe(this);
            steel.Source = Source("blue");
            Assert.That(heard, Has.Count.EqualTo(2));
        }

        [Test]
        public void EveryKindOfChangeIsHeard()
        {
            var (a, b) = (NewTexture("a"), NewTexture("b"));
            var subject = new SubjectTexture(_space, 1);
            var model = NewModel("wall", subject.TextureStream);
            var group = new SubjectModel(_space);
            group.Add(model.ModelStream);
            var count = 0;
            group.ModelStream.Subscribe(this).OnUpdated(() => count++);

            Changes(1, () => subject.Add(a.TextureStream, 1f));
            Changes(1, () => subject.SetWeight(a.TextureStream, 2f));
            Changes(0, () => subject.SetWeight(a.TextureStream, 2f));
            Changes(1, () => a.Source = Source("c"));
            Changes(0, () => a.Source = a.Source);
            Changes(1, () => subject.Remove(a.TextureStream));
            Changes(1, () => model.Source = new SourceModel("door"));
            Changes(0, () => model.Source = new SourceModel("door"));
            Changes(1, () => model.TextureStream = b.TextureStream);
            Changes(0, () => model.TextureStream = b.TextureStream);
            Changes(1, () => group.TextureOverride = a.TextureStream);
            Changes(1, () => group.TextureOverride = null);
            Changes(0, () => a.Source = Source("d"));
            Changes(1, () => group.Remove(model.ModelStream));
            Changes(0, () => model.Source = new SourceModel("wall"));

            void Changes(int expected, Action action)
            {
                count = 0;
                action();
                Assert.That(count, Is.EqualTo(expected));
            }
        }

        [Test]
        public void AChangeWhileOthersAreToldReachesThemToo()
        {
            var texture = NewTexture("a");
            var (first, second) = (new object(), new object());
            var seen = new List<string>[] { new(), new() };
            texture.TextureStream.Subscribe(first).OnUpdated(() => See(0));
            texture.TextureStream.Subscribe(second).OnUpdated(() => See(1));

            texture.Source = Source("b");
            Assert.That(seen[0].Last(), Is.EqualTo("c"));
            Assert.That(seen[1].Last(), Is.EqualTo("c"));

            // Both of them would like to have c, and the first one to come changes it.
            void See(int index)
            {
                seen[index].Add(Name(texture.Get(0)));
                if (Name(texture.Get(0)) == "b" && seen[1 - index].Count > 0) texture.Source = Source("c");
            }
        }

        [TestCase(true), TestCase(false)]
        public void ASubscriberThatFailsCutsNoConnection(bool hasHandler)
        {
            var reported = new List<Exception>();
            if (hasHandler) ExceptionHandler.SetHandler(reported.Add);
            var steel = NewTexture("steel");
            var (frame, window) = (NewModel("frame", steel.TextureStream), new SubjectModel(_space));
            window.Add(frame.ModelStream);
            var count = 0;
            frame.ModelStream.Subscribe(this).OnUpdated(() => throw new InvalidOperationException("subscriber"));
            window.ModelStream.Subscribe(this).OnUpdated(() => count++);

            void Change(string name) => steel.Source = Source(name);
            if (hasHandler) Change("gold");
            else Assert.That(() => Change("gold"), Throws.InvalidOperationException.With.Message.EqualTo("subscriber"));

            Assert.That(reported, Has.Count.EqualTo(hasHandler ? 1 : 0));
            Assert.That(count, Is.EqualTo(1));
            Assert.That(Show(window), Is.EqualTo("frame:gold"));

            // Only the subscriber that failed is gone.
            Change("red");
            Assert.That(count, Is.EqualTo(2));
            Assert.That(Show(window), Is.EqualTo("frame:red"));
        }

        // Ends --------------------
        [Test]
        public void ReceiversOutliveTheirProviders()
        {
            var (steel, a, b) = (NewTexture("steel"), NewTexture("a"), NewTexture("b"));
            var frame = new SingleModel(_space, new SourceModel("frame", Source("own")), steel.TextureStream);
            var kinds = NewSubject(2, (a, 1f), (b, 1f));
            var glass = NewModel("glass", kinds.TextureStream);
            var window = new SubjectModel(_space);
            window.Add(frame.ModelStream);
            window.Add(glass.ModelStream);
            var heard = new List<string>();
            window.ModelStream.Subscribe(this).OnUpdated(() => heard.Add(Show(window)));
            a.Dispose();
            Assert.That(kinds.Streams, Is.EqualTo(new[] { b.TextureStream }));

            steel.Dispose();
            Assert.That(frame.TextureStream, Is.Null);
            kinds.Dispose();
            glass.Dispose();

            Assert.That(heard, Is.EqualTo(new[]
            {
                "frame:steel glass:b", "frame:own glass:b", "frame:own glass:none", "frame:own",
            }));
        }

        [Test]
        public void AnOverrideThatEndsUncoversTheGroup()
        {
            var gold = NewTexture("gold");
            var window = new SubjectModel(_space);
            window.Add(NewModel("frame", NewTexture("steel").TextureStream).ModelStream);
            window.TextureOverride = gold.TextureStream;
            gold.Dispose();

            Assert.That(window.TextureOverride, Is.Null);
            Assert.That(Show(window), Is.EqualTo("frame:steel"));
        }

        [Test]
        public void ProvidersOutliveTheirReceivers()
        {
            var steel = NewTexture("steel");
            var frame = NewModel("frame", steel.TextureStream);
            var window = new SubjectModel(_space);
            window.Add(frame.ModelStream);
            window.TextureOverride = steel.TextureStream;
            window.Dispose();
            Assert.That(Show(frame), Is.EqualTo("frame:steel"));

            frame.Dispose();
            steel.Source = Source("gold");
            Assert.That(Name(steel.Get(0)), Is.EqualTo("gold"));
        }

        [Test]
        public void AProviderDoesNotHoldReceiversThatHaveEnded()
        {
            var (steel, wall) = (NewTexture("steel"), NewModel("wall"));
            var ended = Connect();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Assert.That(ended.Where(each => each.IsAlive).Select(each => each.Target.GetType().Name), Is.Empty);
            GC.KeepAlive(steel);
            GC.KeepAlive(wall);

            [MethodImpl(MethodImplOptions.NoInlining)]
            WeakReference[] Connect()
            {
                var model = new SingleModel(_space, new SourceModel("frame"), steel.TextureStream);
                var texture = new SubjectTexture(_space);
                var (group, cover) = (new SubjectModel(_space), new SubjectModel(_space));
                texture.Add(steel.TextureStream);
                group.Add(wall.ModelStream);
                cover.TextureOverride = steel.TextureStream;
                var all = new IDisposable[] { model, texture, group, cover };
                foreach (var each in all) each.Dispose();

                return all.Select(each => new WeakReference(each)).ToArray();
            }
        }

        [Test]
        public void SubscribersHearOfTheEndOnce()
        {
            var texture = NewTexture("a");
            var heard = new List<string>();
            texture.TextureStream.Subscribe(this)
                .OnUpdated(() => heard.Add("changed")).OnDisposed(() => heard.Add("ended"));
            texture.Dispose();
            texture.Dispose();

            Assert.That(heard, Is.EqualTo(new[] { "ended" }));
            Assert.That(texture.IsDisposed && texture.TextureStream.IsDisposed);
        }

        [Test]
        public void ASpaceEndsWithAllThatIsInIt()
        {
            var texture = NewTexture("a");
            var model = NewModel("wall", texture.TextureStream);
            var heard = new List<string>();
            model.ModelStream.Subscribe(this)
                .OnUpdated(() => heard.Add("changed")).OnDisposed(() => heard.Add("ended"));
            NewTexture("other").Dispose();
            Assert.That(_space.Providers, Is.EqualTo(new IProvider[] { texture, model }));

            // Nobody hears of the steps between, such as the texture that ends before the model.
            _space.Dispose();
            _space.Dispose();
            Assert.That(heard, Is.EqualTo(new[] { "ended" }));
            Assert.That(texture.IsDisposed && model.IsDisposed && _space.IsDisposed);
            Assert.That(_space.Providers, Is.Empty);
            Assert.That(() => NewTexture("b"), Throws.TypeOf<ObjectDisposedException>());
            Assert.That(() => _space.Save(), Throws.TypeOf<ObjectDisposedException>());
            Assert.That(() => _space.Save("space"), Throws.TypeOf<ObjectDisposedException>());
            Assert.That(() => _space.Write(), Throws.TypeOf<ObjectDisposedException>());
            Assert.That(() => _space.Restore(new Dictionary<string, string>()),
                Throws.TypeOf<ObjectDisposedException>());
            Assert.That(() => _space.AddFile("house"), Throws.TypeOf<ObjectDisposedException>());
            Assert.That(() => _space.Export(), Throws.TypeOf<ObjectDisposedException>());
            Assert.That(() => _space.Read("{}"), Throws.TypeOf<ObjectDisposedException>());
        }

        [Test]
        public void NothingCanBeDoneWithWhatHasEnded()
        {
            var (texture, model, subject, group) =
                (NewTexture("a"), NewModel("wall"), NewSubject(1), new SubjectModel(_space));
            foreach (var each in _space.Providers) each.Dispose();
            var alive = NewTexture("b");
            var receiver = NewModel("door", alive.TextureStream);

            Refuses(() => texture.Get(0));
            Refuses(() => texture.Source = Source("b"));
            Refuses(() => texture.TextureStream.Subscribe(this));
            Refuses(() => texture.RenewId());
            Refuses(() => texture.File = "house");
            Refuses(() => model.Get(0));
            Refuses(() => model.Source = new SourceModel("door"));
            Refuses(() => model.TextureStream = alive.TextureStream);
            Refuses(() => subject.Get(0));
            Refuses(() => subject.Add(alive.TextureStream));
            Refuses(() => group.TextureOverride = alive.TextureStream);
            Refuses(() => receiver.TextureStream = texture.TextureStream);
            Assert.That(receiver.TextureStream, Is.SameAs(alive.TextureStream));

            void Refuses(TestDelegate action) => Assert.That(action, Throws.TypeOf<ObjectDisposedException>());
        }

        [Test]
        public void AStreamKnowsItsProvider()
        {
            var (texture, model) = (NewTexture("a"), NewModel("wall"));
            Assert.That(texture.TextureStream.Provider, Is.SameAs(texture));
            Assert.That(model.ModelStream.Provider, Is.SameAs(model));
        }
    }
}
