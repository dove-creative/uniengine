using System;
using System.Collections.Generic;

namespace BlackThunder.GeoSystem.Navigation
{
    internal static class GeoLock
    {
        public static bool IsLocked(object target) => target is IGeoLockable { IsLocked: true };

        public static void ThrowIfLocked(object target)
        {
            if (IsLocked(target))
                throw new InvalidOperationException($"The {target.GetType().Name} is locked and cannot be changed.");
        }

        public static void ThrowIfAnyLocked(IEnumerable<object> targets)
        {
            foreach (var each in targets) ThrowIfLocked(each);
        }
    }
}
