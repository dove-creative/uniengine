using System.Numerics;
using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SelectionSystem.Unity
{
    public class RaySelector2DUnity : RaySelector<Vector2>, IRaySelector2D
    {
        public CollisionSpace<Vector2> Space { get; }
        public U.Camera Camera { get; }
        public Vector2 ScreenPosition
        {
            get => _screenPosition;
            set => _screenPosition = ValidatePoint(value, nameof(ScreenPosition));
        }
        protected override object QueryIdentity =>
            (base.QueryIdentity, ScreenPosition, UnityScreenProjection.Identity(Camera));
        private Vector2 _screenPosition;


        public RaySelector2DUnity(CollisionSpace<Vector2> space, U.Camera camera)
        {
            Space = space ?? throw new ArgumentNullException(nameof(space));
            if (!(space.Agency is CollisionAgency2DUnity))
                throw new ArgumentException("A Unity collision agency is required.", nameof(space));
            Camera = camera ? camera : throw new ArgumentNullException(nameof(camera));
        }

        protected override IEnumerable<SpatialRaycastHit<Vector2>> FindHits()
        {
            if (!Space.IsValid) throw new ObjectDisposedException(nameof(Space));
            if (!(UnityScreenProjection.Point(Camera, ScreenPosition) is { } point)) yield break;
            foreach (var collider in Space.OverlapPoint(point))
                if (Allows(collider)) yield return new SpatialRaycastHit<Vector2>(collider, point, Vector2.Zero, 0f);
        }
    }
}
