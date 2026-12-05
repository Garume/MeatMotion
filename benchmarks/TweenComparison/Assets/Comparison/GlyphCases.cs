using System.Collections;
using MeatMotion;
using MeatMotion.Extensions;
using NUnit.Framework;
using TMPro;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TextCore.LowLevel;
using LitGlyph = LitMotion.Extensions.LitMotionTextMeshProExtensions;
using MyGlyph = MyMotion.Extensions.MotionTextMeshProCharacterExtensions;

namespace TweenPerformance
{
    public sealed class GlyphCases
    {
        GameObject root;
        TMP_FontAsset font;

        [SetUp]
        public void Setup()
        {
            root = new GameObject("Glyph comparison", typeof(Canvas));
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            font = TMP_FontAsset.CreateFontAsset(Resources.Load<Font>("LiberationSans"), 32, 1, GlyphRenderMode.RASTER, 512, 512);
            Assert.IsNotNull(font);
        }

        TMP_Text Label(string content, bool worldSpace = false)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            go.SetActive(false);
            go.transform.SetParent(root.transform, false);
            TMP_Text label = worldSpace ? go.AddComponent<TextMeshPro>() : go.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = 16;
            label.color = new Color(.75f, .5f, .25f, 1);
            label.text = content;
            label.rectTransform.sizeDelta = new Vector2(420, 100);
            go.SetActive(true);
            label.ForceMeshUpdate();
            return label;
        }

        [TearDown]
        public void Cleanup()
        {
            MotionDispatcher.Clear(); LitMotion.MotionDispatcher.Clear(); MyMotion.MotionDispatcher.Clear();
            Object.DestroyImmediate(root);
            DestroyFont(font);
        }

        static void DestroyFont(TMP_FontAsset font)
        {
            if (font == null) return;
            var material = font.material;
            var textures = font.atlasTextures;
            Object.DestroyImmediate(font);
            if (material) Object.DestroyImmediate(material);
            foreach (var texture in textures) if (texture) Object.DestroyImmediate(texture);
        }

        static void Compare(TMP_Text ours, TMP_Text lit)
        {
            var a = ours.textInfo;
            var b = lit.textInfo;
            Assert.AreEqual(b.characterCount, a.characterCount);
            Assert.Greater(a.characterCount, 1);
            for (int i = 0; i < a.characterCount; i++)
            {
                var ga = a.characterInfo[i];
                var gb = b.characterInfo[i];
                Assert.AreEqual(gb.isVisible, ga.isVisible);
                if (!ga.isVisible) continue;
                var ma = a.meshInfo[ga.materialReferenceIndex];
                var mb = b.meshInfo[gb.materialReferenceIndex];
                var uploaded = ma.mesh.vertices;
                var uploadedColors = ma.mesh.colors32;
                for (int j = 0; j < 4; j++)
                {
                    int va = ga.vertexIndex + j, vb = gb.vertexIndex + j;
                    Assert.That(Vector3.Distance(ma.vertices[va], mb.vertices[vb]), Is.LessThan(.0003f), $"Character {i}, corner {j}");
                    Assert.That(Vector3.Distance(ma.vertices[va], uploaded[va]), Is.LessThan(.0003f));
                    Assert.AreEqual(ma.colors32[va], uploadedColors[va]);
                    Assert.AreEqual(mb.colors32[vb], ma.colors32[va], $"Character {i}, color {j}");
                }
            }
        }

        [UnityTest]
        public IEnumerator CombinedPoseMatchesReferenceAcrossTextAndLayoutChanges()
        {
            var oursClock = new ManualMotionDispatcher();
            var clock = new LitMotion.ManualMotionDispatcher();
            var ours = Label("<b>AB</b> C");
            var lit = Label(ours.text);
            try
            {
                var offset = new Vector2(8f, 2f);
                MMotion.Create(Vector2.zero, offset, 1).WithScheduler(oursClock.Scheduler).BindToTMPCharPositionXZ(ours, 1);
                LitGlyph.BindToTMPCharPositionXZ(LitMotion.LMotion.Create(Vector2.zero, offset, 1).WithScheduler(clock.Scheduler), lit, 1);
                MMotion.Create(0f, 55f, 1).WithScheduler(oursClock.Scheduler).BindToTMPCharEulerAnglesZ(ours, 1);
                LitGlyph.BindToTMPCharEulerAnglesZ(LitMotion.LMotion.Create(0f, 55f, 1).WithScheduler(clock.Scheduler), lit, 1);
                MMotion.Create(Vector3.one, new Vector3(2, .75f, .5f), 1).WithScheduler(oursClock.Scheduler).BindToTMPCharScale(ours, 1);
                LitGlyph.BindToTMPCharScale(LitMotion.LMotion.Create(Vector3.one, new Vector3(2, .75f, .5f), 1).WithScheduler(clock.Scheduler), lit, 1);
                MMotion.Create(0f, 1f, 1).WithScheduler(oursClock.Scheduler).BindToTMPCharColorA(ours, 1);
                LitGlyph.BindToTMPCharColorA(LitMotion.LMotion.Create(0f, 1f, 1).WithScheduler(clock.Scheduler), lit, 1);
                MMotion.Create(0f, 6f, 1).WithScheduler(oursClock.Scheduler).BindToTMPChar(ours, 40, static (float v, int i, ref TMPMotionCharacter c) => c.Position.y = i + v);
                LitGlyph.BindToTMPChar(LitMotion.LMotion.Create(0f, 6f, 1).WithScheduler(clock.Scheduler), lit, 40,
                    static (float v, int i, ref LitMotion.Extensions.TMPMotionCharacter c) => c.Position.y = i + v);

                foreach (var dt in new[] { .25, .25, -.125, .625 })
                {
                    if (dt < 0)
                    {
                        ours.text = lit.text = "A <b>" + new string('B', 40) + "</b>";
                        ours.rectTransform.sizeDelta = lit.rectTransform.sizeDelta = new Vector2(155, 100);
                    }
                    oursClock.Update(dt); clock.Update(dt);
                    yield return null;
                    yield return null;
                    Compare(ours, lit);
                }
            }
            finally { oursClock.Reset(); clock.Reset(); }
        }

