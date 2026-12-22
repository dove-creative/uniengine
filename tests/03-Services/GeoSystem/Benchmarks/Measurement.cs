using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace BlackThunder.UniEngine.Benchmarks
{
    /// <summary>
    /// What one operation of a subject took.
    /// </summary>
    internal readonly struct Measurement
    {
        // Front
        public const string Build = "Build", Memory = "Memory", Move = "Move", Read = "Read", Sum = "Sum";
        public string Operation { get; }
        /// <summary>
        /// Milliseconds, except for the memory in MB and for the sum of the positions.
        /// </summary>
        public double Median { get; }
        public double Mean { get; }
        public double Slowest { get; }
        public double AllocatedKB { get; }

        // Internal
        private const int WarmupTracers = 500;
        private const double WarmupMilliseconds = 1_500;
        private const int MoveCount = 100;
        private const int OtherCount = 20;


        // Content --------------------
        // Construction
        public Measurement(string operation, double median, double mean, double slowest, double allocatedKB) =>
            (Operation, Median, Mean, Slowest, AllocatedKB) = (operation, median, mean, slowest, allocatedKB);

        private Measurement(string operation, double value) : this(operation, value, value, value, 0d) { }

        // Text
        public override string ToString() => string.Join(",", new[] { Median, Mean, Slowest, AllocatedKB }
            .Select(value => value.ToString("R", CultureInfo.InvariantCulture)).Prepend(Operation));

        public static Measurement Parse(string line)
        {
            var parts = line.Split(',');
            var values = parts.Skip(1).Select(part => double.Parse(part, CultureInfo.InvariantCulture)).ToArray();
            return new Measurement(parts[0], values[0], values[1], values[2], values[3]);
        }

        // Running
        /// <summary>
        /// Moves the Tracers of a small network until the compilers are done with the code.
        /// </summary>
        public static void WarmUp(Func<Subject> create)
        {
            using (var subject = create())
            {
                subject.Build(new GridNetwork(WarmupTracers));
                var start = Stopwatch.GetTimestamp();
                while (GetMilliseconds(start) < WarmupMilliseconds)
                {
                    subject.Move();
                    subject.Read();
                    foreach (var (_, run) in subject.Others) run();
                }
            }
            // Tiered compilation replaces the code in the background.
            Thread.Sleep(300);
        }

        public static List<Measurement> Run(Func<Subject> create, GridNetwork network)
        {
            var results = new List<Measurement>();
            var before = GC.GetTotalMemory(true);
            using var subject = create();
            var start = Stopwatch.GetTimestamp();
            subject.Build(network);
            results.Add(new Measurement(Build, GetMilliseconds(start)));

            // The first move also reads the network, which stays in memory as long as the network does not change.
            subject.Move();
            results.Add(new Measurement(Memory, (GC.GetTotalMemory(true) - before + subject.NativeMemory) / 1048576d));

            var sum = 0d;
            results.Add(Repeat(Move, MoveCount, subject.Move));
            results.Add(Repeat(Read, OtherCount, () => sum = subject.Read()));
            foreach (var (name, run) in subject.Others) results.Add(Repeat(name, OtherCount, run));
            results.Add(new Measurement(Sum, sum));
            return results;
        }

        private static Measurement Repeat(string operation, int count, Action run)
        {
            GC.Collect();
            var times = new double[count];
            var allocated = GetAllocated();
            for (int i = 0; i < count; i++)
            {
                var start = Stopwatch.GetTimestamp();
                run();
                times[i] = GetMilliseconds(start);
            }
            allocated = GetAllocated() - allocated;

            Array.Sort(times);
            return new Measurement(operation, times[count / 2], times.Average(), times[^1], allocated / 1024d / count);
        }

        private static double GetMilliseconds(long start) =>
            (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;

        private static long GetAllocated() =>
#if UNITY_2022_3_OR_NEWER
            0L;
#else
            GC.GetAllocatedBytesForCurrentThread();
#endif
    }
}
