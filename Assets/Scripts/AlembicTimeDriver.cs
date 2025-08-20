using System;
using System.Reflection;
using UnityEngine;

[ExecuteAlways]
public class AlembicTimeDriver : MonoBehaviour
{
    [Header("Target")]
    public Component alembicPlayer;

    [Header("Playback")]
    public float startTime = 0f;
    public float endTime = 4f;
    public float fps = 24f;
    public bool play = true;
    public bool loop = true;
    public bool useUnscaledTime = false;
    public float timeOffsetSeconds = 0f;

#if UNITY_EDITOR
    [Header("Editor Scrub")]
    public bool useEditorScrub = false;
    [Range(0f, 1f)] public float editorScrub01 = 0f;
#endif

    float _accum;

    void OnEnable()
    {
        if (!alembicPlayer) alembicPlayer = GetComponent("AlembicStreamPlayer");
        ResetTime();
        Push(0f);
    }

    void ResetTime() => _accum = Mathf.Max(0f, timeOffsetSeconds);

    void Update()
    {
        float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        if (!Application.isPlaying) dt = 0f;
        Push(dt);
    }

    void Push(float dt)
    {
        if (!alembicPlayer) return;

        float duration = Mathf.Max(1e-4f, endTime - startTime);
        float frames = Mathf.Max(1f, Mathf.Round(duration * Mathf.Max(1f, fps)) + 1f);

        float t01;
#if UNITY_EDITOR
        if (useEditorScrub) t01 = Mathf.Clamp01(editorScrub01);
        else
#endif
        {
            if (play) _accum += dt;
            float total = frames / Mathf.Max(1e-4f, fps);
            t01 = total > 0f ? (_accum / total) : 0f;
            t01 = loop ? t01 - Mathf.Floor(t01) : Mathf.Clamp01(t01);
        }

        float t = startTime + t01 * duration;
        SetAlembicTime(alembicPlayer, t);
    }

    static void SetAlembicTime(Component comp, float value)
    {
        if (!comp) return;
        var tp = comp.GetType();


        var prop = tp.GetProperty("currentTime", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
               ?? tp.GetProperty("Time", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
               ?? tp.GetProperty("CurrentTime", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (prop != null && prop.CanWrite)
        {
            prop.SetValue(comp, value);
            return;
        }


        var field = tp.GetField("currentTime", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                 ?? tp.GetField("Time", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                 ?? tp.GetField("CurrentTime", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field != null)
        {
            field.SetValue(comp, value);
        }
    }

#if UNITY_EDITOR
    void OnValidate() { Push(0f); }
#endif
}
