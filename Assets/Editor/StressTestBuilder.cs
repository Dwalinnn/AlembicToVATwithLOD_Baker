using UnityEditor;
using UnityEngine;
using System;
using System.Linq;
using System.Reflection;

public class VATStressSceneBuilder : EditorWindow
{

    GameObject alembicPrefab;
    GameObject baselinePrefab;
    GameObject lodPrefab;

    int gridX = 20, gridY = 20;
    float spacing = 4f;

    float[] lodThresholds = new float[] { 0.55f, 0.22f, 0.08f };


    float[] distances = new float[] { 0, 3, 6, 12, 24, 48 };
    float secondsPerStop = 2.0f;
    float syncFps = 24f;
    bool autoRunOnPlay = true;


    float frontRowPadding = 3f; 
    float fov = 60f;
    float nearClip = 0.1f, farClip = 800f;

    [MenuItem("Tools/VAT/Stress Test Builder")]
    static void Open() => GetWindow<VATStressSceneBuilder>("VAT Stress Builder");

    void OnGUI()
    {
        GUILayout.Label("Prefabs", EditorStyles.boldLabel);
        alembicPrefab = (GameObject)EditorGUILayout.ObjectField("Alembic (option)", alembicPrefab, typeof(GameObject), false);
        baselinePrefab = (GameObject)EditorGUILayout.ObjectField("VAT (Baseline / LOD0)", baselinePrefab, typeof(GameObject), false);
        lodPrefab = (GameObject)EditorGUILayout.ObjectField("VAT + LODGroup", lodPrefab, typeof(GameObject), false);

        GUILayout.Space(6);
        GUILayout.Label("Grilles", EditorStyles.boldLabel);
        gridX = EditorGUILayout.IntSlider("Colonnes", gridX, 1, 80);
        gridY = EditorGUILayout.IntSlider("Lignes", gridY, 1, 80);
        spacing = EditorGUILayout.Slider("Espacement", spacing, 0.25f, 10f);

        GUILayout.Space(6);
        GUILayout.Label("LOD thresholds (Screen Rel.)", EditorStyles.boldLabel);
        for (int i = 0; i < lodThresholds.Length; i++)
            lodThresholds[i] = EditorGUILayout.Slider($"LOD{i}", lodThresholds[i], 0f, 1f);

        GUILayout.Space(6);
        GUILayout.Label("Benchmark", EditorStyles.boldLabel);
        distances = EditFloatArray("Distances (+ front-row)", distances);
        secondsPerStop = EditorGUILayout.Slider("Seconds/stop", secondsPerStop, 0.5f, 10f);
        syncFps = EditorGUILayout.Slider("Sync FPS", syncFps, 1f, 120f);
        autoRunOnPlay = EditorGUILayout.Toggle("Auto Run On Play", autoRunOnPlay);

        GUILayout.Space(6);
        GUILayout.Label("Caméra", EditorStyles.boldLabel);
        frontRowPadding = EditorGUILayout.Slider("Front-row padding (m)", frontRowPadding, 0f, 10f);
        fov = EditorGUILayout.Slider("FOV", fov, 15f, 100f);
        nearClip = EditorGUILayout.Slider("Near", nearClip, 0.01f, 1f);
        farClip = EditorGUILayout.Slider("Far", farClip, 50f, 2000f);

        GUILayout.Space(10);
        if (GUILayout.Button("Créer la scène de stress + Runner", GUILayout.Height(32)))
            BuildScene();

        EditorGUILayout.HelpBox(
            "La caméra est positionnée automatiquement à 'front row + padding',\n" +
            "puis les distances définies sont ajoutées par le runner (si disponible).",
            MessageType.Info);
    }

    static float[] EditFloatArray(string label, float[] arr)
    {
        EditorGUILayout.LabelField(label);
        EditorGUI.indentLevel++;
        int n = Mathf.Max(1, EditorGUILayout.IntField("Taille", arr != null ? arr.Length : 0));
        if (arr == null || arr.Length != n) Array.Resize(ref arr, n);
        for (int i = 0; i < n; i++) arr[i] = EditorGUILayout.FloatField($"[{i}]", arr[i]);
        EditorGUI.indentLevel--;
        return arr;
    }


