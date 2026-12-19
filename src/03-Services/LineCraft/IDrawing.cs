using System;

namespace BlackThunder.LineCraft
{
    // Something with a mesh of its own, which the structure draws when all lines are at their places.
    internal interface IDrawing : IDisposable
    {
        bool IsDisposed { get; }
        void Draw();
    }
}
