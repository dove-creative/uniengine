using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BlackThunder.UniEngine.DirectMapping;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("DirectMapping")]
    public class DirectMappingStateTests
    {
        private const int SlotCount = 3;
        private const int PlaceCount = 60;


        [TestCase(0), TestCase(1), TestCase(2), Category("RandomContinuous")]
        public Task RandomConnections(int seed) => RandomContinuousTest.RunAsync(
            new InfrastructureContinuousProject(_ =>
                from action in new[]
                {
                    "Add", "Add", "Remove", "Heavier", "Lighter", "Zero", "Replace", "End", "Frame", "Override",
                }
                from slot in Enumerable.Range(0, SlotCount)
                select $"{action} {slot}", Verify), seed);

        // A window with a frame, whose texture is connected directly, and a glass, whose texture is picked. The model
        // keeps the weights and connections by the numbers of the textures. Only the last step is looked at for each
        // place, because every shorter history has been verified on its own.
        private static void Verify(string[] history)
        {
            var names = Enumerable.Range(0, SlotCount).Select(slot => $"{slot}").ToArray();
            var textures = names.Select(name => new DirectMapping.Texture(Source(name))).ToArray();
            var subject = new SubjectTexture(9);
            var frame = new DirectMapping.Model(new SourceModel("frame", Source("own")));
            var glass = new DirectMapping.Model(new SourceModel("glass"), subject.TextureStream);
            var window = new SubjectModel();
            window.Add(frame.ModelStream);
            window.Add(glass.ModelStream);

            var weights = new Dictionary<int, float>();
            int? frameSlot = null, overrideSlot = null;
            var picks = GetPicks();
            var heard = 0;
            window.ModelStream.Subscribe(weights).OnUpdated(() => heard++);

            for (int i = 0; i < history.Length; i++)
            {
                var step = history[i];
                var (action, slot) = (step.Split(' ')[0], int.Parse(step.Split(' ')[1]));
                var isLast = i == history.Length - 1;
                if (isLast) picks = GetPicks();

                var stream = textures[slot].TextureStream;
                var isCandidate = weights.ContainsKey(slot);
                var isUsed = isCandidate || frameSlot == slot || overrideSlot == slot;
                var expected = 0;
                heard = 0;
                switch (action)
                {
                    case "Add" when !isCandidate:
                        subject.Add(stream, weights[slot] = slot + 1f);
                        expected = 1;
                        break;
                    case "Remove" when isCandidate:
                        subject.Remove(stream);
                        weights.Remove(slot);
                        expected = 1;
                        break;
                    case "Heavier" when isCandidate:
                        SetWeight(weights[slot] + 1f);
                        break;
                    case "Lighter" when isCandidate:
                        SetWeight(weights[slot] / 2f);
                        break;
                    case "Zero" when isCandidate:
                        SetWeight(0f);
                        break;
                    case "Replace":
                        names[slot] += "'";
                        textures[slot].Source = Source(names[slot]);
                        expected = isUsed ? 1 : 0;
                        break;
                    case "End":
                        textures[slot].Dispose();
                        textures[slot] = new DirectMapping.Texture(Source(names[slot]));
                        weights.Remove(slot);
                        if (frameSlot == slot) frameSlot = null;
                        if (overrideSlot == slot) overrideSlot = null;
                        expected = isUsed ? 1 : 0;
                        break;
                    case "Frame":
                        frameSlot = frameSlot == slot ? null : slot;
                        frame.TextureStream = frameSlot.HasValue ? stream : null;
                        expected = 1;
                        break;
                    case "Override":
                        overrideSlot = overrideSlot == slot ? null : slot;
                        window.TextureOverride = overrideSlot.HasValue ? stream : null;
                        expected = 1;
                        break;
                }

                Assert.That(heard, Is.EqualTo(expected), step);
                if (isLast) Check(step, slot);

                void SetWeight(float weight)
                {
                    expected = weights[slot] == weight ? 0 : 1;
                    subject.SetWeight(stream, weights[slot] = weight);
                }
            }

            window.Dispose();
            glass.Dispose();
            frame.Dispose();
            subject.Dispose();
            foreach (var texture in textures) texture.Dispose();

            int?[] GetPicks() => Enumerable.Range(0, PlaceCount)
                .Select(place => Name(subject.Get(place)))
                .Select(name => name == null ? (int?)null : name[0] - '0')
                .ToArray();

            void Check(string step, int slot)
            {
                var before = picks;
                picks = GetPicks();
                var candidates = weights.Where(each => each.Value > 0f).Select(each => each.Key).ToArray();
                Assert.That(subject.Streams, Is.EquivalentTo(weights.Keys.Select(key => textures[key].TextureStream)));

                for (int place = 0; place < PlaceCount; place++)
                {
                    var pick = picks[place];
                    Assert.That(pick.HasValue, Is.EqualTo(candidates.Length > 0), step);
                    if (pick.HasValue) Assert.That(candidates, Has.Member(pick.Value), step);

                    // Only the texture of this step can win or lose a place.
                    if (pick != before[place]) Assert.That(pick == slot || before[place] == slot, step);

                    var models = window.Get(place).Select(model => (model.ModelPath, Name(model.Texture)));
                    var cover = overrideSlot.HasValue ? names[overrideSlot.Value] : null;
                    var expected = new[]
                    {
                        ("frame", cover ?? (frameSlot.HasValue ? names[frameSlot.Value] : "own")),
                        ("glass", cover ?? (pick.HasValue ? names[pick.Value] : null)),
                    };

                    Assert.That(models, Is.EqualTo(expected), step);
                }
            }
        }

        private static SourceTexture Source(string name) => new(new Dictionary<string, string> { ["color"] = name });
        private static string Name(SourceTexture texture) => texture?.TypeTextures["color"];
    }
}