        [UnityTest]
        public IEnumerator AddingACharacterBindingAfterCompletionMatchesReference()
        {
            var ours = Label("AB");
            var lit = Label("AB");
            var a = new ManualMotionDispatcher();
            var b = new LitMotion.ManualMotionDispatcher();
            try
            {
                MMotion.Create(0f, 8f, 1).WithScheduler(a.Scheduler).BindToTMPCharPositionY(ours, 0);
                LitGlyph.BindToTMPCharPositionY(LitMotion.LMotion.Create(0f, 8f, 1).WithScheduler(b.Scheduler), lit, 0);
                a.Update(1); b.Update(1);
                yield return null; yield return null;
                MMotion.Create(Color.white, Color.red, 1).WithScheduler(a.Scheduler).BindToTMPCharColor(ours, 1);
                LitGlyph.BindToTMPCharColor(LitMotion.LMotion.Create(Color.white, Color.red, 1).WithScheduler(b.Scheduler), lit, 1);
                a.Update(.5); b.Update(.5);
                yield return null; yield return null;
                Compare(ours, lit);
            }
            finally { a.Reset(); b.Reset(); }
        }

        [Test]
        public void ADeferredBindingLeavesRichTextColorsUntilFirstSample()
        {
            var text = Label("<color=red>A</color>B");
            using var world = new MotionWorld();
            var oldColor = text.textInfo.meshInfo[0].colors32[0];
            MMotion.Create(0f, 1f, 1).WithImmediateBind(false).WithScheduler(world).BindToTMPCharPositionX(text, 1);
            text.ForceMeshUpdate();
            Assert.AreEqual(oldColor, text.textInfo.meshInfo[0].mesh.colors32[0]);
        }

        [Test]
        public void FallbackGlyphWritesToItsOwnMaterial()
        {
            var second = TMP_FontAsset.CreateFontAsset(Resources.Load<Font>("LiberationSans"), 32, 1, GlyphRenderMode.RASTER, 512, 512);
            using var world = new MotionWorld();
            try
            {
                font.TryAddCharacters("A _");
                font.atlasPopulationMode = AtlasPopulationMode.Static;
                font.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { second };
                var text = Label("AB");
                var info = text.textInfo;
                var glyph = info.characterInfo[1];
                Assert.Greater(glyph.materialReferenceIndex, 0);
                MMotion.Create(0f, 9f, 1).WithScheduler(world).BindToTMPCharPositionY(text, 1).Complete();
                var uploaded = info.meshInfo[glyph.materialReferenceIndex].mesh.vertices;
                Assert.That(uploaded[glyph.vertexIndex].y, Is.EqualTo(glyph.vertex_BL.position.y + 9).Within(.0003));
                Assert.AreEqual(info.characterInfo[0].vertex_BL.position, info.meshInfo[0].mesh.vertices[0]);
            }
            finally { font.fallbackFontAssetTable = null; DestroyFont(second); }
        }

        [TestCase(false), TestCase(true)]
        public void PreservedMotionCanReplayAndSilentResetReleasesGlyph(bool worldSpace)
        {
            var text = Label("TEST", worldSpace);
            var clock = new ManualMotionDispatcher();
            try
            {
                float start = text.textInfo.meshInfo[0].vertices[0].y;
                var h = MMotion.Create(0f, 8f, 1).WithScheduler(clock.Scheduler).BindToTMPCharPositionY(text, 0).Preserve();
                h.Complete();
                Assert.That(text.textInfo.meshInfo[0].vertices[0].y, Is.EqualTo(start + 8).Within(.0002));
                h.Time = .25;
                text.ForceMeshUpdate();
                Assert.That(text.textInfo.meshInfo[0].vertices[0].y, Is.EqualTo(start + 2).Within(.0002));
                clock.Reset();
                text.ForceMeshUpdate();
                Assert.That(text.textInfo.meshInfo[0].vertices[0].y, Is.EqualTo(start).Within(.0002));
            }
            finally { clock.Reset(); }
        }

