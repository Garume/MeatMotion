using MeatMotion.Extensions;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace MeatMotion.Tests
{
    // BindToText writes every frame by default, as in LitMotion, so it also restores a text changed
    // elsewhere. With SkipUnchangedText it writes only when the shown text changes.
    public sealed class TextBindingTests
    {
        MotionWorld world;

        [SetUp] public void SetUp() => world = new MotionWorld();

        [TearDown]
        public void TearDown()
        {
            MotionTextSettings.SkipUnchangedText = false;
            world.Dispose();
        }

        // Writes over the label once per tick that leaves the shown value alone, and reports
        // whether the binding wrote it back.
        bool Rewrites(Label label)
        {
            label.text = "external";
            world.Tick(.1);
            return label.text != "external";
        }

        [Test]
        public void WritesEveryFrameByDefault()
        {
            var label = new Label();
            MMotion.Create(0, 10, 10f).WithScheduler(world).BindToText(label);
            world.Tick(.1);
            Assert.That(label.text, Is.EqualTo("0"));
            Assert.That(Rewrites(label), Is.True);
        }

        [Test]
        public void SkipsUnchangedIntegers()
        {
            MotionTextSettings.SkipUnchangedText = true;
            var label = new Label();
            MMotion.Create(0, 10, 10f).WithScheduler(world).BindToText(label);
            world.Tick(.1);
            Assert.That(label.text, Is.EqualTo("0"));
            Assert.That(Rewrites(label), Is.False);
            world.Tick(1);
            Assert.That(label.text, Is.EqualTo("1"));
        }

        [Test]
        public void SkipsUnchangedFormattedText()
        {
            MotionTextSettings.SkipUnchangedText = true;
            var label = new Label();
            MMotion.Create(0f, 100f, 100f).WithScheduler(world).BindToText(label, "{0:0}");
            world.Tick(.1);
            Assert.That(label.text, Is.EqualTo("0"));
            // The value changes every tick, but "{0:0}" shows the same text.
            Assert.That(Rewrites(label), Is.False);
            world.Tick(1);
            Assert.That(label.text, Is.EqualTo("1"));
        }

        [Test]
        public void SkipsUnchangedStrings()
        {
            MotionTextSettings.SkipUnchangedText = true;
            var label = new Label();
            MMotion.String.Create32Bytes("", "ABCD", 4f).WithScheduler(world).BindToText(label);
            world.Tick(1.05);
            Assert.That(label.text, Is.EqualTo("A"));
            Assert.That(Rewrites(label), Is.False);
            world.Tick(1);
            Assert.That(label.text, Is.EqualTo("AB"));
        }

        [Test]
        public void SettingAppliesToNewBindings()
        {
            var label = new Label();
            MMotion.Create(0, 10, 10f).WithScheduler(world).BindToText(label);
            MotionTextSettings.SkipUnchangedText = true;
            world.Tick(.1);
            Assert.That(Rewrites(label), Is.True);
        }

        [Test]
        public void FloatsCompareByBits()
        {
            Assert.That(TextBinding.Same(0f, -0f), Is.False);
            Assert.That(TextBinding.Same(float.NaN, float.NaN), Is.True);
            Assert.That(TextBinding.Same(1.5f, 1.5f), Is.True);
        }
    }
}
