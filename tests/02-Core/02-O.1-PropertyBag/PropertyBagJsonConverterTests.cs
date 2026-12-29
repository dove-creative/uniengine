using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using BlackThunder.UniEngine.Core;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    public class PropertyBagJsonConverterTests
    {
        // Internal
        private class Fox
        {
            public string Name;
        }

        private class Segment : ReadOnlySequenceSegment<byte>
        {
            public Segment(string text, Segment before)
            {
                Memory = Encoding.UTF8.GetBytes(text);
                if (before == null) return;

                RunningIndex = before.RunningIndex + before.Memory.Length;
                before.Next = this;
            }
        }

        private static JsonSerializerOptions Create(PropertyBagJsonConverter converter = null) => new()
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Converters = { converter ?? new PropertyBagJsonConverter() },
        };

        private static JsonSerializerOptions CreateWith(params Fox[] foxes) => Create(new PropertyBagJsonConverter(
            value => (value as Fox)?.Name,
            id => foxes.FirstOrDefault(fox => fox.Name == id)));

        private static PropertyBag Reload(PropertyBag bag, JsonSerializerOptions options) =>
            JsonSerializer.Deserialize<PropertyBag>(JsonSerializer.Serialize(bag, options), options);


        // Content --------------------
        // Plain values
        [Test]
        public void PlainValuesAreWrittenAsTheyAre()
        {
            var bag = new PropertyBag("라이벌", "여우");
            bag.Add("진 횟수", 2);
            bag.Add("명중률", 0.5f);
            bag.Add("거리", 2f);
            bag.Add("만남", true);
            bag.Add<object>("선물", null);

            Assert.That(
                JsonSerializer.Serialize(bag, Create()),
                Is.EqualTo("{\"라이벌\":\"여우\",\"진 횟수\":2,\"명중률\":0.5,"
                    + "\"거리\":2.0,\"만남\":true,\"선물\":null}"));
        }

        [TestCase("")]
        [TestCase("text with \"quotes\" and\nlines")]
        [TestCase("2")]
        [TestCase(0)]
        [TestCase(int.MinValue)]
        [TestCase(int.MaxValue)]
        [TestCase(0f)]
        [TestCase(-0f)]
        [TestCase(3f)]
        [TestCase(0.1f)]
        [TestCase(1.5e-10f)]
        [TestCase(float.Epsilon)]
        [TestCase(float.MinValue)]
        [TestCase(float.MaxValue)]
        [TestCase(16777216f)]
        [TestCase(true)]
        [TestCase(false)]
        [TestCase(null)]
        public void PlainValuesKeepTheirTypes(object value)
        {
            var again = Reload(new PropertyBag("value", value), Create());

            Assert.That(again.Count, Is.EqualTo(1));
            Assert.That(again["value"]?.GetType(), Is.EqualTo(value?.GetType()));
            Assert.That(again["value"], Is.EqualTo(value));
            if (value is float number)
                Assert.That(BitConverter.SingleToInt32Bits(again.Get<float>("value")),
                    Is.EqualTo(BitConverter.SingleToInt32Bits(number)));
        }

        [Test]
        public void NumbersDoNotDependOnTheCulture()
        {
            var culture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                Assert.That(JsonSerializer.Serialize(new PropertyBag("a", 0.5f), Create()), Is.EqualTo("{\"a\":0.5}"));
                Assert.That(Reload(new PropertyBag("a", 0.5f), Create()).Get<float>("a"), Is.EqualTo(0.5f));
            }
            finally
            {
                CultureInfo.CurrentCulture = culture;
            }
        }

        [TestCase("1e5", 100000f)]
        [TestCase("1E5", 100000f)]
        [TestCase("1.0", 1f)]
        [TestCase("1", 1)]
        public void NumbersAreReadInEveryNotation(string digits, object value)
        {
            var again = JsonSerializer.Deserialize<PropertyBag>($"{{\"a\":{digits}}}", Create());
            Assert.That(again["a"], Is.EqualTo(value).And.TypeOf(value.GetType()));
        }

        // As it comes out of a stream whose buffer ended in the middle.
        [Test]
        public void NumbersCanLieInTwoBuffers()
        {
            var last = new Segment("{\"a\":12", null);
            var first = last;
            last = new Segment(".5}", first);

            var text = new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);
            var reader = new Utf8JsonReader(text);
            var again = JsonSerializer.Deserialize<PropertyBag>(ref reader, Create());
            Assert.That(again.Get<float>("a"), Is.EqualTo(12.5f));
        }

        [Test]
        public void EmptyAndMissingBagsAreToldApart()
        {
            Assert.That(JsonSerializer.Serialize(new PropertyBag(), Create()), Is.EqualTo("{}"));
            Assert.That(Reload(new PropertyBag(), Create()).Count, Is.Zero);
            Assert.That(JsonSerializer.Deserialize<PropertyBag>("null", Create()), Is.Null);
        }

        [Test]
        public void ReadValuesCanBeReplacedLikeAnyOther()
        {
            var again = Reload(new PropertyBag("count", 2), Create());
            again.Set("count", again.Get<int>("count") + 1);
            Assert.That(again.Get<int>("count"), Is.EqualTo(3));
        }

        // References
        [Test]
        public void OtherValuesAreWrittenByTheirIds()
        {
            var fox = new Fox { Name = "fox" };
            var options = CreateWith(fox);
            var bag = new PropertyBag("rival", fox);
            bag.Add("name", "fox");

            var json = JsonSerializer.Serialize(bag, options);
            Assert.That(json, Is.EqualTo("{\"rival\":{\"Id\":\"fox\"},\"name\":\"fox\"}"));

            var again = JsonSerializer.Deserialize<PropertyBag>(json, options);
            Assert.That(again.Get<Fox>("rival"), Is.SameAs(fox));
            Assert.That(again.Get<string>("name"), Is.EqualTo("fox"));
        }

        [Test]
        public void ValueTypesCanHaveIdsAsWell()
        {
            var options = Create(new PropertyBagJsonConverter(
                value => value is DayOfWeek day ? day.ToString() : null,
                id => Enum.Parse<DayOfWeek>(id)));

            var bag = new PropertyBag();
            bag.Set("day", DayOfWeek.Friday);
            Assert.That(Reload(bag, options).Get<DayOfWeek>("day"), Is.EqualTo(DayOfWeek.Friday));
        }

        [Test]
        public void ValuesWithoutAnIdAreRefusedByName()
        {
            var values = new object[] { new Fox(), 1L, 1.5, 'c', DayOfWeek.Friday, Vector3.One, new[] { 1 } };
            var empty = Create(new PropertyBagJsonConverter(_ => "", id => id));
            foreach (var options in new[] { Create(), CreateWith(), empty })
            {
                foreach (var value in values)
                {
                    Assert.That(
                        () => JsonSerializer.Serialize(new PropertyBag("odd one", value), options),
                        Throws.TypeOf<JsonException>().With.Message.Contains("'odd one'")
                            .And.Message.Contains(value.GetType().Name));
                }
            }
        }

        [Test]
        public void KeysThatAreNoStringsAreRefused([Values(1, DayOfWeek.Friday)] object key)
        {
            Assert.That(
                () => JsonSerializer.Serialize(new PropertyBag(key, "value"), Create()),
                Throws.TypeOf<JsonException>().With.Message.Contains($"'{key}'"));
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void NumbersThatJsonDoesNotKnowAreRefused(float value)
        {
            Assert.That(
                () => JsonSerializer.Serialize(new PropertyBag("odd one", value), Create()),
                Throws.TypeOf<JsonException>().With.Message.Contains("'odd one'"));
        }

        [TestCase("[]")]
        [TestCase("1")]
        [TestCase("{\"a\":1,\"a\":2}")]
        [TestCase("{\"a\":[1]}")]
        [TestCase("{\"a\":2147483648}")]
        [TestCase("{\"a\":1e999}")]
        [TestCase("{\"a\":{}}")]
        [TestCase("{\"a\":{\"Id\":1}}")]
        [TestCase("{\"a\":{\"Id\":null}}")]
        [TestCase("{\"a\":{\"id\":\"fox\"}}")]
        [TestCase("{\"a\":{\"Id\":\"fox\",\"Name\":\"fox\"}}")]
        [TestCase("{\"a\":{\"Id\":\"wolf\"}}")]
        public void BrokenTextIsRefused(string json)
        {
            var options = CreateWith(new Fox { Name = "fox" });
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PropertyBag>(json, options));
        }

        [Test]
        public void ReferencesNeedAWayToFindThem()
        {
            Assert.That(
                () => JsonSerializer.Deserialize<PropertyBag>("{\"a\":{\"Id\":\"fox\"}}", Create()),
                Throws.TypeOf<JsonException>().With.Message.Contains("'fox'").And.Message.Contains("'a'"));

            Assert.Throws<ArgumentNullException>(() => new PropertyBagJsonConverter(null, id => id));
            Assert.Throws<ArgumentNullException>(() => new PropertyBagJsonConverter(value => null, null));
        }

        [Test]
        public void BagsCanBeAnywhereInOtherData()
        {
            var bags = new List<PropertyBag> { new("a", 1), null, new("b", 2f) };
            var options = Create();
            var again = JsonSerializer.Deserialize<List<PropertyBag>>(JsonSerializer.Serialize(bags, options), options);

            Assert.That(again[0].Get<int>("a"), Is.EqualTo(1));
            Assert.That(again[1], Is.Null);
            Assert.That(again[2].Get<float>("b"), Is.EqualTo(2f));
        }
    }
}
