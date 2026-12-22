using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.Tests
{
    /// <summary>
    /// Ends the scenes of a random run. UniTest makes one for each candidate of a step and leaves all of them to the
    /// garbage collector, which does not end the native worlds of an engine.
    /// </summary>
    internal class SceneKeeper<TScene> : IDisposable where TScene : class, IDisposable
    {
        private readonly List<TScene> _scenes = new();


        // Content
        public TScene Add(TScene scene)
        {
            _scenes.Add(scene);
            return scene;
        }

        /// <summary>
        /// Ends all scenes but the one that the next step goes on from.
        /// </summary>
        public void KeepOnly(TScene chosen)
        {
            foreach (var scene in _scenes)
                if (scene != chosen) scene.Dispose();
            _scenes.RemoveAll(scene => scene != chosen);
        }

        public void Dispose() => KeepOnly(null);
    }
}