    void BuildScene()
    {
        if (!baselinePrefab && !lodPrefab && !alembicPrefab)
        {
            EditorUtility.DisplayDialog("VAT Stress Builder", "Assigne au moins un prefab (Baseline / LOD / Alembic).", "OK");
            return;
        }


        var root = new GameObject("VAT_StressTest");
        var focus = new GameObject("Focus").transform;
        focus.SetParent(root.transform, false);

        Transform alembicRoot = null, baselineRoot = null, lodRoot = null;

        if (alembicPrefab)
        {
            alembicRoot = new GameObject("AlembicRoot").transform;
            alembicRoot.SetParent(root.transform, false);
            SpawnGrid(alembicPrefab, alembicRoot, gridX, gridY, spacing);
            EnsureAlembicDriver(alembicRoot.gameObject, syncFps);
            alembicRoot.gameObject.SetActive(false);
        }

        if (baselinePrefab)
        {
            baselineRoot = new GameObject("BaselineRoot").transform;
            baselineRoot.SetParent(root.transform, false);
            SpawnGrid(baselinePrefab, baselineRoot, gridX, gridY, spacing);
            EnsureVATDriver(baselineRoot.gameObject, syncFps);
            baselineRoot.gameObject.SetActive(false);
        }

        if (lodPrefab)
        {
            lodRoot = new GameObject("LODRoot").transform;
            lodRoot.SetParent(root.transform, false);
            SpawnGrid(lodPrefab, lodRoot, gridX, gridY, spacing);
            EnsureVATDriver(lodRoot.gameObject, syncFps);
            TweakAllLODGroups(lodRoot, lodThresholds);
            lodRoot.gameObject.SetActive(true);


            var rigGO = new GameObject("CameraRig");
            var rig = rigGO.transform;
            var camGO = new GameObject("StressCamera");
            var cam = camGO.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.nearClipPlane = nearClip; cam.farClipPlane = farClip;
            camGO.transform.SetParent(rig, false);


            Bounds b = ComputeBoundsOfActive(root);
            focus.position = b.center;


            Vector3 orbitDir = Vector3.back.normalized;
            PlaceCameraAtFrontRow(cam, rig, focus, b, orbitDir, frontRowPadding);


            var runnerGO = new GameObject("BenchmarkRunner");
            var runner = AddComponentByName(runnerGO, "VATBenchmarkRunner");
            if (runner == null)
            {
                EditorUtility.DisplayDialog("VAT Stress Builder",
                    "Le script VATBenchmarkRunner est introuvable (non compilé ?). La scène est quand même générée.",
                    "OK");
            }
            else
            {

                SetField(runner, "autoRunOnPlay", autoRunOnPlay);
                SetRef(runner, "targetCamera", cam);
                SetRef(runner, "cameraRig", rig);
                SetRef(runner, "lookAt", focus);
                SetRef(runner, "alembicRoot", alembicRoot ? alembicRoot.gameObject : null);
                SetRef(runner, "baselineRoot", baselineRoot ? baselineRoot.gameObject : null);
                SetRef(runner, "lodRoot", lodRoot ? lodRoot.gameObject : null);
                SetField(runner, "secondsPerStop", secondsPerStop);
                SetField(runner, "syncFps", syncFps);
                SetField(runner, "loopAnimation", true);
                SetArray(runner, "distances", distances);
                SetField(runner, "exportFolder", "Assets/Export/Resultdata/");

                SetFieldIfExists(runner, "distancesFromFrontRow", true);
                SetFieldIfExists(runner, "frontRowPadding", frontRowPadding);
            }

            Selection.activeObject = root;
            EditorGUIUtility.PingObject(root);
            Debug.Log("Stress test prêt. Appuie sur Play (auto-run) ou clique 'Run Benchmark' sur le runner.");
        }


        void SpawnGrid(GameObject prefab, Transform parent, int nx, int ny, float step)
        {
            Vector3 origin = Vector3.zero;
            for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                {
                    var p = origin + new Vector3((x - (nx - 1) / 2f) * step, 0f, (y - (ny - 1) / 2f) * step);
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    if (!inst) inst = UnityEngine.Object.Instantiate(prefab);
                    inst.transform.SetParent(parent, false);
                    inst.transform.localPosition = p;
                }
        }

        Bounds ComputeBoundsOfActive(GameObject root)
        {
            var rends = root.GetComponentsInChildren<Renderer>(true);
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

        void TweakAllLODGroups(Transform root, float[] thresholds)
        {
            var groups = root.GetComponentsInChildren<LODGroup>(true);
            foreach (var g in groups)
            {
                var lods = g.GetLODs();
                for (int i = 0; i < lods.Length && i < thresholds.Length; i++)
                    lods[i].screenRelativeTransitionHeight = thresholds[i];
                g.SetLODs(lods);
                g.fadeMode = LODFadeMode.CrossFade;
#if UNITY_2022_2_OR_NEWER
                g.animateCrossFading = true;
#endif
                g.RecalculateBounds();
            }
        }


        void PlaceCameraAtFrontRow(Camera cam, Transform rig, Transform focus, Bounds b, Vector3 orbitDir, float padding)
        {
            Vector3 ad = new Vector3(Mathf.Abs(orbitDir.x), Mathf.Abs(orbitDir.y), Mathf.Abs(orbitDir.z));
            float nearFromCenter = Vector3.Dot(b.extents, ad);
            float startDist = nearFromCenter + Mathf.Max(0f, padding);
            rig.position = focus.position + orbitDir * startDist;
            rig.rotation = Quaternion.LookRotation(focus.position - rig.position, Vector3.up);
        }

        void EnsureVATDriver(GameObject root, float fps)
        {
            var t = FindType("VATLODTimeDriver");
            if (t == null) return;
            foreach (var r in root.GetComponentsInChildren<Transform>(true))
            {
                var l = r.GetComponent<LODGroup>();
                if (l)
                {
                    var drv = r.gameObject.GetComponent(t) ?? r.gameObject.AddComponent(t);
                    SetField(drv, "fps", fps);
                    SetField(drv, "loop", true);
#if UNITY_EDITOR
                    SetFieldIfExists(drv, "useEditorScrub", false);
#endif
                }
            }
        }

        void EnsureAlembicDriver(GameObject root, float fps)
        {
            var t = FindType("AlembicTimeDriver");
            if (t == null) return;
            var drv = root.GetComponent(t) ?? root.AddComponent(t);
            SetField(drv, "fps", fps);
            SetField(drv, "loop", true);
#if UNITY_EDITOR
            SetFieldIfExists(drv, "useEditorScrub", false);
#endif
        }


        Component AddComponentByName(GameObject go, string typeName)
        {
            var t = FindType(typeName);
            return t != null ? go.AddComponent(t) : null;
        }

        Type FindType(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    var t = asm.GetTypes().FirstOrDefault(x => x.Name == name);
                    if (t != null) return t;
                }
                catch { }
            }
            return null;
        }

        void SetRef(Component c, string field, UnityEngine.Object val)
        {
            if (!c) return;
            var f = c.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f != null) f.SetValue(c, val);
        }
        void SetField(Component c, string field, object val)
        {
            if (!c) return;
            var f = c.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f != null) f.SetValue(c, val);
        }
        void SetFieldIfExists(Component c, string field, object val)
        {
            if (!c) return;
            var f = c.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f != null) f.SetValue(c, val);
        }
        void SetArray(Component c, string field, Array arr)
        {
            if (!c) return;
            var f = c.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f != null) f.SetValue(c, arr);
        }
    }
}
