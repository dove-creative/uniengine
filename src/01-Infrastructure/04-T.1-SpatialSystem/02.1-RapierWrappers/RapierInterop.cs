using System;
using System.Runtime.InteropServices;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // Shared values and protocols of the Rapier C ABI (bindings/c/include/rapier.h).
    internal static class RapierInterop
    {
        public const uint AbiVersion = 1;
        public const uint True = 1;
        public const uint False = 0;
        public const uint CollisionEvents = 1;
        public const uint EditContacts = 1 << 2;
        public const uint SharedShape = 10;
        public const uint SensorEvent = 1 << 0;
        public const uint ExcludeSensors = 1 << 3;

        public const float DefaultFriction = 0.5f;
        public const uint DynamicBody = 0;
        public const uint FixedBody = 1;
        public const uint KinematicBody = 3;

        // Colliders without a parent body count as fixed, so every body-type pair is enabled.
        public const ushort AllCollisionTypes = 1 | 12 | 2 | 52224 | 8704 | 32;

        private const uint Ok = 0;
        private const uint BufferTooSmall = 4;


        public static void Check(uint status, Func<IntPtr> lastError)
        {
            if (status != Ok) throw Failure(status, lastError);
        }

        public static SpatialEngineException Failure(uint status, Func<IntPtr> lastError) =>
            new("Rapier could not complete the operation.",
                new InvalidOperationException($"Rapier status {status}: {Marshal.PtrToStringUTF8(lastError())}"));

        public static SpatialEngineException Failure(string message) =>
            new("Rapier could not complete the operation.", new InvalidOperationException(message));

        // Rapier rejects an infinite ray length; the largest finite length keeps an unbounded ray.
        public static float Finite(float distance) => float.IsPositiveInfinity(distance) ? float.MaxValue : distance;

        // Copies a native array with the buffer protocol: a small buffer first, then the reported size.
        public static T[] Collect<T>(Func<T[], int, int> copy, Func<uint> lastStatus, Func<IntPtr> lastError)
        {
            var capacity = 16;

            while (true)
            {
                var buffer = new T[capacity];
                var count = copy(buffer, capacity);
                var status = lastStatus();

                if (status == BufferTooSmall && count > capacity)
                {
                    capacity = count;
                    continue;
                }

                Check(status, lastError);
                if (count < 0 || count > capacity) throw Failure("Rapier returned an invalid element count.");
                if (count != capacity) Array.Resize(ref buffer, count);
                return buffer;
            }
        }
    }
}
