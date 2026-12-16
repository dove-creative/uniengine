using System.Numerics;
using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SelectionSystem.Unity
{
    // Finds every collider whose bounds overlap the rectangle between two opposite corners on the screen.
    public class RectangularSelector3DUnity : Selector
    {
        public CollisionSpace<Vector3> Space { get; }
        public U.Camera Camera { get; }
        public Vector2 Start
        {
            get => _start;
            set => _start = ValidatePoint(value, nameof(Start));
        }
        public Vector2 End
        {
            get => _end;
            set => _end = ValidatePoint(value, nameof(End));
        }
        private Vector2 _start;
        private Vector2 _end;


        public RectangularSelector3DUnity(CollisionSpace<Vector3> space, U.Camera camera)
        {
            Space = space ?? throw new ArgumentNullException(nameof(space));
            if (!(space.Agency is CollisionAgency3DUnity))
                throw new ArgumentException("A Unity collision agency is required.", nameof(space));
            Camera = camera ? camera : throw new ArgumentNullException(nameof(camera));
        }

        public override IReadOnlyList<ColliderHandle> Select() => Distinct(FindCandidates());

        private IEnumerable<ColliderHandle> FindCandidates()
        {
            if (!Space.IsValid) throw new ObjectDisposedException(nameof(Space));
            UnityScreenProjection.RequireCamera(Camera);
            var agency = Space.Agency;
            if (agency == null) yield break;
            foreach (var colliderObject in agency.ColliderObjects)
            {
                if (!(colliderObject is ColliderObject3DUnity unity) || !unity.IsValid) continue;
                var handle = Space.FindCollider(unity);
                if (!Allows(handle)) continue;
                var source = unity.Source;
                if (!source.enabled || !source.gameObject.activeInHierarchy) continue;
                if (UnitySelectionProjection.Overlaps(Camera, Start, End, source.bounds))
                    yield return handle;
            }
        }
    }
}