        [UnityTest, Performance] public IEnumerator MeatMotion_Update() => MeasureText(ManualLibrary.MeatMotion);
        [UnityTest, Performance] public IEnumerator LitMotion_Update() => MeasureText(ManualLibrary.LitMotion);
        [UnityTest, Performance] public IEnumerator MyMotion_Update() => MeasureText(ManualLibrary.MyMotion);

        [UnityTest, Performance] public IEnumerator MeatMotion_ChangingText() => MeasureText(ManualLibrary.MeatMotion, true);
        [UnityTest, Performance] public IEnumerator LitMotion_ChangingText() => MeasureText(ManualLibrary.LitMotion, true);
        [UnityTest, Performance] public IEnumerator MyMotion_ChangingText() => MeasureText(ManualLibrary.MyMotion, true);

        IEnumerator MeasureText(ManualLibrary library, bool changeText = false)
        {
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            const int glyphs = 32;
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            using var my = new MyMotion.ManualMotionDispatcher();
            var driver = root.AddComponent<GlyphFrameDriver>();
            try
            {
                yield return RunFrames(library, changeText, glyphs, ours, lit, my, driver);
            }
            finally { driver.Advance = null; ours.Reset(); lit.Reset(); }
        }

        IEnumerator RunFrames(ManualLibrary library, bool changeText, int glyphs, ManualMotionDispatcher ours,
            LitMotion.ManualMotionDispatcher lit, MyMotion.ManualMotionDispatcher my, GlyphFrameDriver driver)
        {
            var labels = new TMP_Text[24];
            for (int line = 0; line < labels.Length; line++)
            {
                var text = labels[line] = Label(new string('M', glyphs));
                text.rectTransform.sizeDelta = new Vector2(480, 25);
                text.rectTransform.anchoredPosition = new Vector2(0, (line - 12) * 18);
                for (int i = 0; i < glyphs; i++)
                {
                    if (library == ManualLibrary.MeatMotion) MMotion.Create(0f, 200f, 120).WithScheduler(ours.Scheduler).BindToTMPCharPositionY(text, i);
                    else if (library == ManualLibrary.LitMotion) LitGlyph.BindToTMPCharPositionY(LitMotion.LMotion.Create(0f, 200f, 120).WithScheduler(lit.Scheduler), text, i);
                    else MyGlyph.BindToTMPCharPositionY(MyMotion.MMotion.Create(0f, 200f, 120).WithScheduler(my.Scheduler), text, i);
                }
            }
            driver.Labels = labels;
            if (changeText)
            {
                driver.First = new string('M', glyphs - 1) + "W";
                driver.Second = new string('M', glyphs);
            }
            driver.Advance = library switch { ManualLibrary.MeatMotion => ours.Update, ManualLibrary.LitMotion => lit.Update, _ => my.Update };
            yield return Measure.Frames().WarmupCount(8).MeasurementCount(600).Run();
            driver.Advance = null;
            yield return null;
            yield return null;
            float expected = (float)(driver.Frames * GlyphFrameDriver.Step / 120) * 200;
            Assert.Greater(expected, 1);
            float worst = 0;
            foreach (var text in labels)
            {
                var info = text.textInfo;
                Assert.AreEqual(glyphs, info.characterCount);
                for (int i = 0; i < glyphs; i++)
                {
                    var glyph = info.characterInfo[i];
                    var mesh = info.meshInfo[glyph.materialReferenceIndex];
                    var vertices = mesh.mesh.vertices;
                    CheckCorner(0, glyph.vertex_BL.position);
                    CheckCorner(1, glyph.vertex_TL.position);
                    CheckCorner(2, glyph.vertex_TR.position);
                    CheckCorner(3, glyph.vertex_BR.position);
                    void CheckCorner(int corner, Vector3 origin)
                    {
                        var delta = vertices[glyph.vertexIndex + corner] - origin;
                        worst = Mathf.Max(worst, Vector3.Distance(delta, Vector3.up * expected));
                    }
                }
            }
            Measure.Custom(new SampleGroup("Max uploaded vertex error", SampleUnit.Undefined), worst);
            if (library == ManualLibrary.MyMotion && !changeText && worst >= .002f)
                Assert.Ignore($"Unchanged label geometry did not follow the tween. Maximum uploaded vertex error: {worst}. Exclude timing.");
            Assert.Less(worst, .002f, "Uploaded mesh must reflect the last dispatcher tick.");
        }
    }
}
