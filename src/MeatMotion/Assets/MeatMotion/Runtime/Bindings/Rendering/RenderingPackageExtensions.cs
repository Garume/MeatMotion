using UnityEngine;

namespace MeatMotion.Extensions
{
#if MEATMOTION_VOLUMES
    public static class VolumeMotionExtensions
    {
        public static MotionHandle BindToWeight(this FloatMotionBuilder builder, UnityEngine.Rendering.Volume volume)
            => builder.Bind(BindingTarget.Require(volume, nameof(volume)), static (value, target) => target.weight = value);

        public static MotionHandle BindToWeight<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, UnityEngine.Rendering.Volume volume)
            where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(volume, nameof(volume)), static (value, target) => target.weight = value);
    }
#endif

#if MEATMOTION_VFX
    public static class VisualEffectMotionExtensions
    {
        public static MotionHandle BindToVisualEffectFloat(this FloatMotionBuilder builder, UnityEngine.VFX.VisualEffect visualEffect, string name)
            => builder.BindToVisualEffectFloat(visualEffect, Shader.PropertyToID(name));

        public static MotionHandle BindToVisualEffectFloat<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, UnityEngine.VFX.VisualEffect visualEffect, string name)
            where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindToVisualEffectFloat(visualEffect, Shader.PropertyToID(name));

        public static MotionHandle BindToVisualEffectFloat(this FloatMotionBuilder builder, UnityEngine.VFX.VisualEffect visualEffect, int nameID)
            => builder.AsMotionBuilder().BindToVisualEffectFloat(visualEffect, nameID);

        public static MotionHandle BindToVisualEffectFloat<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, UnityEngine.VFX.VisualEffect visualEffect, int nameID)
            where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindValueState((Effect: BindingTarget.Require(visualEffect, nameof(visualEffect)), Id: nameID),
                static (value, target) => target.Effect.SetFloat(target.Id, value));

        public static MotionHandle BindToVisualEffectInt<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, UnityEngine.VFX.VisualEffect visualEffect, string name)
            where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => builder.BindToVisualEffectInt(visualEffect, Shader.PropertyToID(name));

        public static MotionHandle BindToVisualEffectInt<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, UnityEngine.VFX.VisualEffect visualEffect, int nameID)
            where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => builder.BindValueState((Effect: BindingTarget.Require(visualEffect, nameof(visualEffect)), Id: nameID),
                static (value, target) => target.Effect.SetInt(target.Id, value));

        public static MotionHandle BindToVisualEffectVector2<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, UnityEngine.VFX.VisualEffect visualEffect, string name)
            where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.BindToVisualEffectVector2(visualEffect, Shader.PropertyToID(name));

        public static MotionHandle BindToVisualEffectVector2<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, UnityEngine.VFX.VisualEffect visualEffect, int nameID)
            where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.BindValueState((Effect: BindingTarget.Require(visualEffect, nameof(visualEffect)), Id: nameID),
                static (value, target) => target.Effect.SetVector2(target.Id, value));

        public static MotionHandle BindToVisualEffectVector3<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, UnityEngine.VFX.VisualEffect visualEffect, string name)
            where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.BindToVisualEffectVector3(visualEffect, Shader.PropertyToID(name));

        public static MotionHandle BindToVisualEffectVector3<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, UnityEngine.VFX.VisualEffect visualEffect, int nameID)
            where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.BindValueState((Effect: BindingTarget.Require(visualEffect, nameof(visualEffect)), Id: nameID),
                static (value, target) => target.Effect.SetVector3(target.Id, value));

        public static MotionHandle BindToVisualEffectVector4<TOptions, TAdapter>(this MotionBuilder<Vector4, TOptions, TAdapter> builder, UnityEngine.VFX.VisualEffect visualEffect, string name)
            where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<Vector4, TOptions>
            => builder.BindToVisualEffectVector4(visualEffect, Shader.PropertyToID(name));

        public static MotionHandle BindToVisualEffectVector4<TOptions, TAdapter>(this MotionBuilder<Vector4, TOptions, TAdapter> builder, UnityEngine.VFX.VisualEffect visualEffect, int nameID)
            where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<Vector4, TOptions>
            => builder.BindValueState((Effect: BindingTarget.Require(visualEffect, nameof(visualEffect)), Id: nameID),
                static (value, target) => target.Effect.SetVector4(target.Id, value));
    }
#endif
}
