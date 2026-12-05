#if MEATMOTION_TMP
using System;
using TMPro;
using UnityEngine;

namespace MeatMotion.Extensions
{
    public delegate void TMPCharacterMotionUpdateAction<T>(T value, int index, ref TMPMotionCharacter character);

    public struct TMPMotionCharacter
    {
        public Vector3 Position;
        public Vector3 Scale;
        public Quaternion Rotation;
        public Color Color;
    }

    public static partial class TextMeshProMotionExtensions
    {
        public static MotionHandle BindToTMPChar(this FloatMotionBuilder builder,
            TMP_Text text, int charIndex, TMPCharacterMotionUpdateAction<float> action)
            => builder.AsMotionBuilder().BindToTMPChar(text, charIndex, action);

        public static MotionHandle BindToTMPChar<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder,
            TMP_Text text, int charIndex, TMPCharacterMotionUpdateAction<TValue> action)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            => builder.BindCharacter(text, charIndex, false, action);

        static MotionHandle BindCharacter(this FloatMotionBuilder builder, TMP_Text text, int charIndex,
            bool positionOnly, TMPCharacterMotionUpdateAction<float> action)
            => builder.AsMotionBuilder().BindCharacter(text, charIndex, positionOnly, action);

        static MotionHandle BindCharacter<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder,
            TMP_Text text, int charIndex, bool positionOnly, TMPCharacterMotionUpdateAction<TValue> action)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        {
            UIBinding.Require(text, nameof(text));
            if (charIndex < 0) throw new ArgumentOutOfRangeException(nameof(charIndex));
            if (action == null) throw new ArgumentNullException(nameof(action));
            var binding = new CharacterBinding<TValue>(CharacterMesh.Acquire(text), charIndex, action, positionOnly);
            try
            {
                var handle = builder.Bind(binding, static (value, state) => state.Write(value));
                binding.Observe(handle);
                return handle;
            }
            catch
            {
                binding.Release();
                throw;
            }
        }

        public static MotionHandle BindToTMPCharColor<TOptions, TAdapter>(this MotionBuilder<Color, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Color, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (Color v, int _, ref TMPMotionCharacter c) => c.Color = v);

        public static MotionHandle BindToTMPCharColorR(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Color.r = v);

        public static MotionHandle BindToTMPCharColorR<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Color.r = v);

        public static MotionHandle BindToTMPCharColorG(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Color.g = v);

        public static MotionHandle BindToTMPCharColorG<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Color.g = v);

        public static MotionHandle BindToTMPCharColorB(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Color.b = v);

        public static MotionHandle BindToTMPCharColorB<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Color.b = v);

        public static MotionHandle BindToTMPCharColorA(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Color.a = v);

        public static MotionHandle BindToTMPCharColorA<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Color.a = v);

        public static MotionHandle BindToTMPCharPosition<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.BindCharacter(text, charIndex, true, static (Vector3 v, int _, ref TMPMotionCharacter c) => c.Position = v);

        public static MotionHandle BindToTMPCharPositionX(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.BindCharacter(text, charIndex, true, static (float v, int _, ref TMPMotionCharacter c) => c.Position.x = v);

        public static MotionHandle BindToTMPCharPositionX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindCharacter(text, charIndex, true, static (float v, int _, ref TMPMotionCharacter c) => c.Position.x = v);

        public static MotionHandle BindToTMPCharPositionY(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.BindCharacter(text, charIndex, true, static (float v, int _, ref TMPMotionCharacter c) => c.Position.y = v);

        public static MotionHandle BindToTMPCharPositionY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindCharacter(text, charIndex, true, static (float v, int _, ref TMPMotionCharacter c) => c.Position.y = v);

        public static MotionHandle BindToTMPCharPositionZ(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.BindCharacter(text, charIndex, true, static (float v, int _, ref TMPMotionCharacter c) => c.Position.z = v);

        public static MotionHandle BindToTMPCharPositionZ<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindCharacter(text, charIndex, true, static (float v, int _, ref TMPMotionCharacter c) => c.Position.z = v);

        public static MotionHandle BindToTMPCharPositionXY<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.BindCharacter(text, charIndex, true, static (Vector2 v, int _, ref TMPMotionCharacter c) =>
            {
                c.Position.x = v.x;
                c.Position.y = v.y;
            });

        public static MotionHandle BindToTMPCharPositionYZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.BindCharacter(text, charIndex, true, static (Vector2 v, int _, ref TMPMotionCharacter c) =>
            {
                c.Position.y = v.x;
                c.Position.z = v.y;
            });

        public static MotionHandle BindToTMPCharPositionXZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.BindCharacter(text, charIndex, true, static (Vector2 v, int _, ref TMPMotionCharacter c) =>
            {
                c.Position.x = v.x;
                c.Position.z = v.y;
            });

        public static MotionHandle BindToTMPCharRotation<TOptions, TAdapter>(this MotionBuilder<Quaternion, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Quaternion, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (Quaternion v, int _, ref TMPMotionCharacter c) => c.Rotation = v);

        public static MotionHandle BindToTMPCharEulerAngles<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (Vector3 v, int _, ref TMPMotionCharacter c) => c.Rotation = Quaternion.Euler(v));

        public static MotionHandle BindToTMPCharEulerAnglesX(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.AsMotionBuilder().BindToTMPCharEulerAnglesX(text, charIndex);

        public static MotionHandle BindToTMPCharEulerAnglesX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) =>
            {
                var euler = c.Rotation.eulerAngles;
                euler.x = v;
                c.Rotation = Quaternion.Euler(euler);
            });

        public static MotionHandle BindToTMPCharEulerAnglesY(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.AsMotionBuilder().BindToTMPCharEulerAnglesY(text, charIndex);

        public static MotionHandle BindToTMPCharEulerAnglesY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) =>
            {
                var euler = c.Rotation.eulerAngles;
                euler.y = v;
                c.Rotation = Quaternion.Euler(euler);
            });

        public static MotionHandle BindToTMPCharEulerAnglesZ(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.AsMotionBuilder().BindToTMPCharEulerAnglesZ(text, charIndex);

        public static MotionHandle BindToTMPCharEulerAnglesZ<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) =>
            {
                var euler = c.Rotation.eulerAngles;
                euler.z = v;
                c.Rotation = Quaternion.Euler(euler);
            });

        public static MotionHandle BindToTMPCharEulerAnglesXY<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (Vector2 v, int _, ref TMPMotionCharacter c) =>
            {
                var euler = c.Rotation.eulerAngles;
                euler.x = v.x;
                euler.y = v.y;
                c.Rotation = Quaternion.Euler(euler);
            });

        public static MotionHandle BindToTMPCharEulerAnglesYZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (Vector2 v, int _, ref TMPMotionCharacter c) =>
            {
                var euler = c.Rotation.eulerAngles;
                euler.y = v.x;
                euler.z = v.y;
                c.Rotation = Quaternion.Euler(euler);
            });

        public static MotionHandle BindToTMPCharEulerAnglesXZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (Vector2 v, int _, ref TMPMotionCharacter c) =>
            {
                var euler = c.Rotation.eulerAngles;
                euler.x = v.x;
                euler.z = v.y;
                c.Rotation = Quaternion.Euler(euler);
            });

        public static MotionHandle BindToTMPCharScale<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (Vector3 v, int _, ref TMPMotionCharacter c) => c.Scale = v);

        public static MotionHandle BindToTMPCharScaleX(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Scale.x = v);

        public static MotionHandle BindToTMPCharScaleX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Scale.x = v);

        public static MotionHandle BindToTMPCharScaleY(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Scale.y = v);

        public static MotionHandle BindToTMPCharScaleY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Scale.y = v);

        public static MotionHandle BindToTMPCharScaleZ(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Scale.z = v);

        public static MotionHandle BindToTMPCharScaleZ<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Scale.z = v);

        public static MotionHandle BindToTMPCharScaleXY<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (Vector2 v, int _, ref TMPMotionCharacter c) =>
            {
                c.Scale.x = v.x;
                c.Scale.y = v.y;
            });

        public static MotionHandle BindToTMPCharScaleYZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (Vector2 v, int _, ref TMPMotionCharacter c) =>
            {
                c.Scale.y = v.x;
                c.Scale.z = v.y;
            });

        public static MotionHandle BindToTMPCharScaleXZ<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (Vector2 v, int _, ref TMPMotionCharacter c) =>
            {
                c.Scale.x = v.x;
                c.Scale.z = v.y;
            });

        public static MotionHandle BindToTMPCharScaleXYZ(this FloatMotionBuilder builder, TMP_Text text, int charIndex)
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Scale = new Vector3(v, v, v));

        public static MotionHandle BindToTMPCharScaleXYZ<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, int charIndex)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindToTMPChar(text, charIndex, static (float v, int _, ref TMPMotionCharacter c) => c.Scale = new Vector3(v, v, v));
    }
}
#endif
