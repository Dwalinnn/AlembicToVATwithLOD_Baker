using System.Linq;
using UnityEngine;

[ExecuteAlways]
public class VATLODTimeDriver : MonoBehaviour
{
    [Header("Target")]
    public LODGroup targetGroup;

    [Header("Playback")]
    public float fps = 24f;
    public bool play = true;
    public bool loop = true;
    public bool useUnscaledTime = false;
    public float timeOffsetSeconds = 0f;

    [Header("Shader property names")]
    public string frameCountProp = "_FrameCount";
    public string timePositionProp = "_TimePosition";
    public bool alsoSetDiscreteFrame = false;
    public string frameIndexProp = "_Frame";

#if UNITY_EDITOR
    [Header("Editor Scrub (optional)")]
    public bool useEditorScrub = false;
    [Range(0f, 1f)] public float editorScrub01 = 0f;
#endif

    Renderer[] _renderers;
    MaterialPropertyBlock _mpb;
    float _accum;
    int _cachedFrameCount;

    void EnsureMPB()
    {
        if (_mpb == null) _mpb = new MaterialPropertyBlock();
    }

    void OnEnable()
    {
        if (!targetGroup) targetGroup = GetComponent<LODGroup>();
        CacheRenderers();
        EnsureMPB();

        if (targetGroup)
        {
            targetGroup.fadeMode = LODFadeMode.CrossFade;
#if UNITY_2022_2_OR_NEWER
            targetGroup.animateCrossFading = true;
#endif
        }

        _cachedFrameCount = ReadFrameCountFromFirstMaterial();
        ResetTime();

        int frames = (_cachedFrameCount > 0) ? _cachedFrameCount : Mathf.Max(1, Mathf.RoundToInt(fps));
        float t = 0f;
#if UNITY_EDITOR
        if (useEditorScrub) t = Mathf.Clamp01(editorScrub01);
#endif
        PushToRenderers(frames, t);
    }

    void ResetTime() => _accum = Mathf.Max(0f, timeOffsetSeconds);

    void CacheRenderers()
    {
        if (targetGroup)
            _renderers = targetGroup.GetLODs().SelectMany(l => l.renderers).Where(r => r).ToArray();
        else
            _renderers = GetComponentsInChildren<Renderer>(true);
    }

    int ReadFrameCountFromFirstMaterial()
    {
        if (_renderers == null || _renderers.Length == 0) return 0;
        var mat = _renderers[0].sharedMaterial;
        if (!mat) return 0;
        if (!string.IsNullOrEmpty(frameCountProp) && mat.HasProperty(frameCountProp))
            return Mathf.Max(1, Mathf.RoundToInt(mat.GetFloat(frameCountProp)));
        return 0;
    }

    void Update()
    {
        float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        if (!Application.isPlaying) dt = 0f;

        int frames = (_cachedFrameCount > 0) ? _cachedFrameCount : Mathf.Max(1, Mathf.RoundToInt(fps));
        float t = ComputeT(dt, frames);
        PushToRenderers(frames, t);
    }

    float ComputeT(float dt, int frames)
    {
#if UNITY_EDITOR
        if (useEditorScrub) return Mathf.Clamp01(editorScrub01);
#endif
        if (Application.isPlaying)
        {
            if (play) _accum += dt;
            float totalSeconds = frames / Mathf.Max(1e-4f, fps);
            float t = totalSeconds > 0f ? (_accum / totalSeconds) : 0f;
            return loop ? (t - Mathf.Floor(t)) : Mathf.Clamp01(t);
        }
        return 0f;
    }

    public void PushToRenderers(int frames, float t01)
    {
        if (_renderers == null) CacheRenderers();
        if (_renderers == null || _renderers.Length == 0) return;
        EnsureMPB();

        float fReal = t01 * frames;
        float fIdx = Mathf.Clamp(fReal, 0f, frames - 1f);

        foreach (var r in _renderers)
        {
            if (!r) continue;

            r.GetPropertyBlock(_mpb);

            if (!string.IsNullOrEmpty(frameCountProp))
                _mpb.SetFloat(frameCountProp, frames);

            if (!string.IsNullOrEmpty(timePositionProp))
                _mpb.SetFloat(timePositionProp, t01);

            if (alsoSetDiscreteFrame && !string.IsNullOrEmpty(frameIndexProp))
                _mpb.SetFloat(frameIndexProp, fIdx);

            r.SetPropertyBlock(_mpb);
        }
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        CacheRenderers();
        EnsureMPB();
        _cachedFrameCount = ReadFrameCountFromFirstMaterial();
        int frames = (_cachedFrameCount > 0) ? _cachedFrameCount : Mathf.Max(1, Mathf.RoundToInt(fps));
        float t = useEditorScrub ? Mathf.Clamp01(editorScrub01) : 0f;
        PushToRenderers(frames, t);
    }
#endif
}
