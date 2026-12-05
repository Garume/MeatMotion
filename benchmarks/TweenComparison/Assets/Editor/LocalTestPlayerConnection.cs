using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

internal sealed class LocalTestPlayerConnection : IPostprocessBuildWithReport
{
    public int callbackOrder => int.MaxValue;

    public void OnPostprocessBuild(BuildReport report)
    {
        var args = Environment.GetCommandLineArgs();
        if (report.summary.platform != BuildTarget.StandaloneWindows64 ||
            Array.IndexOf(args, "-localTestPlayer") < 0) return;

        var exe = report.summary.outputPath;
        var boot = Path.Combine(Path.GetDirectoryName(exe), Path.GetFileNameWithoutExtension(exe) + "_Data", "boot.config");
        var lines = new List<string>(File.ReadAllLines(boot));
        lines.RemoveAll(s => s.StartsWith("player-connection-ip=", StringComparison.Ordinal)
            || s.StartsWith("player-connection-listen-address=", StringComparison.Ordinal)
            || s.StartsWith("player-connection-multicast=", StringComparison.Ordinal));
        lines.Add("player-connection-ip=127.0.0.1");
        lines.Add("player-connection-listen-address=127.0.0.1");
        lines.Add("player-connection-multicast=false");
        File.WriteAllLines(boot, lines);
    }
}
