using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Storage;
using BlackThunder.UniEngine.Utilities.Json;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemStorage")]
    public class GeoValueConverterTests
    {
        // Internal
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions().AddGeoSystemConverters();
        private const string PlanarHinge = "{\"Position\":{\"X\":0,\"Y\":1.5},\"Rotation\":30,\"Distance\":2}";


        // Content --------------------
        // Valid values
        private static IEnumerable<TestCaseData> Values()
        {
            yield return new TestCaseData(new Location(2.5f),
                "{\"IsForward\":true,\"Kind\":\"Distance\",\"Value\":2.5}");
            yield return new TestCaseData(new Location(0.5f, LocationKind.Rate, false),
                "{\"IsForward\":false,\"Kind\":\"Rate\",\"Value\":0.5}");
            yield return new TestCaseData(new Hinge<Vector2, float>(new Vector2(0, 1.5f), 30, 2), PlanarHinge);
            yield return new TestCaseData(
                new Hinge<Vector3, Quaternion>(new Vector3(1, 2, 3), new Quaternion(0, 0, 0, 1), 4),
                "{\"Position\":{\"X\":1,\"Y\":2,\"Z\":3},"
                + "\"Rotation\":{\"X\":0,\"Y\":0,\"Z\":0,\"W\":1},\"Distance\":4}");
        }

        [TestCaseSource(nameof(Values))]
        public void AValueIsWrittenInItsShapeAndReadBack(object value, string json)
        {
            Assert.That(JsonSerializer.Serialize(value, value.GetType(), Options), Is.EqualTo(json));
            Assert.That(JsonSerializer.Deserialize(json, value.GetType(), Options), Is.EqualTo(value));
        }

        [Test]
        public void NamesHaveNoCaseAndNoOrder()
        {
            const string Json = "{\"value\":2.5,\"KIND\":\"Rate\",\"isforward\":false}";
            Assert.That(JsonSerializer.Deserialize<Location>(Json, Options),
                Is.EqualTo(new Location(2.5f, LocationKind.Rate, false)));
        }

        // Broken values
        [TestCase("null")]
        [TestCase("[]")]
        [TestCase("{\"IsForward\":true,\"Kind\":\"Distance\"}")]
        [TestCase("{\"IsForward\":true,\"Kind\":\"Distance\",\"Value\":1,\"Value\":1}")]
        [TestCase("{\"IsForward\":true,\"Kind\":\"Distance\",\"Value\":1,\"Other\":1}")]
        [TestCase("{\"IsForward\":true,\"Kind\":\"Elsewhere\",\"Value\":1}")]
        [TestCase("{\"IsForward\":true,\"Kind\":0,\"Value\":1}")]
        [TestCase("{\"IsForward\":1,\"Kind\":\"Distance\",\"Value\":1}")]
        [TestCase("{\"IsForward\":true,\"Kind\":\"Distance\",\"Value\":1e99}")]
        [TestCase("{\"IsForward\":true,\"Kind\":\"Distance\",\"Value\":\"1\"}")]
        public void ABrokenLocationIsAnError(string json) =>
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Location>(json, Options));

        [TestCase("\"Rotation\":30", "\"Rotation\":null")]
        [TestCase("\"Rotation\":30", "\"Rotation\":1e99")]
        [TestCase("\"Y\":1.5", "\"Z\":1.5")]
        [TestCase(",\"Distance\":2", "")]
        public void ABrokenHingeIsAnError(string part, string broken) => Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<Hinge<Vector2, float>>(PlanarHinge.Replace(part, broken), Options));

        [Test]
        public void AValueThatIsNotFiniteIsNotWritten()
        {
            foreach (var value in new object[]
                {
                    new Location(float.NaN), new Hinge<Vector2, float>(Vector2.Zero, float.NaN, 0),
                    new Hinge<Vector2, float>(Vector2.Zero, 0, float.PositiveInfinity),
                    new Hinge<Vector2, float>(new Vector2(float.NaN, 0), 0, 0),
                })
                Assert.Throws<JsonException>(() => JsonSerializer.Serialize(value, value.GetType(), Options));
        }

        // Options
        [Test]
        public void ConvertersAreAddedOnce()
        {
            var options = new JsonSerializerOptions().AddUniEngineConverters();
            var count = options.Converters.Count;
            Assert.That(options.AddGeoSystemConverters(), Is.SameAs(options));
            Assert.That(options.Converters, Has.Count.EqualTo(count + 3));
            Assert.That(options.AddGeoSystemConverters().Converters, Has.Count.EqualTo(count + 3));
            Assert.That(options.Converters.Select(each => each.GetType()).Distinct().Count(),
                Is.EqualTo(options.Converters.Count));
        }
    }
}
