using System.IO;
using UnityEditor;
using UnityEngine;

public static class FrameComparisonEditor
{
    [MenuItem("Tools/MeatMotion/Run frame benchmark")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new System.InvalidOperationException("Start the benchmark in Edit Mode.");
        var results = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Results");
        Directory.CreateDirectory(results);
        SessionState.SetString("MeatMotion.FrameOutput", Path.Combine(results, "frames-editor.csv"));
        EditorApplication.isPlaying = true;
    }
}
