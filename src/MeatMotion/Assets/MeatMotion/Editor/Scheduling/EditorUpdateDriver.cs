using UnityEditor;

namespace MeatMotion.Editor
{
    internal static class EditorUpdateDriver
    {
        [InitializeOnLoadMethod]
        static void Install()
        {
            EditorApplication.update -= Update;
            EditorApplication.update += Update;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        static void Update()
        {
            MotionUpdateDriver.TickEditor();
            if (!EditorApplication.isPlayingOrWillChangePlaymode) MotionUpdateDriver.NotifyAfterUpdate();
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.ExitingEditMode)
                MotionUpdateDriver.EndSession();
        }
    }
}
