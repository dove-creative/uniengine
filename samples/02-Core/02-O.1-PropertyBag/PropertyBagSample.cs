using System;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniEngine.Samples
{
    public static class PropertyBagSample
    {
        // Internal
        private static readonly object _selectionKey = new();
        private static readonly object _pathKey = new();


        // Content
        public static void Run()
        {
            var unit = new Unit("Knight");
            Console.WriteLine($"{unit.Name} has payloads: {(bool)unit.Properties}");

            // Each external feature keeps its data under its own key, without adding fields to Unit.
            unit.Properties.Add(_selectionKey, true);
            unit.Properties.Add(_pathKey, new[] { "Gate", "Bridge" });
            Console.WriteLine($"Selected: {unit.Properties.Get<bool>(_selectionKey)}, payloads: {unit.Properties.Count}");

            // Add rejects an existing key; the indexer replaces the value.
            try
            {
                unit.Properties.Add(_selectionKey, false);
            }
            catch (ArgumentException)
            {
                Console.WriteLine("Adding the same key again is rejected (expected).");
            }

            unit.Properties[_selectionKey] = false;
            Console.WriteLine($"Selected after replacement: {unit.Properties.Get<bool>(_selectionKey)}");

            // GetAndRemove takes a one-time value out of the store.
            var path = unit.Properties.GetAndRemove<string[]>(_pathKey);
            var isStillStored = unit.Properties.ContainsKey(_pathKey);
            Console.WriteLine($"Path taken: {string.Join(" -> ", path)}, still stored: {isStillStored}");
            Console.WriteLine($"TryGet after removal: {unit.Properties.TryGet<string[]>(_pathKey, out _)}");
        }

        private class Unit : IPropertySubject
        {
            // Front
            public string Name { get; }

            // Property
            public PropertyBag Properties { get; } = new();


            // Content
            public Unit(string name) => Name = name;
        }
    }
}
