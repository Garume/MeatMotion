using System;
using MeatMotion;
using MeatMotion.Extensions;
using NUnit.Framework;
using TMPro;
using Unity.Collections;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.UI;

namespace TweenPerformance
{
    public class UITextCases
    {
        static GameObject Inactive(string name)
        {
            var obj = new GameObject(name, typeof(RectTransform));
            obj.SetActive(false);
            return obj;
        }

        [Test]
        public void TextAndRectBindingsPublishVisibleValues()
        {
            using var world = new MotionWorld();
            var first = Inactive("Text");
            var second = Inactive("TMP");
            try
            {
                var legacy = first.AddComponent<Text>();
                var tmp = second.AddComponent<TextMeshProUGUI>();
                var transform = (RectTransform)first.transform;
                transform.anchoredPosition3D = new Vector3(7, 11, 13);
                MMotion.String.Create64Bytes("", "日本🍋", 1).WithScheduler(world).BindToText(legacy);
                MMotion.String.Create4096Bytes("", "日本🍋", 1).WithScheduler(world).BindToText(tmp);
                MMotion.Create(0f, 16f, 1).WithScheduler(world).BindToAnchoredPositionX(transform);
                MMotion.Create(0f, .5f, 1).WithScheduler(world).BindToColorA((Graphic)legacy);
                MMotion.Create(12f, 24f, 1).WithScheduler(world).BindToFontSize(tmp);
                world.Tick(1);
                Assert.AreEqual("日本🍋", legacy.text);
                Assert.AreEqual(legacy.text, tmp.text);
                Assert.AreEqual(new Vector3(16, 11, 13), transform.anchoredPosition3D);
                Assert.AreEqual(.5f, legacy.color.a);
                Assert.AreEqual(24f, tmp.fontSize);
                MMotion.Create(long.MinValue, long.MinValue, 1).WithScheduler(world).BindToText(tmp);
                Assert.AreEqual("-9223372036854775808", tmp.text);
                MMotion.Create(2, 8, 1).WithScheduler(world).BindToText(legacy, "HP {0:D2}");
                world.Tick(1);
                Assert.AreEqual("HP 08", legacy.text);
            }
            finally { UnityEngine.Object.DestroyImmediate(first); UnityEngine.Object.DestroyImmediate(second); }
        }

        [Test]
        public void UIToolkitBindingsUseRequestedUnitsAndPreserveOtherChannels()
        {
            using var world = new MotionWorld();
            var label = new UnityEngine.UIElements.Label();
            var bar = new UnityEngine.UIElements.ProgressBar();
            label.style.backgroundColor = Color.green;
            MMotion.Create(0f, .5f, 1).WithScheduler(world).BindToStyleRotate(label, UnityEngine.UIElements.AngleUnit.Turn);
            MMotion.Create(0f, .75f, 1).WithScheduler(world).BindToStyleBackgroundColorR(label);
            MMotion.Create(0f, 50f, 1).WithScheduler(world).BindToProgressBar(bar);
            MMotion.String.Create128Bytes("", "進行🍋", 1).WithScheduler(world).BindToText(label);
            world.Tick(1);
            Assert.AreEqual(.5f, label.style.rotate.value.angle.value);
            Assert.AreEqual(UnityEngine.UIElements.AngleUnit.Turn, label.style.rotate.value.angle.unit);
            Assert.AreEqual(new Color(.75f, 1f, 0f, 1f), label.style.backgroundColor.value);
            Assert.AreEqual("進行🍋", label.text);
            Assert.AreEqual(50f, bar.value);
        }

        [Test, Performance]
        public void SetTMPText256([Values] ManualLibrary library)
        {
            using var my = new MyMotion.ManualMotionDispatcher();
            var root = Inactive("Text setter benchmark");
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            var labels = new TMP_Text[256];
            try
            {
                for (int i = 0; i < labels.Length; i++)
                {
                    var child = Inactive("Label");
                    child.transform.SetParent(root.transform, false);
                    var label = labels[i] = child.AddComponent<TextMeshProUGUI>();
                    FixedString64Bytes end = $"残り{i}秒🍋";
                    if (library == ManualLibrary.MyMotion)
                        MyMotion.Extensions.MotionTextMeshProExtensions.BindToText(
                            MyMotion.MMotion.String.Create64Bytes("...", end, 4).WithScheduler(my.Scheduler), label);
                    else if (library == ManualLibrary.LitMotion)
                        LitMotion.Extensions.LitMotionTextMeshProExtensions.BindToText(
                            LitMotion.LMotion.String.Create64Bytes("...", end, 4).WithScheduler(lit.Scheduler), label);
                    else MMotion.String.Create64Bytes("...", end, 4).WithScheduler(ours.Scheduler).BindToText(label);
                }
                double time = ManualTiming.Measure(library, ours, lit, my, 1d / 128, "TMP setter");
                var ctx = new LitMotion.MotionEvaluationContext { Time = time, Progress = (float)(time / 4) };
                var options = default(LitMotion.StringOptions);
                FixedString64Bytes start = "...";
                for (int i = 0; i < labels.Length; i++)
                {
                    FixedString64Bytes end = $"残り{i}秒🍋";
                    var expected = default(LitMotion.Adapters.FixedString64BytesMotionAdapter).Evaluate(ref start, ref end, ref options, in ctx);
                    Assert.AreEqual(expected.ToString(), labels[i].text);
                }
            }
            finally { ours.Reset(); lit.Reset(); UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
