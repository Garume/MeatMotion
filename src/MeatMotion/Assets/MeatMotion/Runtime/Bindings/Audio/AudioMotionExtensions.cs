#if MEATMOTION_AUDIO
using UnityEngine;
using UnityEngine.Audio;

namespace MeatMotion.Extensions
{
    public static class AudioMotionExtensions
    {
        public static MotionHandle BindToVolume(this FloatMotionBuilder builder, AudioSource audioSource)
            => builder.Bind(BindingTarget.Require(audioSource, nameof(audioSource)), static (v, target) => target.volume = v);

        public static MotionHandle BindToVolume<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, AudioSource audioSource)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(audioSource, nameof(audioSource)), static (v, target) => target.volume = v);

        public static MotionHandle BindToPitch(this FloatMotionBuilder builder, AudioSource audioSource)
            => builder.Bind(BindingTarget.Require(audioSource, nameof(audioSource)), static (v, target) => target.pitch = v);

        public static MotionHandle BindToPitch<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, AudioSource audioSource)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(audioSource, nameof(audioSource)), static (v, target) => target.pitch = v);

        public static MotionHandle BindToAudioMixerFloat(this FloatMotionBuilder builder, AudioMixer audioMixer, string name)
            => builder.Bind(BindingTarget.Require(audioMixer, nameof(audioMixer)), name, static (v, mixer, property) => mixer.SetFloat(property, v));

        public static MotionHandle BindToAudioMixerFloat<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, AudioMixer audioMixer, string name)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(audioMixer, nameof(audioMixer)), name, static (v, mixer, property) => mixer.SetFloat(property, v));
    }
}
#endif
