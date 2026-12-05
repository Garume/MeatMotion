using System;
using System.Collections;
using MeatMotion;
using MeatMotion.Extensions;
using NUnit.Framework;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.TestTools;

namespace TweenPerformance
{
    public class ComponentBindingCases
    {
        [Test]
        public void CameraSpriteAudioAndReportingFollowTheHandle()
        {
            using var world = new MotionWorld();
            var go = new GameObject("component-bindings");
            try
            {
                var camera = go.AddComponent<Camera>();
                camera.enabled = false;
                var audio = go.AddComponent<AudioSource>();
                var sprite = go.AddComponent<SpriteRenderer>();
                sprite.color = new Color(.25f, .5f, .75f, 1);
                MMotion.Create(20f, 60f, 2).WithScheduler(world).BindToFieldOfView(camera);
                MMotion.Create(0f, 1f, 2).WithScheduler(world).BindToVolume(audio);
                MMotion.Create(1f, 0f, 2).WithScheduler(world).BindToColorA(sprite);
                var progress = new CaptureProgress();
                MMotion.Create(4f, 8f, 2).WithScheduler(world).BindToProgress(progress);
                world.Tick(.5);
                Assert.AreEqual(30, camera.fieldOfView);
                Assert.AreEqual(.25f, audio.volume);
                Assert.AreEqual(new Color(.25f, .5f, .75f, .75f), sprite.color);
                Assert.AreEqual(5, progress.Last);
                LogAssert.Expect(LogType.Log, "binding=7");
                MMotion.Create(7, 8, 1).WithScheduler(world).BindToUnityLogger(Debug.unityLogger, "binding={0}").Cancel();
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        sealed class CaptureProgress : IProgress<float>
        {
            internal float Last;
            public void Report(float value) => Last = value;
        }

        [Test]
        public void AudioMixerWritesAnExposedMasterParameter()
        {
            using var world = new MotionWorld();
            var mixer = Resources.Load<UnityEngine.Audio.AudioMixer>("BindingGain");
            try
            {
                var handle = MMotion.Create(-20f, 0f, 1f).WithScheduler(world).BindToAudioMixerFloat(mixer, "TweenGain");
                handle.Time = .5;
                Assert.IsTrue(mixer.GetFloat("TweenGain", out float gain));
                Assert.AreEqual(-10f, gain);
            }
            finally { mixer.ClearFloat("TweenGain"); }
        }

        [Test]
        public void MaterialSupportsNamedAndIntegerProperties()
        {
            using var world = new MotionWorld();
            var material = new Material(Resources.Load<Shader>("BindingProperties"));
            try
            {
                var x = MMotion.Create(2f, 6f, 1).WithScheduler(world).BindToMaterialFloat(material, "_Scalar");
                var n = MMotion.Create(4, 12, 1).WithScheduler(world).BindToMaterialInt(material, Shader.PropertyToID("_Number"));
                var tint = MMotion.Create(Color.black, Color.white, 1).WithScheduler(world).BindToMaterialColor(material, "_Tint");
                x.Time = n.Time = tint.Time = .5;
                Assert.AreEqual(4f, material.GetFloat("_Scalar"));
                Assert.AreEqual(8, material.GetInteger("_Number"));
                Assert.AreEqual(new Color(.5f, .5f, .5f, 1), material.GetColor("_Tint"));
            }
            finally { UnityEngine.Object.DestroyImmediate(material); }
        }

        [UnityTest]
        public IEnumerator PhysicsWritesPreserveOtherAxesAndUseTheFixedStep()
        {
            var first = new GameObject("3d-body");
            var second = new GameObject("2d-body");
            using var world = new MotionWorld();
            try
            {
                var a = first.AddComponent<Rigidbody>();
                var b = second.AddComponent<Rigidbody2D>();
                a.isKinematic = true;
                b.bodyType = RigidbodyType2D.Kinematic;
                a.position = new Vector3(0, 3, 0);
                b.position = new Vector2(5, 0);
                MMotion.Create(Vector2.zero, Vector2.one, 1).WithScheduler(world).BindToPositionXZ(a, false).Complete();
                MMotion.Create(0f, 1f, 1).WithScheduler(world).BindToPositionY(b, false).Complete();
                Assert.AreEqual(new Vector3(1, 3, 1), a.position);
                Assert.AreEqual(new Vector2(5, 1), b.position);

                MMotion.Create(1f, 1.25f, 1).WithScheduler(world).WithImmediateBind(false).BindToPositionX(a).Complete();
                MMotion.Create(0f, 12f, 1).WithScheduler(world).WithImmediateBind(false).BindToRotation(b).Complete();
                yield return new WaitForFixedUpdate();
                yield return null;
                Assert.That(Vector3.Distance(a.position, new Vector3(1.25f, 3, 1)), Is.LessThan(.001f));
                Assert.That(b.rotation, Is.EqualTo(12f).Within(.001f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(first);
                UnityEngine.Object.DestroyImmediate(second);
            }
        }

        [TestCase(OtherLibrary.DOTween), Performance]
        public void SpriteAlpha1024(OtherLibrary library) => DOTweenCases.SpriteAlpha1024();

        [TestCase(ManualLibrary.MeatMotion), TestCase(ManualLibrary.LitMotion), TestCase(ManualLibrary.MyMotion), Performance]
        public void SpriteAlpha1024(ManualLibrary library)
        {
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            using var my = new MyMotion.ManualMotionDispatcher();
            var root = new GameObject("sprite-bindings");
            var targets = new SpriteRenderer[1024];
            try
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    var child = new GameObject();
                    child.transform.SetParent(root.transform, false);
                    var renderer = targets[i] = child.AddComponent<SpriteRenderer>();
                    renderer.color = new Color(.25f, .5f, .75f, 0);
                    switch (library)
                    {
                        case ManualLibrary.MeatMotion:
                            MMotion.Create(0f, 1f, 8).WithScheduler(ours.Scheduler).BindToColorA(renderer);
                            break;
                        case ManualLibrary.LitMotion:
                            LitMotion.Extensions.LitMotionSpriteRendererExtensions.BindToColorA(LitMotion.LMotion.Create(0f, 1f, 8).WithScheduler(lit.Scheduler), renderer);
                            break;
                        default:
                            MyMotion.Extensions.MotionUnityExtensions.BindToColorA(MyMotion.MMotion.Create(0f, 1f, 8).WithScheduler(my.Scheduler), renderer);
                            break;
                    }
                }
                double time = ManualTiming.Measure(library, ours, lit, my, 1d / 128, "SpriteRenderer alpha");
                foreach (var renderer in targets)
                    Assert.AreEqual(new Color(.25f, .5f, .75f, (float)(time / 8)), renderer.color);
            }
            finally
            {
                ours.Reset(); lit.Reset();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
