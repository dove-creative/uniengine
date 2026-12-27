using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BlackThunder.UniEngine.DirectMapping;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("DirectMapping")]
    public class DirectMappingLodStateTests
    {
        private const int SlotCount = 3;
        private const int LevelCount = 4;


        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomLevels(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ => new[] { "Reload", "Renew", "Override" }
                .Concat(
                    from action in new[] { "PutModel", "PutTexture", "PutCover" }
                    from slot in Enumerable.Range(0, SlotCount)
                    from level in Enumerable.Range(0, LevelCount)
                    select $"{action} {slot} {level}")
                .Concat(
                    from action in new[]
                    {
                        "TakeModel", "TakeTexture", "TakeCover", "ReplaceModel", "ReplaceTexture", "EndModel",
                        "EndTexture",
                    }
                    from slot in Enumerable.Range(0, SlotCount)
                    select $"{action} {slot}"), Verify), seed);

        // A group with one model for each level and one that has no levels. All of them ask the same textures, and the
        // cover has levels of its own from the same pictures. The dictionaries keep the level of each slot.
        private static void Verify(string[] history)
        {
            var space = new DirectMappingSpace();
            var modelNames = Enumerable.Range(0, SlotCount).Select(slot => $"m{slot}").ToArray();
            var textureNames = Enumerable.Range(0, SlotCount).Select(slot => $"t{slot}").ToArray();
            var pictures = textureNames.Select(name => new SingleTexture(space, Source(name))).ToArray();
            var (textures, cover, models) = (new LodTexture(space), new LodTexture(space), new LodModel(space));
            var parts = modelNames.Select(NewPart).ToArray();
            var wall = NewPart("wall");
            var group = new SubjectModel(space);
            group.Add(models.ModelStream);
            group.Add(wall.ModelStream);

            var modelLevels = new Dictionary<int, int>();
            var textureLevels = new Dictionary<int, int>();
            var coverLevels = new Dictionary<int, int>();
            var isCovered = false;
            var heard = 0;
            Listen();

            foreach (var step in history)
            {
                var words = step.Split(' ');
                var slot = words.Length > 1 ? int.Parse(words[1]) : 0;
                var level = words.Length > 2 ? int.Parse(words[2]) : 0;
                var expected = 0;
                heard = 0;
                switch (words[0])
                {
                    case "PutModel":
                        expected = Put(models, parts[slot].ModelStream, modelLevels);
                        break;
                    case "PutTexture":
                        expected = Put(textures, pictures[slot].TextureStream, textureLevels);
                        break;
                    case "PutCover":
                        expected = Put(cover, pictures[slot].TextureStream, coverLevels) > 0 && isCovered ? 1 : 0;
                        break;
                    case "TakeModel":
                        expected = Take(models, parts[slot].ModelStream, modelLevels);
                        break;
                    case "TakeTexture":
                        expected = Take(textures, pictures[slot].TextureStream, textureLevels);
                        break;
                    case "TakeCover":
                        expected = Take(cover, pictures[slot].TextureStream, coverLevels) > 0 && isCovered ? 1 : 0;
                        break;
                    case "ReplaceModel":
                        parts[slot].Source = new SourceModel(modelNames[slot] += "'");
                        expected = modelLevels.ContainsKey(slot) ? 1 : 0;
                        break;
                    case "ReplaceTexture":
                        pictures[slot].Source = Source(textureNames[slot] += "'");
                        expected = IsPictureUsed(slot) ? 1 : 0;
                        break;
                    case "EndModel":
                        parts[slot].Dispose();
                        parts[slot] = NewPart(modelNames[slot]);
                        expected = modelLevels.Remove(slot) ? 1 : 0;
                        break;
                    case "EndTexture":
                        expected = IsPictureUsed(slot) ? 1 : 0;
                        pictures[slot].Dispose();
                        pictures[slot] = new SingleTexture(space, Source(textureNames[slot]));
                        textureLevels.Remove(slot);
                        coverLevels.Remove(slot);
                        break;
                    case "Override":
                        isCovered = !isCovered;
                        group.TextureOverride = isCovered ? cover.TextureStream : null;
                        expected = 1;
                        break;
                    case "Renew":
                        foreach (var each in space.Providers) each.RenewId();
                        break;
                    case "Reload":
                        Reload();
                        break;
                }

                Assert.That(heard, Is.EqualTo(expected), step);

                // A level or a slot that is taken already is refused, and nothing changes.
                int Put<T>(LodProvider<T> lod, Stream<T> stream, Dictionary<int, int> levels)
                {
                    if (levels.ContainsKey(slot) || levels.ContainsValue(level))
                    {
                        Assert.That(() => lod.Add(stream, level), Throws.ArgumentException, step);
                        return 0;
                    }

                    lod.Add(stream, level);
                    levels.Add(slot, level);
                    return 1;
                }

                int Take<T>(LodProvider<T> lod, Stream<T> stream, Dictionary<int, int> levels)
                {
                    if (levels.Remove(slot))
                    {
                        lod.Remove(stream);
                        return 1;
                    }

                    Assert.That(() => lod.Remove(stream), Throws.ArgumentException, step);
                    return 0;
                }
            }

            // Every shorter history has been verified on its own, so only the end is looked at.
            for (int level = 0; level <= LevelCount; level++)
            {
                var expected = new List<(string, string)>();
                if (Pick(modelLevels, level) is { } model)
                    expected.Add((modelNames[model], GetTexture(modelLevels[model])));
                expected.Add(("wall", GetTexture(level)));

                Assert.That(group.Get(0, level).Select(each => (each.ModelPath, Name(each.Texture))),
                    Is.EqualTo(expected), $"{history.LastOrDefault()} at {level}");
            }

            Assert.That(models.Streams.Select(models.GetLevel), Is.EqualTo(modelLevels.Values.OrderBy(each => each)));
            space.Dispose();

            SingleModel NewPart(string name) => new(space, new SourceModel(name), textures.TextureStream);
            void Listen() => group.ModelStream.Subscribe(modelLevels).OnUpdated(() => heard++);
            bool IsPictureUsed(int slot) =>
                textureLevels.ContainsKey(slot) || (isCovered && coverLevels.ContainsKey(slot));

            string GetTexture(int level)
            {
                if (isCovered && Pick(coverLevels, level) is { } covering) return textureNames[covering];
                return Pick(textureLevels, level) is { } own ? textureNames[own] : null;
            }

            void Reload()
            {
                var old = space;
                var files = 0;
                foreach (var each in old.Providers) each.File = $"{files++ % 3}";
                space = DirectMappingSpace.Open(old.Write());
                pictures = pictures.Select(each => space.Find<SingleTexture>(each.Id)).ToArray();
                parts = parts.Select(each => space.Find<SingleModel>(each.Id)).ToArray();
                (textures, cover) = (space.Find<LodTexture>(textures.Id), space.Find<LodTexture>(cover.Id));
                (models, group) = (space.Find<LodModel>(models.Id), space.Find<SubjectModel>(group.Id));
                old.Dispose();
                Listen();
                heard = 0;
            }
        }

        // The farthest level up to the one that is asked for, or else the nearest one. The slot, if there is one.
        private static int? Pick(Dictionary<int, int> levels, int level)
        {
            if (levels.Count == 0) return null;

            var near = levels.Where(each => each.Value <= level).OrderByDescending(each => each.Value);
            return near.Concat(levels.OrderBy(each => each.Value)).First().Key;
        }

        private static SourceTexture Source(string name) => new(new Dictionary<string, string> { ["color"] = name });
        private static string Name(SourceTexture texture) => texture?.TypeTextures["color"];
    }
}
