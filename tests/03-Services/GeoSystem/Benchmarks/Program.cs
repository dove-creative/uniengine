#if !UNITY_2022_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.UniEngine.Benchmarks
{
    // Compares the ways to keep a network. Every measurement has a process of its own, so that neither compiled code
    // nor garbage of one subject is there for the next one.
    // Usage: GeoSystemBenchmarks [runs]
    public static class Program
    {
        // Internal
        private const string Child = "measure";
        // Two logical cores of the same kind, because a hybrid CPU otherwise moves the process between kinds.
        private const int Affinity = 0x3;
        private static readonly int[] _tracerCounts = { 1_000, 10_000, 100_000 };
        private static readonly Dictionary<string, Func<Subject>> _subjects = new()
        {
            ["Objects"] = () => new ObjectSubject(),
            ["GeoAgencyBasic"] = () => new AgencySubject(new GeoAgencyBasic()),
        };


        // Content --------------------
        // Entry
        public static int Main(string[] args)
        {
            if (args.Length == 3 && args[0] == Child)
            {
                Measure(_subjects[args[1]], int.Parse(args[2]));
                return 0;
            }

            var runs = args.Length > 0 ? int.Parse(args[0]) : 3;
            Console.WriteLine("| Tracers | Operation | Subject | Median | Mean | Slowest | Allocated |");
            Console.WriteLine("| ---: | --- | --- | ---: | ---: | ---: | ---: |");
            foreach (var count in _tracerCounts) Compare(count, runs);
            return 0;
        }

        private static void Measure(Func<Subject> create, int tracers)
        {
            using var process = Process.GetCurrentProcess();
            if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux()) process.ProcessorAffinity = (IntPtr)Affinity;
            process.PriorityClass = ProcessPriorityClass.High;

            Measurement.WarmUp(create);
            foreach (var result in Measurement.Run(create, new GridNetwork(tracers))) Console.WriteLine(result);
        }

        // Comparison
        // The subjects take turns, so that a slow period of the computer affects all of them.
        private static void Compare(int tracers, int runs)
        {
            var results = Enumerable.Range(0, runs)
                .SelectMany(_ => _subjects.Keys.SelectMany(subject =>
                    Start(subject, tracers).Select(result => (Subject: subject, Result: result))))
                .GroupBy(each => (each.Result.Operation, each.Subject), each => each.Result)
                .ToArray();

            var sums = results.Where(each => each.Key.Operation == Measurement.Sum)
                .SelectMany(each => each).Select(each => each.Median).ToArray();
            if (sums.Max() - sums.Min() > Math.Abs(sums[0]) * 1e-6)
                throw new InvalidOperationException($"The subjects moved differently: {string.Join(", ", sums)}");

            foreach (var each in results.Where(each => each.Key.Operation != Measurement.Sum)
                .OrderBy(each => each.Key.Operation, StringComparer.Ordinal))
                Console.WriteLine($"| {tracers} | {each.Key.Operation} | {each.Key.Subject} "
                    + $"| {GetMedian(each.Select(result => result.Median)):0.000} "
                    + $"| {GetMedian(each.Select(result => result.Mean)):0.000} "
                    + $"| {GetMedian(each.Select(result => result.Slowest)):0.000} "
                    + $"| {GetMedian(each.Select(result => result.AllocatedKB)):0.0} KB |");
        }

        private static Measurement[] Start(string subject, int tracers)
        {
            var info = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true };
            foreach (var argument in new[] { Child, subject, tracers.ToString() }) info.ArgumentList.Add(argument);
            using var process = Process.Start(info)!;
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidOperationException($"{subject} failed with {tracers} Tracers.");
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(Measurement.Parse).ToArray();
        }

        private static double GetMedian(IEnumerable<double> values)
        {
            var sorted = values.OrderBy(value => value).ToArray();
            return sorted[sorted.Length / 2];
        }
    }
}
#endif
