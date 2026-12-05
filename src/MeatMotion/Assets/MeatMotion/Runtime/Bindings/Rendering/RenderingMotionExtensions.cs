using System;
using UnityEngine;

namespace MeatMotion.Extensions
{
    internal static class BindingTarget
    {
        internal static T Require<T>(T target, string name) where T : UnityEngine.Object
            => target ? target : throw new ArgumentNullException(name);
    }

    public static class CameraMotionExtensions
    {
        public static MotionHandle BindToAspect(this FloatMotionBuilder builder, Camera camera)
            => builder.Bind(BindingTarget.Require(camera, nameof(camera)), static (v, target) => target.aspect = v);

        public static MotionHandle BindToAspect<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Camera camera)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(camera, nameof(camera)), static (v, target) => target.aspect = v);

        public static MotionHandle BindToNearClipPlane(this FloatMotionBuilder builder, Camera camera)
            => builder.Bind(BindingTarget.Require(camera, nameof(camera)), static (v, target) => target.nearClipPlane = v);

        public static MotionHandle BindToNearClipPlane<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Camera camera)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(camera, nameof(camera)), static (v, target) => target.nearClipPlane = v);

        public static MotionHandle BindToFarClipPlane(this FloatMotionBuilder builder, Camera camera)
            => builder.Bind(BindingTarget.Require(camera, nameof(camera)), static (v, target) => target.farClipPlane = v);

        public static MotionHandle BindToFarClipPlane<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Camera camera)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(camera, nameof(camera)), static (v, target) => target.farClipPlane = v);

        public static MotionHandle BindToFieldOfView(this FloatMotionBuilder builder, Camera camera)
            => builder.Bind(BindingTarget.Require(camera, nameof(camera)), static (v, target) => target.fieldOfView = v);

        public static MotionHandle BindToFieldOfView<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Camera camera)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(camera, nameof(camera)), static (v, target) => target.fieldOfView = v);

        public static MotionHandle BindToOrthographicSize(this FloatMotionBuilder builder, Camera camera)
            => builder.Bind(BindingTarget.Require(camera, nameof(camera)), static (v, target) => target.orthographicSize = v);

        public static MotionHandle BindToOrthographicSize<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Camera camera)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(camera, nameof(camera)), static (v, target) => target.orthographicSize = v);

        public static MotionHandle BindToRect<TOptions, TAdapter>(this MotionBuilder<Rect, TOptions, TAdapter> builder, Camera camera)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Rect, TOptions>
            => builder.Bind(BindingTarget.Require(camera, nameof(camera)), static (v, target) => target.rect = v);

        public static MotionHandle BindToPixelRect<TOptions, TAdapter>(this MotionBuilder<Rect, TOptions, TAdapter> builder, Camera camera)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Rect, TOptions>
            => builder.Bind(BindingTarget.Require(camera, nameof(camera)), static (v, target) => target.pixelRect = v);

        public static MotionHandle BindToBackgroundColor<TOptions, TAdapter>(this MotionBuilder<Color, TOptions, TAdapter> builder, Camera camera)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Color, TOptions>
            => builder.Bind(BindingTarget.Require(camera, nameof(camera)), static (v, target) => target.backgroundColor = v);
    }

    public static class SpriteRendererMotionExtensions
    {
        public static MotionHandle BindToColor<TOptions, TAdapter>(this MotionBuilder<Color, TOptions, TAdapter> builder, SpriteRenderer spriteRenderer)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Color, TOptions>
            => builder.Bind(BindingTarget.Require(spriteRenderer, nameof(spriteRenderer)), static (v, target) => target.color = v);

        public static MotionHandle BindToColorR(this FloatMotionBuilder builder, SpriteRenderer spriteRenderer)
            => builder.AsMotionBuilder().BindToColorR(spriteRenderer);

        public static MotionHandle BindToColorR<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, SpriteRenderer spriteRenderer)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(spriteRenderer, nameof(spriteRenderer)), static (v, target) =>
            {
                var color = target.color;
                color.r = v;
                target.color = color;
            });

        public static MotionHandle BindToColorG(this FloatMotionBuilder builder, SpriteRenderer spriteRenderer)
            => builder.AsMotionBuilder().BindToColorG(spriteRenderer);

        public static MotionHandle BindToColorG<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, SpriteRenderer spriteRenderer)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(spriteRenderer, nameof(spriteRenderer)), static (v, target) =>
            {
                var color = target.color;
                color.g = v;
                target.color = color;
            });

        public static MotionHandle BindToColorB(this FloatMotionBuilder builder, SpriteRenderer spriteRenderer)
            => builder.AsMotionBuilder().BindToColorB(spriteRenderer);

        public static MotionHandle BindToColorB<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, SpriteRenderer spriteRenderer)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(spriteRenderer, nameof(spriteRenderer)), static (v, target) =>
            {
                var color = target.color;
                color.b = v;
                target.color = color;
            });

        public static MotionHandle BindToColorA(this FloatMotionBuilder builder, SpriteRenderer spriteRenderer)
            => builder.AsMotionBuilder().BindToColorA(spriteRenderer);

        public static MotionHandle BindToColorA<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, SpriteRenderer spriteRenderer)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(BindingTarget.Require(spriteRenderer, nameof(spriteRenderer)), static (v, target) =>
            {
                var color = target.color;
                color.a = v;
                target.color = color;
            });
    }

    public static class MaterialMotionExtensions
    {
        public static MotionHandle BindToMaterialFloat(this FloatMotionBuilder builder, Material material, string name)
            => builder.BindToMaterialFloat(material, Shader.PropertyToID(name));

        public static MotionHandle BindToMaterialFloat<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Material material, string name)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindToMaterialFloat(material, Shader.PropertyToID(name));

        public static MotionHandle BindToMaterialFloat(this FloatMotionBuilder builder, Material material, int nameID)
            => builder.AsMotionBuilder().BindToMaterialFloat(material, nameID);

        public static MotionHandle BindToMaterialFloat<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Material material, int nameID)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.BindValueState((Material: BindingTarget.Require(material, nameof(material)), Property: nameID),
                static (v, state) => state.Material.SetFloat(state.Property, v));

        public static MotionHandle BindToMaterialInt<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, Material material, string name)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => builder.BindToMaterialInt(material, Shader.PropertyToID(name));

        public static MotionHandle BindToMaterialInt<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, Material material, int nameID)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => builder.BindValueState((Material: BindingTarget.Require(material, nameof(material)), Property: nameID),
                static (v, state) => state.Material.SetInteger(state.Property, v));

        public static MotionHandle BindToMaterialColor<TOptions, TAdapter>(this MotionBuilder<Color, TOptions, TAdapter> builder, Material material, string name)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Color, TOptions>
            => builder.BindToMaterialColor(material, Shader.PropertyToID(name));

        public static MotionHandle BindToMaterialColor<TOptions, TAdapter>(this MotionBuilder<Color, TOptions, TAdapter> builder, Material material, int nameID)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Color, TOptions>
            => builder.BindValueState((Material: BindingTarget.Require(material, nameof(material)), Property: nameID),
                static (v, state) => state.Material.SetColor(state.Property, v));
    }
}
