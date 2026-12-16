using System.Numerics;

namespace BlackThunder.UniEngine.Mep
{
    /// <summary>
    /// Two Faces that pass through each other, and the two ends of the line on which they do.
    /// </summary>
    public readonly struct FaceCollision
    {
        // Front
        public Face Face { get; }
        public Face Other { get; }
        public Vector3 From { get; }
        public Vector3 To { get; }


        // Content
        public FaceCollision(Face face, Face other, Vector3 from, Vector3 to) =>
            (Face, Other, From, To) = (face, other, from, to);
    }
}
