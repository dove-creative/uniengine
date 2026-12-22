#if UNITY_2022_3_OR_NEWER && UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.World;
using NUnit.Framework;
using Unity.Burst;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;

namespace BlackThunder.UniEngine.Benchmarks
{
    /// <summary>
    /// Compares the ways to keep a network in the editor of Unity. The results are in the output of each test.
    /// </summary>
    [Explicit, Category("GeoSystemBenchmark")]
    public class GeoSystemBenchmarks
    {
        // Internal
        private const int Rounds = 3;
        private static readonly (string Name, Func<Subject> Create)[] _subjects =
        {
            ("Objects", () => new ObjectSubject()),
            ("GeoAgencyBasic", () => new AgencySubject(new GeoAgencyBasic())),
            ("GeoAgencyUnity", () => new UnityEcsSubject()),
        };


        // Content
        [OneTimeSetUp]
        public void SetUp()
        {
            // The editor otherwise runs jobs without Burst until it has compiled them in the background.
            BurstCompiler.Options.EnableBurstCompileSynchronously = true;
            foreach (var (_, create) in _subjects) Measurement.WarmUp(create);
        }

        [TestCase(1_000), TestCase(10_000), TestCase(100_000)]
        public void Compare(int tracers)
        {
            var network = new GridNetwork(tracers);
            var results = new List<(string Subject, Measurement Result)>();
            for (int round = 0; round < Rounds; round++)
                for (int i = 0; i < _subjects.Length; i++)
                {
                    // Another subject starts each round, because the heap grows with every one.
                    var (name, create) = _subjects[(round + i) % _subjects.Length];
                    results.AddRange(Measurement.Run(create, network).Select(result => (name, result)));
                }

            Debug.Log($"[Benchmark] {tracers} Tracers, Burst {BurstCompiler.IsEnabled}, "
                + $"{JobsUtility.JobWorkerCount} job workers, "
                + $"optimized scripts {UnityEditor.Compilation.CompilationPipeline.codeOptimization}");
            foreach (var each in results.GroupBy(each => (each.Result.Operation, each.Subject), each => each.Result)
                .OrderBy(each => each.Key.Operation, StringComparer.Ordinal))
                Debug.Log($"[Benchmark] | {tracers} | {each.Key.Operation} | {each.Key.Subject} "
                    + $"| {GetMedian(each.Select(result => result.Median)):0.000} "
                    + $"| {GetMedian(each.Select(result => result.Mean)):0.000} "
                    + $"| {GetMedian(each.Select(result => result.Slowest)):0.000} |");

            var sums = results.Where(each => each.Result.Operation == Measurement.Sum)
                .Select(each => each.Result.Median).ToArray();
            Assert.That(sums, Is.All.EqualTo(sums[0]).Within(1e-4).Percent, "The subjects moved differently.");
        }

        private static double GetMedian(IEnumerable<double> values)
        {
            var sorted = values.OrderBy(value => value).ToArray();
            return sorted[sorted.Length / 2];
        }
    }
}
#endif
