namespace BlackThunder.GeoSystem.Geometry
{
    internal static class HingeReader
    {
        // The place at a way along the segment, which is seen from its end when it is not read forward.
        public static bool TryRead<TPosition, TRotation>(
            IReadOnlySegment<TPosition, TRotation> segment,
            float along,
            bool isForward,
            float distance,
            out Hinge<TPosition, TRotation> hinge)
        {
            var location = new Location(along, LocationKind.Distance, isForward);
            var isThere = segment.TryGetTransform(location, out var position, out var rotation);
            hinge = isThere ? new Hinge<TPosition, TRotation>(position, rotation, distance) : default;

            return isThere;
        }
    }
}
