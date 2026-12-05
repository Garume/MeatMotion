"""Run the exact reference snippets in an isolated Unity Play Mode test project."""
import argparse
import json
import re
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path

DOCS = Path(__file__).resolve().parents[1]
ASSERTIONS = {
    "mmotion": "Assert.AreEqual(0.5f, volume, 0.0001f);",
    "motionhandle": "Assert.AreEqual(6f, value, 0.0001f); Assert.IsFalse(handle.IsActive());",
    "manualmotiondispatcher": "Assert.AreEqual(4f, value, 0.0001f); Assert.AreEqual(0d, clock.Time);",
    "motionsequencebuilder": "Assert.AreEqual(2f, value, 0.0001f); Assert.AreEqual(2.5d, parent.TotalDuration, 0.0001d);",
    "motionworld": "Assert.AreEqual(0.5f, a, 0.0001f); Assert.AreEqual(0f, b);",
    "motionbuilder-3": "Assert.AreEqual(0f, a); Assert.AreEqual(5f,b,0.0001f);",
    "motionscheduler": "fade.Time = 0.125; Assert.AreEqual(0.5f,alpha,0.0001f); fade.Cancel();",
    "compositemotionhandle": "Assert.IsFalse(first.IsActive()); Assert.IsFalse(second.IsActive()); Assert.AreEqual(0,group.Count);",
    "roundingmode": "Assert.AreEqual(2, counter);",
    "collections-nativeanimationcurve": "Assert.AreEqual(0.5f, middle, 0.0001f);",
    "extensions-transformmotionextensions": "Assert.AreEqual(new Vector3(4f,2f,3f),transform.localPosition);",
    "localpositiontweens": "Assert.AreEqual(start + Vector3.right,transform.localPosition);",
    "mmotion-string": "Assert.AreEqual(\"DONE\",result.ToString());",
    "motionhandleextensions": "Assert.IsFalse(handle.IsActive());",
    "motionsettings-2": "Assert.AreEqual(4f,value,0.0001f);",
    "easeutility": "Assert.AreEqual(0.75f,progress,0.0001f);",
    "mmotion-shake": "Assert.AreEqual(a,b,0.0001f);",
    "imotionadapter-2": "Assert.AreEqual(2f,before); Assert.AreEqual(8f,value);",
    "motionupdatejob-3": "Assert.AreEqual(4f,value,0.0001f); Assert.AreEqual(0,retired.Length);",
    "extensions-uguimotionextensions": "fade.Time=0.2; Assert.AreEqual(0.5f,group.alpha,0.0001f); fade.Cancel();",
    "mmotion-punch": "Assert.AreEqual(3f,value,0.001f);",
}


def fixture():
    methods = []
    declarations = []
    examples = {p.stem: p for p in (DOCS / "reference/examples").glob("*.md")}
    if set(examples) != set(ASSERTIONS):
        raise ValueError("Examples and behavioral checks differ: " + str(set(examples) ^ set(ASSERTIONS)))
    for slug, path in sorted(examples.items()):
        blocks = re.findall(r"```csharp\n(.*?)\n```", path.read_text(encoding="utf-8").split("<!-- code -->")[1], re.S)
        *extra_types, body = blocks
        declarations.extend(extra_types)
        # Supply the same GameObject/Transform context available to a MonoBehaviour.
        setup = ""
        if "gameObject" in body:
            setup = 'var gameObject = target; gameObject.AddComponent<CanvasGroup>();'
        elif "transform." in body or "(transform)" in body:
            setup = "var transform = target.transform;"
        methods.append(f"[Test] public void {slug.replace('-', '_')}() {{\n{setup}\n{body}\n{ASSERTIONS[slug]}\n}}")
    imports = """using MeatMotion;
using MeatMotion.Adapters;
using MeatMotion.Collections;
using MeatMotion.Extensions;
using NUnit.Framework;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
"""
    lifecycle = """GameObject target;
[SetUp] public void Setup() { target = new GameObject("Documentation sample"); }
[TearDown] public void Cleanup() { Object.DestroyImmediate(target); }
"""
    return imports + "\n".join(declarations) + "\npublic class ApiExampleTests {\n" + lifecycle + "\n".join(methods) + "\n}"


def guide_code(ja, en):
    def blocks(name):
        source = (DOCS / "pages" / (name + ".md")).read_text(encoding="utf-8")
        return re.findall(r"```csharp\n(.*?)\n```", source, re.S)
    japanese, english = blocks(ja), blocks(en)
    if len(japanese) != 1 or japanese != english:
        raise ValueError(f"Expected one shared C# example for {ja} and {en}")
    return japanese[0]


