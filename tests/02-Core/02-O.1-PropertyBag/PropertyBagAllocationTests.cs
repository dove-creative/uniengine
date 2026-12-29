using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using BlackThunder.UniEngine.Core;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [NonParallelizable]
    public class PropertyBagAllocationTests
    {
        // Content
        [Test]
        public void RepeatedSetsAndTypedReadsAllocateNoManagedMemory()
        {
            var warm = new PropertyBag();
            for (int i = 0; i < 2000; i++) Use(warm, i);

            // The value that came in by 'Add' becomes one that can be replaced with the first 'Set'.
            var property = new PropertyBag("int", 0);
            Use(property, 0);

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 1; i <= 10000; i++) Use(property, i);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(allocated, Is.Zero);
            Assert.That(property.Get<int>("int"), Is.EqualTo(10000));
            Assert.That(property.Get<Vector3>("vector"), Is.EqualTo(new Vector3(10000)));
        }

        // The other way in is the reason for 'Set'.
        [Test]
        public void TheIndexerAllocatesForEachValue()
        {
            var property = new PropertyBag();
            for (int i = 0; i < 2000; i++) property["int"] = i;

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) property["int"] = i;

            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.GreaterThan(0));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Use(PropertyBag property, int value)
        {
            property.Set("int", value);
            property.Set("float", (float)value);
            property.Set("bool", value % 2 == 0);
            property.Set("enum", (DayOfWeek)(value % 7));
            property.Set("vector", new Vector3(value));
            property.Set("text", "same");

            if (property.Get<int>("int") != value
                || property.Get<float>("float") != value
                || property.Get<bool>("bool") != (value % 2 == 0)
                || property.Get<DayOfWeek>("enum") != (DayOfWeek)(value % 7)
                || !property.TryGet("vector", out Vector3 vector)
                || vector.X != value
                || property.Get<string>("text") != "same")
            {
                throw new InvalidOperationException("A value was not kept.");
            }
        }
    }
}
