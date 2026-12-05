using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MeatMotion.Editor
{
    public class MotionDebuggerWindow : EditorWindow
    {
        const string EnableKey = "MeatMotion.Debugger.Enabled", StackKey = "MeatMotion.Debugger.StackTrace";
        readonly List<MotionDebugger.TrackingState> rows = new List<MotionDebugger.TrackingState>();
        MotionDebugger.TrackingState selected;
        string filter = "";
        Vector2 listScroll, detailsScroll;

        [MenuItem("Window/MeatMotion Debugger")]
        public static void OpenWindow() => GetWindow<MotionDebuggerWindow>("MeatMotion Debugger").Show();

        void OnEnable()
        {
            MotionDebugger.Enabled = EditorPrefs.GetBool(EnableKey, MotionDebugger.Enabled);
            MotionDebugger.EnableStackTrace = EditorPrefs.GetBool(StackKey, MotionDebugger.EnableStackTrace);
        }

        void OnInspectorUpdate() => Repaint();

        void OnGUI()
        {
            using (new GUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                Preference("Track motions", EnableKey, ref MotionDebugger.Enabled);
                Preference("Capture stack", StackKey, ref MotionDebugger.EnableStackTrace);
                if (GUILayout.Button("Clear", EditorStyles.toolbarButton)) MotionDebugger.Clear();
                filter = EditorGUILayout.TextField(filter, EditorStyles.toolbarSearchField);
            }
            if (Event.current.type == EventType.Layout) CollectRows();
            EditorGUILayout.LabelField($"Motions ({rows.Count})", EditorStyles.boldLabel);
            Rect area = GUILayoutUtility.GetRect(0, 0, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            const float height = 20;
            var content = new Rect(0, 0, Mathf.Max(1, area.width - 18), rows.Count * height);
            listScroll = GUI.BeginScrollView(area, listScroll, content);
            int first = Mathf.Max(0, Mathf.FloorToInt(listScroll.y / height));
            int end = Mathf.Min(rows.Count, first + Mathf.CeilToInt(area.height / height) + 1);
            for (int i = first; i < end; i++)
            {
                var item = rows[i];
                if (!item.Handle.IsActive()) continue;
                var rect = new Rect(0, i * height, content.width, height);
                if (GUI.Toggle(rect, item == selected, $"{item.Handle.GetDebugName()}    {item.ValueType.Name}", "Button"))
                    selected = item;
            }
            GUI.EndScrollView();

            using var details = new EditorGUILayout.ScrollViewScope(detailsScroll, GUILayout.Height(Mathf.Min(210, position.height * .38f)));
            detailsScroll = details.scrollPosition;
            if (selected == null || !selected.Handle.IsActive()) return;
            EditorGUILayout.LabelField(selected.Handle.GetDebugName(), EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Value / Options / Adapter", $"{selected.ValueType.Name} / {selected.OptionsType.Name} / {selected.AdapterType.Name}");
            EditorGUILayout.LabelField("Scheduler", selected.Scheduler?.ToString() ?? "Default");
            EditorGUILayout.LabelField("Time", $"{selected.Handle.Time:G4} / {selected.Handle.TotalDuration:G4} s");
            if (selected.StackTrace == null) return;
            foreach (var frame in selected.StackTrace.GetFrames() ?? Array.Empty<System.Diagnostics.StackFrame>())
            {
                var method = frame.GetMethod();
                string path = frame.GetFileName();
                int line = frame.GetFileLineNumber();
                string description = $"{method?.DeclaringType?.Name}.{method?.Name}";
                if (string.IsNullOrEmpty(path)) EditorGUILayout.LabelField(description);
                else if (GUILayout.Button($"{description}   {Path.GetFileName(path)}:{line}", EditorStyles.linkLabel))
                    UnityEditorInternal.InternalEditorUtility.OpenFileAtLineExternal(path, line);
            }
        }

        void CollectRows()
        {
            rows.Clear();
            var items = MotionDebugger.Items;
            bool found = false;
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (filter.Length != 0 && !Contains(item.ValueType.Name) && !Contains(item.AdapterType.Name) &&
                    !Contains(item.Handle.GetDebugName())) continue;
                rows.Add(item);
                found |= item == selected;
            }
            if (!found) selected = null;
        }

        bool Contains(string text) => text.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

        static void Preference(string label, string key, ref bool current)
        {
            bool value = GUILayout.Toggle(current, label, EditorStyles.toolbarButton);
            if (value == current) return;
            current = value;
            EditorPrefs.SetBool(key, value);
        }
    }
}
