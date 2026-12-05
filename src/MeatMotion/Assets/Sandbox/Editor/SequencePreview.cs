using MeatMotion;
using UnityEditor;
using UnityEngine;

public sealed class SequencePreview : EditorWindow
{
    MotionWorld world;
    MotionHandle sequence;
    float x, alpha, scale;
    double duration, cursor, lastUpdate;
    bool playing;

    [MenuItem("Tools/MeatMotion/Sequence Preview")]
    public static void Open()
    {
        var window = GetWindow<SequencePreview>("Sequence Preview");
        window.minSize = new Vector2(460, 315);
        window.Show();
        window.PlayFromStart();
    }

    void OnEnable()
    {
        Build();
        EditorApplication.update += Advance;
    }

    void OnDisable()
    {
        EditorApplication.update -= Advance;
        world?.Dispose();
    }

    void Build()
    {
        world?.Dispose();
        world = new MotionWorld();
        var travel = MMotion.Create(0f, 1, 1).WithScheduler(world).WithEase(Easing.OutQuad).Bind(v => x = v);
        var fade = MMotion.Create(0.2f, 1, 0.6f).WithScheduler(world).Bind(v => alpha = v);
        var shrink = MMotion.Create(1f, 0.4f, 0.75f).WithScheduler(world).Bind(v => scale = v);
        var back = MMotion.Create(1f, 0, 1).WithScheduler(world).Bind(v => x = v);
        sequence = MSequence.Create().Append(travel).Join(fade).Insert(0.75, shrink)
            .AppendInterval(0.5f).Append(back).Run();
        duration = sequence.TotalDuration;
        Seek(0);
    }

    void Seek(double time)
    {
        if (!sequence.IsActive()) Build();
        cursor = System.Math.Clamp(time, 0, duration);
        sequence.Time = cursor;
        Repaint();
    }

    void PlayFromStart()
    {
        Seek(0);
        playing = true;
        lastUpdate = EditorApplication.timeSinceStartup;
    }

    void Advance()
    {
        if (!playing) return;
        double now = EditorApplication.timeSinceStartup;
        Seek(cursor + now - lastUpdate);
        lastUpdate = now;
        if (cursor >= duration) playing = false;
    }

    void OnGUI()
    {
        EditorGUILayout.Space();
        var stage = GUILayoutUtility.GetRect(1, 80, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(stage, new Color(0.10f, 0.13f, 0.17f));
        float size = 36 * scale;
        Vector2 center = new Vector2(Mathf.Lerp(stage.x + 26, stage.xMax - 26, x), stage.center.y);
        EditorGUI.DrawRect(new Rect(center.x - size / 2, center.y - size / 2, size, size),
            new Color(0.28f * alpha, 0.80f * alpha, 0.91f * alpha));

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(playing ? "Pause" : "Play", GUILayout.Width(60)))
            {
                if (!playing && cursor >= duration) Seek(0);
                playing = !playing;
                lastUpdate = EditorApplication.timeSinceStartup;
            }
            if (GUILayout.Button("Replay", GUILayout.Width(60))) PlayFromStart();
            GUILayout.FlexibleSpace();
            GUILayout.Label($"{cursor:F2} / {duration:F2} s");
        }

        EditorGUI.BeginChangeCheck();
        float time = GUILayout.HorizontalSlider((float)cursor, 0, (float)duration);
        if (EditorGUI.EndChangeCheck()) { playing = false; Seek(time); }
        Track("Append · move", 0, 1);
        Track("Join · fade", 0, 0.6f);
        Track("Insert · scale", 0.75f, 0.75f);
        Track("AppendInterval", 1, 0.5f);
        Track("Append · return", 1.5f, 1);
    }

    void Track(string label, float start, float seconds)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label(label, GUILayout.Width(110));
            var rect = GUILayoutUtility.GetRect(1, 18, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(rect, new Color(0.16f, 0.19f, 0.22f));
            float unit = rect.width / (float)duration;
            EditorGUI.DrawRect(new Rect(rect.x + start * unit, rect.y + 4, seconds * unit, 10),
                new Color(0.26f, 0.57f, 0.62f));
            EditorGUI.DrawRect(new Rect(rect.x + (float)cursor * unit - 1, rect.y, 2, rect.height), Color.white);
        }
    }
}
