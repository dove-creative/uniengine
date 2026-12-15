using System.Numerics;
using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SelectionSystem.Unity
{
    public class RaySelector3DUnity : RaySelector<Vector3>, IRaySelector3D, IScreenInput
    {
        public CollisionSpace<Vector3> Space { get; }
        public U.Camera Camera { get; }
        public Vector2 ScreenPosition
        {
            get => _screenPosition;
            set => _screenPosition = ValidatePoint(value, nameof(ScreenPosition));
        }
        protected override object QueryIdentity =>
            (base.QueryIdentity, ScreenPosition, UnityScreenProjection.Identity(Camera));
        private Vector2 _screenPosition;


        public RaySelector3DUnity(CollisionSpace<Vector3> space, U.Camera camera)
        {
            Space = space ?? throw new ArgumentNullException(nameof(space));
            if (!(space.Agency is CollisionAgency3DUnity))
                throw new ArgumentException("A Unity collision agency is required.", nameof(space));
            Camera = camera ? camera : throw new ArgumentNullException(nameof(camera));
        }

        protected override IEnumerable<SpatialRaycastHit<Vector3>> FindHits()
        {
            if (!Space.IsValid) throw new ObjectDisposedException(nameof(Space));
            var projection = UnityScreenProjection.Project(Camera, ScreenPosition);
            if (!projection.HasValue) yield break;
            foreach (var hit in Space.RaycastScreen(projection.Value))
                if (Allows(hit.Collider)) yield return hit;
        }
    }
}
