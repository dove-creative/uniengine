using System;
using System.Numerics;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace BlackThunder.GeoSystem.World.Unity
{
    /// <summary>
    /// Moves the Tracers of an agency with Burst on all threads. The agency runs it, and no group of the world does.
    /// </summary>
    [DisableAutoCreation]
    internal partial class GeoTracerSystem : SystemBase
    {
        // Internal --------------------
        private const int BatchSize = 64;

        /// <summary>
        /// Finds the entities, and the Routes whose pieces are from an older state of the network.
        /// </summary>
        [BurstCompile]
        private struct FindJob : IJob
        {
            [ReadOnly] public NativeHashMap<ulong, Entity> Entities;
            [ReadOnly] public NativeArray<TracerMove> Moves;
            [ReadOnly] public ComponentLookup<TracerPlace> Places;
            [ReadOnly] public ComponentLookup<RoutePieceVersion> Versions;
            public int Version;
            public NativeArray<Entity> Targets;
            public NativeHashSet<ulong> OldRoutes;
            /// <summary>
            /// The first id that no Tracer has.
            /// </summary>
            public NativeReference<ulong> Missing;


            public void Execute()
            {
                for (int i = 0; i < Moves.Length; i++)
                {
                    var id = Moves[i].Tracer;
                    if (!Entities.TryGetValue(id, out var target) || !Places.TryGetComponent(target, out var place))
                    {
                        Missing.Value = id;
                        return;
                    }

                    Targets[i] = target;
                    if (place.Route != 0 && Entities.TryGetValue(place.Route, out var route)
                        && Versions.TryGetComponent(route, out var version) && version.Value != Version)
                        OldRoutes.Add(place.Route);
                }
            }
        }

        [BurstCompile]
        private struct MoveJob : IJobParallelFor
        {
            public UnityTracerNetwork Network;
            public NativeArray<TracerMove> Moves;
            [ReadOnly] public NativeArray<Entity> Targets;

            // Each Tracer is in one move only.
            [NativeDisableParallelForRestriction] public ComponentLookup<TracerPlace> Places;
            [NativeDisableParallelForRestriction] public ComponentLookup<PlanarPose> Poses;
            [NativeDisableParallelForRestriction] public BufferLookup<ReservedRoute> Reservations;
            [ReadOnly] public ComponentLookup<TracerWheel> Wheels;


            public void Execute(int index)
            {
                var move = Moves[index];
                var target = Targets[index];
                (move.HasMoved, move.Remaining) = (false, move.Distance);
                if (target != Entity.Null) Move(target, ref move);
                Moves[index] = move;
            }

            private void Move(Entity target, ref TracerMove move)
            {
                var (place, pose, turns) = (Places[target], Poses[target], Reservations[target]);
                var motion = new TracerMotion(place.Route, place.Segment, place.Location, place.LocationBasis)
                {
                    MoveFailureOption = Wheels[target].MoveFailureOption,
                };
                if (pose.HasValue) motion.SetPose(new Vector2(pose.Position.x, pose.Position.y), pose.Rotation);

                var reserved = turns.Reinterpret<int>().AsNativeArray().AsReadOnlySpan();
                move.HasMoved = motion.Move(ref Network, move.Distance, reserved, out var remaining);
                move.Remaining = remaining;
                if (motion.UsedReservations > 0) turns.RemoveRange(0, motion.UsedReservations);

                Places[target] = new TracerPlace
                {
                    Route = motion.Route,
                    Segment = motion.Segment,
                    Location = motion.Location,
                    LocationBasis = motion.LocationBasis,
                };
                Poses[target] = new PlanarPose
                {
                    HasValue = motion.HasPose,
                    Position = new float2(motion.Position.X, motion.Position.Y),
                    Rotation = motion.Rotation,
                };
            }
        }


        // Content
        protected override void OnUpdate() { }

        /// <summary>
        /// Moves the Tracers, or tells which one of them does not exist.
        /// </summary>
        /// <param name="refresh">Works the pieces of a Route out again.</param>
        /// <param name="isBlocked">Tells which Tracers have to stay, or null when all can move.</param>
        public bool TryMove(
            Span<TracerMove> moves,
            NativeHashMap<ulong, Entity> entities,
            int version,
            Action<ulong> refresh,
            Func<ulong, bool> isBlocked,
            out ulong missing)
        {
            using var work = new NativeArray<TracerMove>(moves.Length, Allocator.TempJob);
            using var targets = new NativeArray<Entity>(moves.Length, Allocator.TempJob);
            using var oldRoutes = new NativeHashSet<ulong>(0, Allocator.TempJob);
            using var missingId = new NativeReference<ulong>(Allocator.TempJob);
            moves.CopyTo(work.AsSpan());

            EntityManager.CompleteAllTrackedJobs();
            new FindJob
            {
                Entities = entities,
                Moves = work,
                Places = GetComponentLookup<TracerPlace>(true),
                Versions = GetComponentLookup<RoutePieceVersion>(true),
                Version = version,
                Targets = targets,
                OldRoutes = oldRoutes,
                Missing = missingId,
            }.Run();
            missing = missingId.Value;
            if (missing != 0) return false;

            foreach (var route in oldRoutes) refresh(route);
            if (isBlocked != null)
            {
                var stopped = targets;
                for (int i = 0; i < moves.Length; i++)
                    if (isBlocked(moves[i].Tracer)) stopped[i] = Entity.Null;
            }

            new MoveJob
            {
                Network = new UnityTracerNetwork(this, entities),
                Moves = work,
                Targets = targets,
                Places = GetComponentLookup<TracerPlace>(),
                Poses = GetComponentLookup<PlanarPose>(),
                Reservations = GetBufferLookup<ReservedRoute>(),
                Wheels = GetComponentLookup<TracerWheel>(true),
            }.Schedule(moves.Length, BatchSize).Complete();
            work.AsReadOnlySpan().CopyTo(moves);
            return true;
        }
    }
}
