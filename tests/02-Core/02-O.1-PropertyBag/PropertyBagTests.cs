using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Core;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    public class PropertyBagTests
    {
        // Internal
        private class Payload : IDisposable
        {
            public bool IsDisposed { get; private set; }

            public void Dispose() => IsDisposed = true;
        }

        private class Subject : IPropertySubject
        {
            public PropertyBag Properties { get; } = new();
        }


        // Content --------------------
        // Construction and registration
        [Test]
        public void EmptyAndNullStoresHaveNoValue()
        {
            var property = new PropertyBag();
            Assert.That(property.Count, Is.Zero);
            Assert.That(property.HasValue, Is.False);
            Assert.That((bool)property, Is.False);
            Assert.That((bool)(PropertyBag)null, Is.False);
            Assert.That(property, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ConstructorStoresTheInitialValue(bool nullValue)
        {
            var value = nullValue ? null : new object();
            var property = new PropertyBag("payload", value);
            Assert.That(property.Count, Is.EqualTo(1));
            Assert.That(property.HasValue, Is.True);
            Assert.That((bool)property, Is.True);
            Assert.That(property["payload"], Is.SameAs(value));
        }

        [Test]
        public void AddReturnsThePayloadAndSupportsSelfKeys()
        {
            var property = new PropertyBag();
            var payload = new Payload();
            Assert.That(property.Add("payload", payload), Is.SameAs(payload));
            Assert.That(property.Add(payload), Is.SameAs(payload));
            Assert.That(property.Get<Payload>(payload), Is.SameAs(payload));
            Assert.That(property.Count, Is.EqualTo(2));
        }

        [TestCase("Direct")]
        [TestCase("Dictionary")]
        [TestCase("Collection")]
        public void DuplicateAddsPreserveTheOriginalValue(string route)
        {
            var original = new object();
            var property = new PropertyBag("key", original);
            TestDelegate add = route switch
            {
                "Dictionary" => () => ((IDictionary<object, object>)property).Add("key", 2),
                "Collection" => () => ((ICollection<KeyValuePair<object, object>>)property)
                    .Add(new KeyValuePair<object, object>("key", 2)),
                _ => () => property.Add("key", 2)
            };

            Assert.Throws<ArgumentException>(add);
            Assert.That(property.Get("key"), Is.SameAs(original));
            Assert.That(property.Count, Is.EqualTo(1));
        }

        [Test]
        public void KeysUseValueEqualityAndKeepDifferentTypesDistinct()
        {
            var property = new PropertyBag(new string('k', 3), 7);
            var equalKey = new string('k', 3);
            Assert.That(property.Get<int>(equalKey), Is.EqualTo(7));
            Assert.Throws<ArgumentException>(() => property.Add(equalKey, 8));
            property.Add(1, "number");
            property.Add("1", "text");
            Assert.That(property.Get<string>(1), Is.EqualTo("number"));
            Assert.That(property.Get<string>("1"), Is.EqualTo("text"));
            Assert.That(property.Remove(equalKey), Is.True);
            Assert.That(property.ContainsKey("kkk"), Is.False);
        }

        [Test]
        public void IndexerInsertsAndReplacesWithoutIncreasingTheCount()
        {
            IDictionary<object, object> property = new PropertyBag();
            property["key"] = 1;
            property["key"] = "replacement";
            Assert.That(property["key"], Is.EqualTo("replacement"));
            property["key"] = null;
            Assert.That(property["key"], Is.Null);
            Assert.That(property.Count, Is.EqualTo(1));
        }

        [Test]
        public void SetInsertsAndReplacesValuesOfAnyType()
        {
            var property = new PropertyBag();
            property.Set("key", 1);
            Assert.That(property.Get<int>("key"), Is.EqualTo(1));
            property.Set("key", 2);
            Assert.That(property.Get<int>("key"), Is.EqualTo(2));

            property.Set("key", 2.5f);
            Assert.That(property.Get<float>("key"), Is.EqualTo(2.5f));
            Assert.Throws<InvalidCastException>(() => property.Get<int>("key"));

            var payload = new Payload();
            property.Set("key", payload);
            Assert.That(property.Get<Payload>("key"), Is.SameAs(payload));
            property.Set<Payload>("key", null);
            Assert.That(property.Get<Payload>("key"), Is.Null);
            Assert.That(property.Count, Is.EqualTo(1));
        }

        // However a value comes in, it is the same value to everybody who reads it.
        [TestCase("Constructor")]
        [TestCase("Add")]
        [TestCase("Indexer")]
        [TestCase("Set")]
        [TestCase("SetAgain")]
        [TestCase("SetAfterIndexer")]
        [TestCase("IndexerAfterSet")]
        public void ValueTypesReadTheSameHoweverTheyCameIn(string route)
        {
            var property = route == "Constructor" ? new PropertyBag("key", 7) : new PropertyBag();
            if (route == "Add") Assert.That(property.Add("key", 7), Is.EqualTo(7));
            if (route == "SetAgain") property.Set("key", 6);
            if (route == "SetAfterIndexer") property["key"] = 6;
            if (route == "IndexerAfterSet") property.Set("key", 6);
            if (route.StartsWith("Set", StringComparison.Ordinal)) property.Set("key", 7);
            if (route.StartsWith("Indexer", StringComparison.Ordinal)) property["key"] = 7;

            Assert.That(property.Get<int>("key"), Is.EqualTo(7));
            Assert.That(property.Get<int?>("key"), Is.EqualTo(7));
            Assert.That(property.Get<object>("key"), Is.EqualTo(7));
            Assert.That(property.Get<IComparable>("key"), Is.EqualTo(7));
            Assert.That(property.Get("key"), Is.EqualTo(7));
            Assert.That(property["key"], Is.EqualTo(7));
            Assert.Throws<InvalidCastException>(() => property.Get<long>("key"));
            Assert.Throws<InvalidCastException>(() => property.Get<string>("key"));
            Assert.That(property.ToString(), Does.Contain("key: 7"));

            var pair = new KeyValuePair<object, object>("key", 7);
            ICollection<KeyValuePair<object, object>> collection = property;
            Assert.That(collection.Single(), Is.EqualTo(pair));
            Assert.That(collection.Contains(pair), Is.True);
            Assert.That(((IDictionary<object, object>)property).Values, Is.EqualTo(new object[] { 7 }));
            Assert.That(collection.Remove(pair), Is.True);
            Assert.That(property.Count, Is.Zero);
        }

        [Test]
        public void SetKeepsNullableValues()
        {
            var property = new PropertyBag();
            property.Set<int?>("key", null);
            Assert.That(property.Get<int?>("key"), Is.Null);
            Assert.That(property.Get("key"), Is.Null);
            Assert.That(property.Get<string>("key"), Is.Null);
            Assert.Throws<InvalidCastException>(() => property.Get<int>("key"));

            property.Set<int?>("key", 3);
            Assert.That(property.Get<int?>("key"), Is.EqualTo(3));
            Assert.That(property.Get<int>("key"), Is.EqualTo(3));
        }

        // A struct can be worked on through an interface, for which it has to stay the same object.
        [TestCase("Add")]
        [TestCase("Indexer")]
        public void AddedStructsStayTheSameObject(string route)
        {
            var property = new PropertyBag();
            if (route == "Add") property.Add("steps", new List<int> { 1, 2, 3 }.GetEnumerator());
            else property["steps"] = new List<int> { 1, 2, 3 }.GetEnumerator();

            var count = 0;
            while (count < 10 && property.Get<IEnumerator<int>>("steps").MoveNext()) count++;
            Assert.That(count, Is.EqualTo(3));
            Assert.That(property.Get("steps"), Is.SameAs(property.Get("steps")));
        }

        [Test]
        public void SetLeavesValuesAloneThatWereReadOrGivenBefore()
        {
            object shared = 1;
            var property = new PropertyBag();
            property["first"] = shared;
            property["second"] = shared;
            property.Set("first", 2);
            Assert.That(property.Get<int>("second"), Is.EqualTo(1));
            Assert.That(shared, Is.EqualTo(1));

            var read = property.Get("first");
            property.Set("first", 3);
            Assert.That(read, Is.EqualTo(2));
        }

        // Retrieval and failures
        [Test]
        public void TypedReadsAcceptAssignableTypesAndNullableValues()
        {
            var payload = new Payload();
            var property = new PropertyBag("payload", payload);
            property.Add("number", 42);
            Assert.That(property.Get<Payload>("payload"), Is.SameAs(payload));
            Assert.That(property.Get<IDisposable>("payload"), Is.SameAs(payload));
            Assert.That(property.Get<object>("payload"), Is.SameAs(payload));
            Assert.That(property.TryGet("payload", out IDisposable value), Is.True);
            Assert.That(value, Is.SameAs(payload));
            Assert.That(property.Get<int?>("number"), Is.EqualTo(42));
        }

        [Test]
        public void MissingReadsReportAbsenceWithoutChangingOtherEntries()
        {
            var property = new PropertyBag("kept", 7);
            Assert.That(property.TryGet("missing", out int number), Is.False);
            Assert.That(number, Is.Zero);
            Assert.That(property.TryGet("missing", out string text), Is.False);
            Assert.That(text, Is.Null);
            Assert.That(property.TryGet("missing", out object value), Is.False);
            Assert.That(value, Is.Null);
            Assert.That(((IDictionary<object, object>)property).TryGetValue("missing", out value), Is.False);
            Assert.That(value, Is.Null);
            Assert.Throws<KeyNotFoundException>(() => property.Get<int>("missing"));
            Assert.Throws<KeyNotFoundException>(() => property.Get("missing"));
            Assert.Throws<KeyNotFoundException>(() => _ = property["missing"]);
            Assert.That(property.Get<int>("kept"), Is.EqualTo(7));
            Assert.That(property.Count, Is.EqualTo(1));
        }

        [Test]
        public void NullValuesArePresentForReferenceAndNullableTypes()
        {
            var property = new PropertyBag("key", null);
            Assert.That(property.ContainsKey("key"), Is.True);
            Assert.That(property.Get<string>("key"), Is.Null);
            Assert.That(property.Get<int?>("key"), Is.Null);
            Assert.That(property.TryGet("key", out string text), Is.True);
            Assert.That(text, Is.Null);
            Assert.That(property.TryGet("key", out int? number), Is.True);
            Assert.That(number, Is.Null);
            Assert.That(property.TryGet("key", out object value), Is.True);
            Assert.That(value, Is.Null);
            Assert.That(((IDictionary<object, object>)property).TryGetValue("key", out value), Is.True);
            Assert.That(value, Is.Null);
        }

        [TestCase(null)]
        [TestCase("42")]
        [TestCase(42L)]
        public void TypeMismatchThrowsAndPreservesTheEntry(object value)
        {
            var property = new PropertyBag("key", value);
            Assert.Throws<InvalidCastException>(() => property.TryGet<int>("key", out _));
            Assert.Throws<InvalidCastException>(() => property.Get<int>("key"));
            Assert.Throws<InvalidCastException>(() => property.GetAndRemove<int>("key"));
            Assert.That(property.ContainsKey("key"), Is.True);
            Assert.That(property.Get("key"), Is.SameAs(value));
            Assert.That(property.Count, Is.EqualTo(1));
        }

        [TestCase("Constructor")]
        [TestCase("Add")]
        [TestCase("SelfKey")]
        [TestCase("IndexerGet")]
        [TestCase("IndexerSet")]
        [TestCase("Set")]
        [TestCase("Get")]
        [TestCase("TypedGet")]
        [TestCase("TryGet")]
        [TestCase("TypedTryGet")]
        [TestCase("ContainsKey")]
        [TestCase("Remove")]
        [TestCase("GetAndRemove")]
        [TestCase("TypedGetAndRemove")]
        public void NullKeysAreRejectedWithoutChangingTheStore(string operation)
        {
            var property = new PropertyBag("kept", 7);
            TestDelegate action = operation switch
            {
                "Constructor" => () => _ = new PropertyBag(null, 1),
                "Add" => () => property.Add(null, 1),
                "SelfKey" => () => property.Add<object>(null),
                "IndexerGet" => () => _ = property[null],
                "IndexerSet" => () => property[null] = 1,
                "Set" => () => property.Set(null, 1),
                "Get" => () => property.Get(null),
                "TypedGet" => () => property.Get<int>(null),
                "TryGet" => () => property.TryGet(null, out object _),
                "TypedTryGet" => () => property.TryGet<int>(null, out _),
                "ContainsKey" => () => property.ContainsKey(null),
                "Remove" => () => property.Remove(null),
                "GetAndRemove" => () => property.GetAndRemove(null),
                _ => () => property.GetAndRemove<int>(null)
            };

            Assert.Throws<ArgumentNullException>(action);
            Assert.That(property.Get<int>("kept"), Is.EqualTo(7));
            Assert.That(property.Count, Is.EqualTo(1));
        }

        // Removal and ownership
        [TestCase(false)]
        [TestCase(true)]
        public void GetAndRemoveConsumesOnlyTheRequestedEntry(bool typed)
        {
            var payload = new Payload();
            var property = new PropertyBag("payload", payload);
            property.Add("kept", 7);
            var result = typed ? property.GetAndRemove<Payload>("payload") : property.GetAndRemove("payload");
            Assert.That(result, Is.SameAs(payload));
            Assert.That(property.ContainsKey("payload"), Is.False);
            Assert.That(property.Get<int>("kept"), Is.EqualTo(7));
            Assert.That(property.Count, Is.EqualTo(1));
            Assert.That(payload.IsDisposed, Is.False);
            Assert.Throws<KeyNotFoundException>(() => property.GetAndRemove<Payload>("payload"));
            Assert.Throws<KeyNotFoundException>(() => property.GetAndRemove("payload"));
            Assert.That(property.Count, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void GetAndRemoveConsumesNullValues(bool typed)
        {
            var property = new PropertyBag("key", null);
            var result = typed ? property.GetAndRemove<int?>("key") : property.GetAndRemove("key");
            Assert.That(result, Is.Null);
            Assert.That(property.Count, Is.Zero);
            Assert.That(property.HasValue, Is.False);
            Assert.That((bool)property, Is.False);
        }

        [TestCase("Remove")]
        [TestCase("Clear")]
        [TestCase("Replace")]
        public void ReleasingReferencesDoesNotDisposePayloads(string operation)
        {
            var payload = new Payload();
            var property = new PropertyBag("key", payload);

            if (operation == "Remove")
            {
                Assert.That(property.Remove("key"), Is.True);
                Assert.That(property.Remove("key"), Is.False);
            }
            else if (operation == "Clear")
            {
                property.Add("other", payload);
                property.Clear();
                property.Clear();
            }
            else
            {
                property["key"] = 2;
                Assert.That(property.Get<int>("key"), Is.EqualTo(2));
                property.Clear();
            }

            Assert.That(property.Count, Is.Zero);
            Assert.That((bool)property, Is.False);
            Assert.That(payload.IsDisposed, Is.False);
            property.Add("key", payload);
            Assert.That(property.Get<Payload>("key"), Is.SameAs(payload));
        }

        // Standard collection contracts
        [Test]
        public void DictionaryAndCollectionViewsShareTheSameStore()
        {
            var property = new PropertyBag();
            IDictionary<object, object> dictionary = property;
            ICollection<KeyValuePair<object, object>> collection = property;
            var keys = dictionary.Keys;
            var values = dictionary.Values;
            Assert.That(collection.IsReadOnly, Is.False);
            dictionary.Add("first", 1);
            collection.Add(new KeyValuePair<object, object>("second", null));
            Assert.That(keys, Is.EquivalentTo(new object[] { "first", "second" }));
            Assert.That(values, Is.EquivalentTo(new object[] { 1, null }));
            Assert.That(dictionary.TryGetValue("first", out var value), Is.True);
            Assert.That(value, Is.EqualTo(1));
            Assert.That(dictionary.Remove("first"), Is.True);
            Assert.That(dictionary.Remove("first"), Is.False);
            Assert.That(keys, Is.EquivalentTo(new object[] { "second" }));
            Assert.That(values, Is.EquivalentTo(new object[] { null }));
        }

        [Test]
        public void TheViewOfValuesIsReadOnlyAndComplete()
        {
            var property = new PropertyBag();
            property.Set("first", 1);
            property.Set("second", "two");
            var values = ((IDictionary<object, object>)property).Values;

            Assert.That(values.Count, Is.EqualTo(2));
            Assert.That(values.IsReadOnly, Is.True);
            Assert.That(values.Contains(1), Is.True);
            Assert.That(values.Contains(2), Is.False);

            var copy = new object[3];
            values.CopyTo(copy, 1);
            Assert.That(copy, Is.EquivalentTo(new object[] { null, 1, "two" }));
            Assert.That(values.ToArray(), Is.EquivalentTo(new object[] { 1, "two" }));

            Assert.Throws<NotSupportedException>(() => values.Add(3));
            Assert.Throws<NotSupportedException>(() => values.Remove(1));
            Assert.Throws<NotSupportedException>(() => values.Clear());
            Assert.That(property.Count, Is.EqualTo(2));
        }

        [TestCase(null)]
        [TestCase(7)]
        public void PairContainsAndRemoveRequireBothKeyAndValue(object value)
        {
            var property = new PropertyBag("key", value);
            ICollection<KeyValuePair<object, object>> collection = property;
            var matching = new KeyValuePair<object, object>("key", value);
            var wrongValue = new KeyValuePair<object, object>("key", "wrong");
            var missing = new KeyValuePair<object, object>("missing", value);
            Assert.That(collection.Contains(matching), Is.True);
            Assert.That(collection.Contains(wrongValue), Is.False);
            Assert.That(collection.Contains(missing), Is.False);
            Assert.That(collection.Remove(wrongValue), Is.False);
            Assert.That(collection.Remove(missing), Is.False);
            Assert.That(property.Get("key"), Is.SameAs(value));
            Assert.That(collection.Remove(matching), Is.True);
            Assert.That(collection.Contains(matching), Is.False);
            Assert.That(collection.Remove(matching), Is.False);
            Assert.That(property, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EnumerationAndCopyExposeEachPairWithoutRequiringOrder(bool empty)
        {
            var property = new PropertyBag();

            if (!empty)
            {
                property.Add("first", 1);
                property.Add("second", (object)null);
            }

            var expected = empty ? Array.Empty<KeyValuePair<object, object>>() : new[]
            {
                new KeyValuePair<object, object>("first", 1),
                new KeyValuePair<object, object>("second", null)
            };

            Assert.That(((IEnumerable<KeyValuePair<object, object>>)property).ToArray(), Is.EquivalentTo(expected));
            Assert.That(((IEnumerable)property).Cast<KeyValuePair<object, object>>(), Is.EquivalentTo(expected));

            var sentinel = new KeyValuePair<object, object>("untouched", new object());
            var copy = Enumerable.Repeat(sentinel, property.Count + 2).ToArray();
            ((ICollection<KeyValuePair<object, object>>)property).CopyTo(copy, 1);
            Assert.That(copy[0], Is.EqualTo(sentinel));
            Assert.That(copy[copy.Length - 1], Is.EqualTo(sentinel));
            Assert.That(copy.Skip(1).Take(property.Count), Is.EquivalentTo(expected));

            var exact = new KeyValuePair<object, object>[property.Count];
            ((ICollection<KeyValuePair<object, object>>)property).CopyTo(exact, 0);
            Assert.That(exact, Is.EquivalentTo(expected));
        }

        [Test]
        public void InvalidCopyArgumentsDoNotModifyTheTargetOrStore()
        {
            var property = new PropertyBag("key", 1);
            ICollection<KeyValuePair<object, object>> collection = property;
            var sentinel = new KeyValuePair<object, object>("untouched", 2);
            var target = new[] { sentinel };
            Assert.Throws<ArgumentNullException>(() => collection.CopyTo(null, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => collection.CopyTo(target, -1));
            Assert.Throws<ArgumentException>(() => collection.CopyTo(target, 1));
            Assert.Throws<ArgumentException>(() => collection.CopyTo(target, 2));
            Assert.Throws<ArgumentException>(() => collection.CopyTo(target, int.MaxValue));
            Assert.That(target, Is.EqualTo(new[] { sentinel }));
            Assert.That(property.Get<int>("key"), Is.EqualTo(1));
            Assert.That(property.Count, Is.EqualTo(1));

            collection.Clear();
            Assert.DoesNotThrow(() => collection.CopyTo(target, target.Length));
            Assert.Throws<ArgumentException>(() => collection.CopyTo(target, target.Length + 1));
        }

        [Test]
        public void DisplayDescribesEmptyAndNullContainingStores()
        {
            var property = new PropertyBag();
            Assert.That(property.ToString(), Is.EqualTo("Empty PropertyBag"));
            property.Add("payload", (object)null);
            var text = property.ToString();
            Assert.That(text, Does.Contain("PropertyBag [1]"));
            Assert.That(text, Does.Contain("payload: null"));
        }

        // Consumer scenario
        [Test]
        public void SubjectPayloadsRemainIndependentAcrossFailedAndSuccessfulConsumption()
        {
            IPropertySubject subject = new Subject();
            var ownerKey = new object();
            var otherKey = new object();
            var payload = new Payload();
            subject.Properties.Add(ownerKey, payload);
            subject.Properties.Add(otherKey, "other feature");
            Assert.Throws<InvalidCastException>(() => subject.Properties.GetAndRemove<int>(ownerKey));
            Assert.That(subject.Properties.Get<Payload>(ownerKey), Is.SameAs(payload));
            Assert.That(subject.Properties.GetAndRemove<Payload>(ownerKey), Is.SameAs(payload));
            Assert.That(subject.Properties.ContainsKey(ownerKey), Is.False);
            Assert.That(subject.Properties.Get<string>(otherKey), Is.EqualTo("other feature"));
            subject.Properties.Clear();
            Assert.That(subject.Properties.HasValue, Is.False);
            Assert.That(payload.IsDisposed, Is.False);
            payload.Dispose();
            Assert.That(payload.IsDisposed, Is.True);
        }
    }
}
