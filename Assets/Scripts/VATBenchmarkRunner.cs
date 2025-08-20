using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using Unity.Profiling;

public class VATBenchmarkRunner : MonoBehaviour
{
    [Header("Run Control")]
    public bool autoRunOnPlay = true;

    [Header("Scene Setup")]
    public Camera targetCamera;
    public Transform cameraRig;
    public Transform lookAt;

    [Header("Variants")]
    public GameObject alembicRoot; 
    public GameObject baselineRoot;
    public GameObject lodRoot;

    [Header("Timing / Path")]
    public float[] distances = new float[] { 2, 5, 10, 20, 40 };
    public float secondsPerStop = 3f;
    public float syncFps = 24f;
    public bool loopAnimation = true;

    [Header("Output")]
    public string exportFolder = "Assets/Export/Resultdata/";
    public string csvName = "VAT_Benchmark.csv";


    ProfilerRecorder _gpuFrameTime, _drawCalls, _batches, _setPass, _triangles, _vertices, _texMem, _gfxMem;
    StringBuilder _csv;
    bool _running;

    Transform _autoFocus;
    Vector3 _orbitDir;

    void OnEnable()
    {
        Directory.CreateDirectory(exportFolder);
        StartRecorders();
        _csv = new StringBuilder();
        _csv.AppendLine("Variant,Distance_m,Frame,CPU_ms,GPU_ms,DrawCalls,Batches,SetPass,Triangles,Vertices,TexMem_MB,GfxMem_MB");
    }

    void Start()
    {
        if (autoRunOnPlay) Run();
    }

    void OnDisable() { StopRecorders(); }

    [ContextMenu("Run Benchmark")]
    public void Run()
    {
        if (_running) return;
        StartCoroutine(RunRoutine());
    }

    System.Collections.IEnumerator RunRoutine()
    {
        _running = true;
        string path = Path.Combine(exportFolder, csvName);

        try
        {
            SyncDrivers();

            if (alembicRoot) yield return RunVariant("Alembic", alembicRoot, new[] { baselineRoot, lodRoot });
            if (baselineRoot) yield return RunVariant("Baseline", baselineRoot, new[] { alembicRoot, lodRoot });
            if (lodRoot) yield return RunVariant("LOD", lodRoot, new[] { alembicRoot, baselineRoot });
        }
        finally
        {
            Directory.CreateDirectory(exportFolder);
            File.WriteAllText(path, _csv.ToString(), Encoding.UTF8);
            Debug.Log($"Benchmark CSV écrit : {path}");
            _running = false;
        }
    }

    void SyncDrivers()
    {
        foreach (var d in FindObjectsOfType<VATLODTimeDriver>(true))
        {
            d.fps = syncFps;
            d.loop = loopAnimation;
#if UNITY_EDITOR
            d.useEditorScrub = false;
#endif
        }
        foreach (var a in FindObjectsOfType<AlembicTimeDriver>(true))
        {
            a.fps = syncFps;
            a.loop = loopAnimation;
#if UNITY_EDITOR
            a.useEditorScrub = false;
#endif
        }
    }

    System.Collections.IEnumerator RunVariant(string label, GameObject activeRoot, GameObject[] toDisable)
    {
        if (activeRoot) activeRoot.SetActive(true);
        foreach (var go in toDisable) if (go) go.SetActive(false);

        yield return null;

        var focus = lookAt ? lookAt : GetOrMakeAutoFocus();
        Bounds b = ComputeBoundsOfActive();
        focus.position = b.center;
        PrepareOrbitDirection(focus);

        for (int i = 0; i < distances.Length; i++)
        {
            SetCameraDistance(distances[i], focus);
            yield return CollectForSeconds(label, distances[i], secondsPerStop);
        }
    }



    void PrepareOrbitDirection(Transform focus)
    {
        var t = cameraRig ? cameraRig : targetCamera ? targetCamera.transform : transform;
        Vector3 dir = t.position - focus.position;
        if (dir.sqrMagnitude < 1e-6f)
            dir = (focus.forward.sqrMagnitude > 1e-6f ? -focus.forward : Vector3.back);
        _orbitDir = dir.normalized;
    }

    void SetCameraDistance(float d, Transform focus)
    {
        if (!targetCamera) targetCamera = Camera.main;
        var t = cameraRig ? cameraRig : targetCamera.transform;

        t.position = focus.position + _orbitDir * d;
        t.LookAt(focus.position, Vector3.up);
    }

    Transform GetOrMakeAutoFocus()
    {
        if (!_autoFocus)
        {
            var go = GameObject.Find("__VATBenchmarkFocus__");
            if (!go) go = new GameObject("__VATBenchmarkFocus__");
            _autoFocus = go.transform;
        }
        return _autoFocus;
    }

    Bounds ComputeBoundsOfActive()
    {
        var rends = FindObjectsOfType<Renderer>();
        bool any = false;
        Bounds b = new Bounds(Vector3.zero, Vector3.zero);
        foreach (var r in rends)
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        if (!any) b = new Bounds(Vector3.zero, Vector3.one);
        return b;
    }

    System.Collections.IEnumerator CollectForSeconds(string label, float dist, float seconds)
    {
        float end = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < end)
        {
            FrameTimingManager.CaptureFrameTimings();
            uint count = FrameTimingManager.GetLatestTimings(1, _ft);
            double cpu = 0, gpu = 0;
            if (count > 0) { cpu = _ft[0].cpuFrameTime; gpu = _ft[0].gpuFrameTime; }
            if (gpu <= 0 && _gpuFrameTime.Valid) gpu = _gpuFrameTime.LastValue / 1_000_000.0;

            long dc = Safe(_drawCalls), bt = Safe(_batches), sp = Safe(_setPass);
            long tr = Safe(_triangles), vt = Safe(_vertices);
            double tm = Safe(_texMem) / (1024.0 * 1024.0);
            double gm = Safe(_gfxMem) / (1024.0 * 1024.0);

            _csv.AppendLine(string.Format(
                "{0},{1:F2},{2},{3:F3},{4:F3},{5},{6},{7},{8},{9},{10:F2},{11:F2}",
                label, dist, Time.frameCount, cpu, gpu, dc, bt, sp, tr, vt, tm, gm));

            yield return null;
        }
    }

    FrameTiming[] _ft = new FrameTiming[1];

    static long Safe(ProfilerRecorder r) => r.Valid ? r.LastValue : 0;

    void StartRecorders()
    {
        _gpuFrameTime = ProfilerRecorder.StartNew(ProfilerCategory.Render, "GPU Frame Time");
        _drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
        _batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
        _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
        _triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        _vertices = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");
        _texMem = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Used Texture Memory");
        _gfxMem = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Used Gfx Driver Memory");
    }
    void StopRecorders()
    {
        _gpuFrameTime.Dispose(); _drawCalls.Dispose(); _batches.Dispose();
        _setPass.Dispose(); _triangles.Dispose(); _vertices.Dispose();
        _texMem.Dispose(); _gfxMem.Dispose();
    }
}
