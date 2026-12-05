using System;
using System.Text;
using Unity.Collections;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace MeatMotion.Editor
{
    static class SettingsFields
    {
        internal static Foldout Root(SerializedProperty property)
        {
            var foldout = new Foldout { text = property.displayName, value = property.isExpanded };
            foldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target == foldout) property.isExpanded = evt.newValue;
            });
            return foldout;
        }

        internal static void ShowWhen(VisualElement field, SerializedProperty mode, int value)
        {
            void Update(SerializedProperty p) =>
                field.style.display = p.hasMultipleDifferentValues || p.enumValueIndex == value ? DisplayStyle.Flex : DisplayStyle.None;
            Update(mode);
            field.TrackPropertyValue(mode, Update);
        }

        internal static VisualElement Value(SerializedProperty property)
        {
            switch (property.type)
            {
                case nameof(FixedString32Bytes): return Text(property, FixedString32Bytes.UTF8MaxLengthInBytes, s => new FixedString32Bytes(s));
                case nameof(FixedString64Bytes): return Text(property, FixedString64Bytes.UTF8MaxLengthInBytes, s => new FixedString64Bytes(s));
                case nameof(FixedString128Bytes): return Text(property, FixedString128Bytes.UTF8MaxLengthInBytes, s => new FixedString128Bytes(s));
                case nameof(FixedString512Bytes): return Text(property, FixedString512Bytes.UTF8MaxLengthInBytes, s => new FixedString512Bytes(s));
                case nameof(FixedString4096Bytes): return Text(property, FixedString4096Bytes.UTF8MaxLengthInBytes, s => new FixedString4096Bytes(s));
                default: return new PropertyField(property);
            }
        }

        static TextField Text(SerializedProperty property, int capacity, Func<string, object> fromString)
        {
            var field = new TextField(property.displayName) { isDelayed = true, name = property.name };
            void Refresh(SerializedProperty p)
            {
                field.SetValueWithoutNotify(p.boxedValue.ToString());
                field.showMixedValue = p.hasMultipleDifferentValues;
            }
            Refresh(property);
            field.TrackPropertyValue(property, Refresh);
            field.RegisterValueChangedCallback(evt =>
            {
                string text = evt.newValue ?? "";
                if (Encoding.UTF8.GetByteCount(text) > capacity)
                {
                    var encoder = Encoding.UTF8.GetEncoder();
                    encoder.Convert(text.ToCharArray(), 0, text.Length, new byte[capacity], 0, capacity, true,
                        out int chars, out _, out _);
                    text = text.Substring(0, chars);
                }
                property.boxedValue = fromString(text);
                property.serializedObject.ApplyModifiedProperties();
                Refresh(property);
            });
            return field;
        }
    }

    [CustomPropertyDrawer(typeof(SerializableMotionSettings<,>))]
    public class SerializableMotionSettingsDrawer : PropertyDrawer
    {
        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var root = SettingsFields.Root(property);
            SerializedProperty Child(string name) => property.FindPropertyRelative(name);
            root.Add(SettingsFields.Value(Child("startValue")));
            root.Add(SettingsFields.Value(Child("endValue")));
            root.Add(new PropertyField(Child("duration")));
            var ease = Child("ease");
            root.Add(new PropertyField(ease));
            var curve = new PropertyField(Child("customEaseCurve"));
            SettingsFields.ShowWhen(curve, ease, (int)Ease.CustomAnimationCurve);
            root.Add(curve);
            foreach (var name in new[] { "delay", "delayType", "loops", "loopType" }) root.Add(new PropertyField(Child(name)));
            var options = Child("options");
            if (options.hasVisibleChildren) root.Add(new PropertyField(options));
            var more = new Foldout { text = "Additional Settings" };
            more.BindProperty(Child("additionalSettings"));
            foreach (var name in new[] { "cancelOnError", "skipValuesDuringDelay", "immediateBind" }) more.Add(new PropertyField(Child(name)));
            more.Add(new PropertyField(Child("schedulerType"), "Scheduler"));
            root.Add(more);
            return root;
        }
    }

    [CustomPropertyDrawer(typeof(StringOptions))]
    public sealed class StringOptionsDrawer : PropertyDrawer
    {
        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var root = SettingsFields.Root(property);
            var mode = property.FindPropertyRelative("ScrambleMode");
            root.Add(new PropertyField(mode));
            var chars = SettingsFields.Value(property.FindPropertyRelative("CustomScrambleChars"));
            SettingsFields.ShowWhen(chars, mode, (int)ScrambleMode.Custom);
            root.Add(chars);
            root.Add(new PropertyField(property.FindPropertyRelative("RichTextEnabled")));
            root.Add(new PropertyField(property.FindPropertyRelative("RandomSeed")));
            return root;
        }
    }
}
