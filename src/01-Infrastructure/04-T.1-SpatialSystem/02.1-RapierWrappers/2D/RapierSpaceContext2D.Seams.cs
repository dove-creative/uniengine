using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.ExceptionServices;
using BlackThunder.UniEngine.Objects;
using R2 = BlackThunder.UniEngine.SpatialSystem.Rapier.Rapier2DNative;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // Takes away the contacts with the inner sides of composite shapes, in steps and in what is reported.
    internal sealed partial class RapierSpaceContext2D
    {
        // Internal
        private const float SamePoint = 1e-3f;
        private static readonly R2.PhysicsHooks Hooks = new()
        {
            ModifyContacts = ReadNormal,
            ModifyContactContext = EditContacts,
        };
        // The engine calls back on the thread of the step.
        [ThreadStatic] private static RapierSpaceContext2D _stepping;
        private Vector2 _contactNormal;
        private Exception _editFailure;


        // Content --------------------
        // Step
        private void StepPhysics()
        {
            var outer = _stepping;
            _stepping = this;
            _editFailure = null;

            try { R2.Check(R2.r2Step(_physicalWorld, in Hooks, IntPtr.Zero)); }
            finally { _stepping = outer; }

            if (_editFailure != null) ExceptionDispatchInfo.Capture(_editFailure).Throw();
        }

        // The engine passes the normal of the contacts here, right before the contacts themselves.
        private static void ReadNormal(IntPtr userData, IntPtr read, R2.ColliderHandle collider1,
            R2.ColliderHandle collider2, ref R2.ContactModification contact) =>
            _stepping._contactNormal = contact.Normal.Common;

        private static void EditContacts(IntPtr userData, IntPtr read, R2.ColliderHandle collider1,
            R2.ColliderHandle collider2, IntPtr contacts)
        {
            var context = _stepping;
            try { context.RemoveSeams(contacts, collider1, collider2); }
            catch (Exception exception) { context._editFailure ??= exception; }
        }

        private void RemoveSeams(IntPtr contacts, R2.ColliderHandle collider1, R2.ColliderHandle collider2)
        {
            if (!_physicalColliders.TryGetValue(collider1.Key, out var first)
                || !_physicalColliders.TryGetValue(collider2.Key, out var second)) return;

            // Something small and fast may only touch inner sides. It keeps those contacts, or it would fall through.
            var touches = default(bool?);
            var count = (int)R2.r2ContactModificationContext_SolverContactCount(contacts);
            for (var index = count - 1; index >= 0; index--)
            {
                var contact = R2.r2ContactModificationContext_SolverContact(contacts, (UIntPtr)index);
                R2.CheckLast();
                if (!OnSeam(first, contact.Point1.Common, _contactNormal)
                    && !OnSeam(second, contact.Point2.Common, -_contactNormal)) continue;
                if (!(touches ??= TouchOutside(first, second))) return;
                R2.Check(R2.r2ContactModificationContext_RemoveSolverContact(contacts, (UIntPtr)index));
            }
        }

        private static bool OnSeam(RapierCollider2D collider, Vector2 point, Vector2 normal) => collider.IsComposite
            && RapierSeams2D.IsCovered(collider.LocalParts, collider.ToLocal(point), collider.DirectionToLocal(normal));

        private static bool TouchOutside(RapierCollider2D first, RapierCollider2D second)
        {
            // Compared in the space of the side with more parts, so that those need no conversion.
            var isFirst = first.IsComposite
                && !(second.IsComposite && second.LocalParts.Length > first.LocalParts.Length);
            var (composite, other) = isFirst ? (first, second) : (second, first);
            var shapes = other.IsTiles ? CellsAt(other, composite) : other.Shapes(0f, 0f);
            return RapierSeams2D.TouchOutside(composite.LocalParts,
                Array.ConvertAll(shapes, shape => shape.Moved(composite.ToLocal)));
        }

        // The cells of terrain around the other collider, in world space.
        private static RapierConvex2D[] CellsAt(RapierCollider2D tile, RapierCollider2D collider)
        {
            var center = tile.ToLocal(collider.Pose.Position);
            var reach = new Vector2(collider.Reach);
            return tile.CellsWithin(center - reach, center + reach).Select(cell =>
            {
                var low = new Vector2(cell.X, cell.Y) * tile.CellSize;
                var high = low + tile.CellSize;
                return new RapierConvex2D(new[]
                {
                    tile.ToWorld(low), tile.ToWorld(new Vector2(high.X, low.Y)), tile.ToWorld(high),
                    tile.ToWorld(new Vector2(low.X, high.Y)),
                }, 0f);
            }).ToArray();
        }

        // Reports
        // Parts that meet at a contact both report it.
        private static void RemoveRepeated(List<ContactPoint<Vector2>> points)
        {
            for (var index = points.Count - 1; index > 0; index--)
            {
                var point = points[index];
                if (points.FindIndex(other => Same(other, point)) < index) points.RemoveAt(index);
            }

            static bool Same(ContactPoint<Vector2> one, ContactPoint<Vector2> other) =>
                Vector2.Distance(one.Position, other.Position) <= SamePoint
                && Vector2.Distance(one.Normal, other.Normal) <= SamePoint;
        }
    }
}
