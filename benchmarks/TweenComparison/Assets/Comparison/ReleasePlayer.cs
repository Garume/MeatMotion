// Lets run-comparison.ps1 -Release time the suite in a non-development player.
// The test framework always builds its player as a Development build and reads results over the
// player connection, which only exists in development players. When TWEEN_RELEASE_PLAYER names an
// output path, the build drops those options, and the player writes tests.xml and
// PerformanceTestResults.json itself to the folder given by -tweenResults, then quits.
using System;
using System.IO;
using System.Text;
using NUnit.Framework.Interfaces;
using UnityEngine;
using UnityEngine.TestRunner;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.TestTools;

[assembly: TestPlayerBuildModifier(typeof(TweenPerformance.ReleasePlayerBuild))]
#endif
[assembly: TestRunCallback(typeof(TweenPerformance.ReleasePlayerResults))]

namespace TweenPerformance
{
#if UNITY_EDITOR
    public sealed class ReleasePlayerBuild : ITestPlayerBuildModifier
    {
        public BuildPlayerOptions ModifyOptions(BuildPlayerOptions options)
        {
            var output = Environment.GetEnvironmentVariable("TWEEN_RELEASE_PLAYER");
            if (string.IsNullOrEmpty(output)) return options;
            options.options &= ~(BuildOptions.Development | BuildOptions.ConnectToHost | BuildOptions.AutoRunPlayer |
                                 BuildOptions.AllowDebugging | BuildOptions.ConnectWithProfiler | BuildOptions.WaitForPlayerConnection);
            options.locationPathName = output;
            return options;
        }
    }
#endif

    public sealed class ReleasePlayerResults : ITestRunCallback
    {
        const string ResultPrefix = "##performancetestresult2:";
        const string RunInfoPrefix = "##performancetestruninfo2:";

        public void RunStarted(ITest testsToRun) { }
        public void TestStarted(ITest test) { }
        public void TestFinished(ITestResult result) { }

        public void RunFinished(ITestResult result)
        {
            if (Application.isEditor || Debug.isDebugBuild) return;
            var folder = Argument("-tweenResults");
            if (folder == null) return;
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "tests.xml"), result.ToXml(true).OuterXml);

            var json = new StringBuilder();
            string runInfo = null;
            var first = true;
            json.Append("{\"TestSuite\":\"Playmode\",\"Results\":[");
            Collect(result, json, ref runInfo, ref first);
            json.Append("],\"Run\":").Append(runInfo ?? "null").Append('}');
            File.WriteAllText(Path.Combine(folder, "PerformanceTestResults.json"), json.ToString());
            Application.Quit();
        }

        static void Collect(ITestResult result, StringBuilder json, ref string runInfo, ref bool first)
        {
            if (!string.IsNullOrEmpty(result.Output))
            {
                foreach (var line in result.Output.Split('\n'))
                {
                    var text = line.TrimEnd('\r');
                    if (text.StartsWith(ResultPrefix, StringComparison.Ordinal))
                    {
                        if (!first) json.Append(',');
                        json.Append(text, ResultPrefix.Length, text.Length - ResultPrefix.Length);
                        first = false;
                    }
                    else if (runInfo == null && text.StartsWith(RunInfoPrefix, StringComparison.Ordinal))
                    {
                        runInfo = text.Substring(RunInfoPrefix.Length);
                    }
                }
            }
            if (!result.HasChildren) return;
            foreach (var child in result.Children) Collect(child, json, ref runInfo, ref first);
        }

        static string Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}