def guide_tests(assets):
    (assets / "MoveCube.cs").write_text(guide_code("start", "english"), encoding="utf-8")
    (assets / "MotionWaitExample.cs").write_text(guide_code("await", "en/await"), encoding="utf-8")
    sequence = guide_code("sequence", "en/sequence")
    tests = """using System;
using System.Collections;
using System.Threading;
using MeatMotion;
using MeatMotion.Extensions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
public class GuideExampleTests {
    [UnityTest] public IEnumerator MoveCubeAtStartup() {
        var cube = new GameObject("Cube");
        try {
            cube.AddComponent<MoveCube>();
            yield return new WaitForSeconds(0.65f);
            Assert.AreEqual(5f, cube.transform.localPosition.x, 0.001f);
        } finally { UnityEngine.Object.DestroyImmediate(cube); }
    }
    [Test] public void SeekOutAndBack() {
        var gameObject = new GameObject("Sequence");
        try {
            var transform = gameObject.transform;
            SEQUENCE_BODY
            sequence.Time = 2.0;
            Assert.AreEqual(2.5f, transform.localPosition.x, 0.001f);
            sequence.Cancel();
        } finally { UnityEngine.Object.DestroyImmediate(gameObject); }
    }
    [UnityTest] public IEnumerator CancelWaitOnly() {
        using var world = new MotionWorld();
        using var token = new CancellationTokenSource();
        var h = MMotion.Create(0f, 1f, 1f).WithScheduler(world).RunWithoutBinding();
        var wait = MotionWaitExample.WaitWhileOpen(h, token.Token).AsTask();
        token.Cancel();
        for (int frame = 0; !wait.IsCompleted && frame < 120; frame++) yield return null;
        Assert.IsTrue(wait.IsCompleted);
        Assert.IsFalse(wait.GetAwaiter().GetResult());
        Assert.IsTrue(h.IsPlaying());
    }
    [Test] public void LateManualLaneCatchesUp() {
        var clock = new ManualMotionDispatcher();
        clock.Update(2.0);
        var h = MMotion.Create(0f, 4f, 4f).WithScheduler(clock.Scheduler).RunWithoutBinding();
        clock.Update(0.25);
        Assert.AreEqual(2.25, h.Time, 0.0001);
        clock.Reset();
    }
}
"""
    (assets / "GuideExampleTests.cs").write_text(tests.replace("SEQUENCE_BODY", sequence), encoding="utf-8")


def run(editor):
    archive = DOCS / "_site/downloads/meatmotion.tgz"
    project = Path(tempfile.mkdtemp(prefix="meatmotion-api-examples-"))
    print(f"Unity project and report: {project}", flush=True)
    packages = project / "Packages"
    assets = project / "Assets/Examples"
    settings = project / "ProjectSettings"
    for directory in (packages, assets, settings):
        directory.mkdir(parents=True)
    shutil.copyfile(archive, packages / archive.name)
    shutil.copyfile(DOCS.parent / "src/MeatMotion/ProjectSettings/ProjectVersion.txt", settings / "ProjectVersion.txt")
    manifest = {"dependencies": {"com.garume.meat-motion": "file:" + archive.name, "com.unity.ugui": "2.0.0",
                                 "com.unity.test-framework": "1.6.0"}}
    (packages / "manifest.json").write_text(json.dumps(manifest), encoding="utf-8")
    asmdef = {"name": "Documentation.Examples", "references": ["MeatMotion", "MeatMotion.UI", "Unity.Collections", "Unity.Burst", "Unity.Mathematics"],
              "optionalUnityReferences": ["TestAssemblies"]}
    (assets / "Documentation.Examples.asmdef").write_text(json.dumps(asmdef), encoding="utf-8")
    (assets / "ApiExampleTests.cs").write_text(fixture(), encoding="utf-8")
    guide_tests(assets)
    result = project / "results.xml"
    cmd = [editor, "-batchmode", "-nographics", "-projectPath", str(project), "-runTests", "-testPlatform", "PlayMode",
           "-assemblyNames", "Documentation.Examples", "-testResults", str(result), "-logFile", str(project / "editor.log")]
    proc = subprocess.run(cmd, check=False)
    if not result.exists():
        raise SystemExit(f"No test report. See {project / 'editor.log'}. Unity exit {proc.returncode}")
    summary = ET.parse(result).getroot()
    expected = len(ASSERTIONS) + 4
    if proc.returncode or summary.get("result") != "Passed" or int(summary.get("passed", "0")) != expected:
        for test in summary.findall(".//test-case[@result='Failed']"):
            print(test.get("fullname"), test.findtext("failure/message"))
        raise SystemExit(f"Example check failed. See {result}")
    print(f"Passed {len(ASSERTIONS)} reference examples and four guide checks.")


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--unity", required=True, help="Path to the Unity Editor executable")
    run(cli.parse_args().unity)
