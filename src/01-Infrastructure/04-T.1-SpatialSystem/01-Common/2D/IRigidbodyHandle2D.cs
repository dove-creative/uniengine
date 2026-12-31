using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    // Dynamic bodies follow forces and gravity, kinematic bodies only their velocity, and static bodies stay.
    public enum BodyType2D { Dynamic, Kinematic, Static }

    // Force acts during the next physics step only; Impulse changes the velocity at once.
    public enum ForceMode2D { Force, Impulse }

    public interface IRigidbodyHandle2D
    {
        object Subject { get; }
        Transform2D Pose { get; }
        BodyType2D BodyType { get; }
        bool IsValid { get; }
        bool IsDisposed { get; }
    }
}
