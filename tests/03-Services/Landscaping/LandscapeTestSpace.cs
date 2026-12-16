using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Landscaping;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.Tests
{
    // A synchronous point-collider backend for the real UniEngine space and query path.
    internal class LandscapeTestSpace : IDisposable
    {
        public CollisionSpace2D Space { get; }
        public LandscapeSpatial2D Query { get; }
        public int QueryCount, Advances;
        public float LastRadius;
        public bool FailQuery;
        private readonly CollisionAgency2D _agency;
        private readonly List<PointState> _points = new();

        private class PointState
        {
            public Transform2D Pose;
            public bool Alive = true;
            public bool Enabled = true;
            public bool Trigger;
            public float Radius;
            public ColliderObject2D Component;
        }


        public LandscapeTestSpace()
        {
            _agency = new CollisionAgency2D(new CollisionAgencyBindings2D(
                () => true,
                (_, _, _, _) => throw new NotSupportedException(),
                (_, _) => throw new NotSupportedException(),
                (_, _, _) => throw new NotSupportedException(),
                (point, radius, _) =>
                {
                    QueryCount++;
                    LastRadius = radius;
                    if (FailQuery) throw new InvalidOperationException("Query failed.");
                    return _points.Where(p => p.Alive && p.Enabled
                        && Vector2.Distance(point, p.Pose.Position) <= radius + p.Radius)
                        .Select(p => (IColliderObject<Vector2>)p.Component).ToArray();
                },
                (_, _, _, _) => throw new NotSupportedException(),
                _ => () => { },
                new CollisionAgencyWorldBindings2D(
                    _ => Advances++,
                    (_, _) => throw new NotSupportedException(),
                    (_, _) => throw new NotSupportedException(),
                    (_, _, _) => throw new NotSupportedException())));
            Space = new CollisionSpace2D();
            Space.Connect(_agency);
            Query = new LandscapeSpatial2D(Space);
        }

        public ColliderHandle2D Bind(object subject, Vector2 point, IEnumerable<string> tags, float radius = 0)
        {
            var state = new PointState { Pose = new Transform2D(point, 0), Radius = radius };
            state.Component = new ColliderObject2D(_agency, new ColliderBindings2D(
                new(() => state.Pose, value => state.Pose = value),
                new(() => state.Enabled, value => state.Enabled = value),
                new(() => state.Trigger, value => state.Trigger = value),
                () => state.Alive,
                (_, _) => { },
                () => state.Alive = false));
            _points.Add(state);
            var handle = (ColliderHandle2D)Space.BindCollider(state.Component, subject);
            handle.SetTags(tags);
            return handle;
        }

        // The agency stays with its creator when the space ends.
        public void Dispose()
        {
            Space.Dispose();
            _agency.Dispose();
        }
    }
}
