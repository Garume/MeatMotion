using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;

// Builds a Release player for the scripting backend named in MEAT_BACKEND (Mono2x, IL2CPP or CoreCLR).
public static class AuditBuild
{
    public static void Build()
    {
        string name = Environment.GetEnvironmentVariable("MEAT_BACKEND");
        var backend = (ScriptingImplementation)Enum.Parse(typeof(ScriptingImplementation), name);
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, backend);
        PlayerSettings.runInBackground = true;
        PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Standalone, Environment.GetEnvironmentVariable("MEAT_DEFINES") ?? "");
        string suffix = Environment.GetEnvironmentVariable("MEAT_SUFFIX") ?? "";
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        const string path = "Assets/Audit.unity";
        EditorSceneManager.SaveScene(scene, path);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { path },
            target = BuildTarget.StandaloneWindows64,
            locationPathName = "Build-" + name + suffix + "/Audit.exe",
            options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException(report.summary.result.ToString());
        UnityEngine.Debug.Log("AuditBuild built " + name + " as " + PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone));
    }
}
