using System.Numerics;

namespace BlackThunder.UniEngine.CameraSystem
{
    // Controls shared by every camera. They use screen values only, so the same input code drives 2D and 3D cameras.
    public interface ICameraSystem
    {
        // World lengths the screen shows at the center of the view.
        Vector2 VisibleSize { get; }

        // Moves the view to the right and up on the screen, in world units.
        void Move(Vector2 amount);

        void BeginDrag(Vector2 screenPosition);
        void Drag(Vector2 screenPosition);
        void EndDrag();

        // Magnifies by the factor while the point at the screen position, or the center, stays in place.
        void Zoom(float factor, Vector2? screenPosition = null);

        // Applies the current world bounds even when nothing is controlled.
        void Update();
    }
}
