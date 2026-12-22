using UnityEditor;

namespace BlackThunder.UniEngine.Core.Unity
{
    // Publishes the editor stream on each update of the Unity editor while the game does not play.
    internal static class EditorStreamPublisher
    {
        // Internal
        private static double _previous;

        private static bool IsPlaying =>
            EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode;


        // Content
        [InitializeOnLoadMethod]
        private static void Connect()
        {
            _previous = EditorApplication.timeSinceStartup;
            EditorApplication.update += Publish;
        }

        // The clock goes on during the game, so the first tick after it is as short as the others.
        private static void Publish()
        {
            var now = EditorApplication.timeSinceStartup;
            var elapsed = (float)(now - _previous);
            _previous = now;

            if (!IsPlaying) EventStream.Editor.OnNext(elapsed);
        }
    }
}
