using UnityEngine;
using UnityEditor;
using Unity.EditorCoroutines.Editor;
using UnityMeshSimplifier;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;

public class VAT_LOD_Baker : EditorWindow
{
    [Header("Input (Alembic root with animated MeshFilters)")]
    public Transform AlembicMeshRoot;
    public Material ReferenceMaterial;

    [Header("Time Sampling (seconds / fps)")]
    public float StartTime = 0f;
    public float EndTime = 10f;
    public float SampleRate = 24f;

    [Header("LOD Quality (%)")]
    public int[] LODLevels = new int[] { 100, 60, 25 };

    [Header("VAT Atlas Limits")]
    public int MaxTexWidth = 2048;
    public int MaxTexHeight = 2048;

    [Header("Export")]
    public string ExportPath = "Assets/Export/";
    public string ExportFilename = "AlembicVAT";


    static readonly string[] POS_PROP = { "_VAT_positions", "_VAT_position", "_PositionTex", "_Positions" };
    static readonly string[] NRM_PROP = { "_VAT_normals", "_VAT_normal", "_NormalTex", "_Normals" };
    static readonly string[] FC_PROP = { "_FrameCount", "FrameCount", "_Frames" };
    static readonly string[] TW_PROP = { "_TexWidth" };
    static readonly string[] TH_PROP = { "_TexHeight" };

    private Texture2D myTexture;

    [MenuItem("Window/VAT LOD Baker")]
    public static void ShowWindow() => GetWindow<VAT_LOD_Baker>("VAT LOD Baker");

    public void OnEnable()
    {
        myTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/AlembicToVAT/Resources/VATmeme.png");
    }

    void OnGUI()
    {
        GUILayout.Label("VAT LOD Baker", EditorStyles.boldLabel);

        AlembicMeshRoot = (Transform)EditorGUILayout.ObjectField("Alembic Root", AlembicMeshRoot, typeof(Transform), true);
        ReferenceMaterial = (Material)EditorGUILayout.ObjectField("Reference Material", ReferenceMaterial, typeof(Material), false);

        GUILayout.Space(10);

        StartTime = EditorGUILayout.FloatField("Start Time (s)", StartTime);
        EndTime = EditorGUILayout.FloatField("End Time (s)", EndTime);
        SampleRate = EditorGUILayout.FloatField("Sample Rate (fps)", SampleRate);

        GUILayout.Space(10);

        GUILayout.Label("Max Texel ratio for tiling VAT", EditorStyles.boldLabel);

        MaxTexWidth = EditorGUILayout.IntField("Max Tex Width", MaxTexWidth);
        MaxTexHeight = EditorGUILayout.IntField("Max Tex Height", MaxTexHeight);

        var so = new SerializedObject(this);
        EditorGUILayout.PropertyField(so.FindProperty("LODLevels"), true);
        so.ApplyModifiedProperties();

        ExportPath = EditorGUILayout.TextField("Export Path", ExportPath);
        ExportFilename = EditorGUILayout.TextField("Export Filename", ExportFilename);

        GUILayout.Space(0);

        if (GUILayout.Button("Bake VAT with LODs"))
            EditorCoroutineUtility.StartCoroutine(DoBakeAllLODs(), this);

        GUILayout.Space(10);
        if (myTexture != null)
        {
            GUILayout.Box(myTexture, GUILayout.Width(myTexture.width / 2.5f), GUILayout.Height(myTexture.height / 3));
        }
        else
        {
            GUILayout.Label("Image not found.");
        
    }
}

    struct BaryMap { public int i0, i1, i2; public Vector3 bary; }

    struct AtlasLayout
    {
        public int columns;
        public int pageHeight;
        public int width;
        public int height;
    }

    AtlasLayout ComputeAtlasLayout(int framesCount, int vertexCount, int maxW, int maxH)
    {
        int maxColsByW = Mathf.Max(1, maxW / Mathf.Max(1, framesCount));
        int minColsByH = Mathf.Max(1, Mathf.CeilToInt((float)vertexCount / Mathf.Max(1, maxH)));
        int columns = Mathf.Clamp(minColsByH, 1, maxColsByW);
        int pageHeight = Mathf.CeilToInt((float)vertexCount / columns);
        return new AtlasLayout
        {
            columns = columns,
            pageHeight = pageHeight,
            width = framesCount * columns,
            height = pageHeight
        };
    }

    IEnumerator DoBakeAllLODs()
    {
        if (!AlembicMeshRoot) { Debug.LogError("Alembic root not assigned"); yield break; }

        int framesCount = Mathf.RoundToInt(Mathf.Max(0f, EndTime - StartTime) * Mathf.Max(1f, SampleRate));
        if (framesCount <= 0) { Debug.LogError("Invalid sampling (frame count <= 0)"); yield break; }

        var parent = AlembicMeshRoot.parent;
        if (!parent) { Debug.LogError("Alembic root must have a parent with AlembicStreamPlayer"); yield break; }
        var alembicPlayer = parent.GetComponent("AlembicStreamPlayer");
        if (!alembicPlayer) { Debug.LogError("AlembicStreamPlayer not found on parent"); yield break; }

        EnsureExportDir();

        
        var framesPositions = new List<Vector3[]>(framesCount);
        var framesNormals = new List<Vector3[]>(framesCount);
        var framesTriangles = new List<int[]>(framesCount);

        Matrix4x4 rootWorldToLocal = AlembicMeshRoot.worldToLocalMatrix;
        int[] refTris = null;

        for (int frame = 0; frame < framesCount; frame++)
        {
            float t = StartTime + frame / SampleRate;

            var soPlayer = new SerializedObject(alembicPlayer);
            var timeProp = soPlayer.FindProperty("currentTime");
            if (timeProp == null) { Debug.LogError("AlembicStreamPlayer.currentTime property not found"); yield break; }
            timeProp.floatValue = t;
            soPlayer.ApplyModifiedPropertiesWithoutUndo();
            yield return null;
            var combinedV = new List<Vector3>(8192);
            var combinedN = new List<Vector3>(8192);
            var combinedT = new List<int>(16384);

            int vOffset = 0;
            foreach (Transform child in AlembicMeshRoot)
            {
                var mf = child.GetComponent<MeshFilter>(); if (!mf) continue;
                var m = mf.sharedMesh; if (!m) continue;

                Matrix4x4 childToRoot = rootWorldToLocal * child.localToWorldMatrix;
                Matrix4x4 normalMat = childToRoot.inverse.transpose;

                var vs = m.vertices;
                var ns = m.normals;

                for (int i = 0; i < vs.Length; i++)
                {
                    combinedV.Add(childToRoot.MultiplyPoint3x4(vs[i]));
                    var n = (ns != null && ns.Length == vs.Length) ? ns[i] : Vector3.up;
                    combinedN.Add((normalMat.MultiplyVector(n)).normalized);
                }

                var ts = m.triangles;
                for (int i = 0; i < ts.Length; i++) combinedT.Add(ts[i] + vOffset);
                vOffset += m.vertexCount;
            }

            if (frame == 0) refTris = combinedT.ToArray();

            framesPositions.Add(combinedV.ToArray());
            framesNormals.Add(combinedN.ToArray());
            framesTriangles.Add(combinedT.ToArray());
        }

        if (refTris == null) { Debug.LogError("No triangles on frame 0"); yield break; }


        Mesh baseMesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        baseMesh.vertices = framesPositions[0];
        baseMesh.triangles = framesTriangles[0];
        baseMesh.RecalculateBounds();
        baseMesh.RecalculateNormals();
        AssetDatabase.CreateAsset(baseMesh, Path.Combine(ExportPath, $"{ExportFilename}_LOD0.asset"));


        var lodMeshes = new List<Mesh>(LODLevels.Length) { baseMesh };
        for (int i = 1; i < LODLevels.Length; i++)
        {
            float quality = Mathf.Clamp01(LODLevels[i] / 100.0f);
            var simplifier = new MeshSimplifier();
            simplifier.Initialize(baseMesh);
            simplifier.SimplifyMesh(quality);
            var lod = simplifier.ToMesh();
            lod.RecalculateBounds();
            lod.RecalculateNormals();
            AssetDatabase.CreateAsset(lod, Path.Combine(ExportPath, $"{ExportFilename}_LOD{i}.asset"));
            lodMeshes.Add(lod);
        }

        
        var rootGO = new GameObject(ExportFilename + "_LODGroup");
        var lodGroup = rootGO.AddComponent<LODGroup>();
        var lodArray = new LOD[LODLevels.Length];

        for (int li = 0; li < lodMeshes.Count; li++)
        {
            Mesh target = lodMeshes[li];

            
            var baryMap = BuildBarycentricMap(target.vertices, framesPositions[0], refTris);


            var layout = ComputeAtlasLayout(framesCount, target.vertexCount, MaxTexWidth, MaxTexHeight);
            WriteUV2Tiled(target, framesCount, layout);


            Texture2D posTex, nrmTex;
            int texW, texH;
            Bounds lodBounds;
            BakeVAT_Textures_Tiled(
                lodIndex: li,
                framesPos: framesPositions,
                framesNrm: framesNormals,
                map: baryMap,
                layout: layout,
                out posTex, out nrmTex,
                out texW, out texH,
                out lodBounds
            );


            var mat = ReferenceMaterial ? new Material(ReferenceMaterial)
                                        : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.name = $"{ExportFilename}_LOD{li}_mat";

            SetTextureIfExists(mat, POS_PROP, posTex);
            SetTextureIfExists(mat, NRM_PROP, nrmTex);
            SetFloatIfExists(mat, FC_PROP, framesCount);
            SetFloatIfExists(mat, TW_PROP, texW);
            SetFloatIfExists(mat, TH_PROP, texH);

            AssetDatabase.CreateAsset(mat, Path.Combine(ExportPath, $"{ExportFilename}_LOD{li}_mat.mat"));


            var child = new GameObject("LOD" + li);
            child.transform.SetParent(rootGO.transform, false);
            var mf = child.AddComponent<MeshFilter>();
            var mr = child.AddComponent<MeshRenderer>();
            mf.sharedMesh = target;
            mr.sharedMaterial = mat;

            float transition = Mathf.Clamp01(1.0f / (li + 1));
            lodArray[li] = new LOD(transition, new Renderer[] { mr });
        }

        lodGroup.SetLODs(lodArray);
        lodGroup.fadeMode = LODFadeMode.CrossFade;
        lodGroup.RecalculateBounds();

        var driver = rootGO.AddComponent<VATLODTimeDriver>();
driver.targetGroup       = lodGroup;
driver.fps               = SampleRate;
driver.frameCountProp    = "_FrameCount";
driver.timePositionProp  = "_TimePosition";
driver.alsoSetDiscreteFrame = false;


        PrefabUtility.SaveAsPrefabAsset(rootGO, Path.Combine(ExportPath, $"{ExportFilename}_LODGroup.prefab"));
        DestroyImmediate(rootGO);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("VAT with LODGroup export complete.");
    }



    void EnsureExportDir()
    {
        if (!Directory.Exists(ExportPath)) Directory.CreateDirectory(ExportPath);
    }

    static void SetTextureIfExists(Material m, string[] names, Texture t)
    {
        foreach (var n in names) if (m.HasProperty(n)) { m.SetTexture(n, t); return; }
        Debug.LogWarning($"Material '{m.name}' has no expected VAT texture property ({string.Join(", ", names)}). Assign manually.");
    }
    static void SetFloatIfExists(Material m, string[] names, float v)
    {
        foreach (var n in names) if (m.HasProperty(n)) { m.SetFloat(n, v); return; }
    }

    static BaryMap[] BuildBarycentricMap(Vector3[] targetVerts, Vector3[] srcRefVerts, int[] srcRefTris)
    {
        int vCount = targetVerts.Length;
        int triCount = srcRefTris.Length / 3;
        var maps = new BaryMap[vCount];

        for (int v = 0; v < vCount; v++)
        {
            Vector3 p = targetVerts[v];
            float best = float.MaxValue;
            int bi0 = -1, bi1 = -1, bi2 = -1; Vector3 bb = new Vector3(1, 0, 0);

            for (int t = 0; t < triCount; t++)
            {
                int i0 = srcRefTris[t * 3 + 0];
                int i1 = srcRefTris[t * 3 + 1];
                int i2 = srcRefTris[t * 3 + 2];
                var a = srcRefVerts[i0]; var b = srcRefVerts[i1]; var c = srcRefVerts[i2];
                ClosestPointOnTri(p, a, b, c, out var q, out var bary);
                float d = (p - q).sqrMagnitude;
                if (d < best) { best = d; bi0 = i0; bi1 = i1; bi2 = i2; bb = bary; }
            }
            maps[v] = new BaryMap { i0 = bi0, i1 = bi1, i2 = bi2, bary = bb };
        }
        return maps;
    }

    static void ClosestPointOnTri(in Vector3 P, in Vector3 A, in Vector3 B, in Vector3 C, out Vector3 Q, out Vector3 bary)
    {
        Vector3 AB = B - A; Vector3 AC = C - A; Vector3 AP = P - A;
        float d1 = Vector3.Dot(AB, AP);
        float d2 = Vector3.Dot(AC, AP);
        if (d1 <= 0f && d2 <= 0f) { Q = A; bary = new Vector3(1, 0, 0); return; }
        Vector3 BP = P - B; float d3 = Vector3.Dot(AB, BP); float d4 = Vector3.Dot(AC, BP);
        if (d3 >= 0f && d4 <= d3) { Q = B; bary = new Vector3(0, 1, 0); return; }
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f) { float v = d1 / (d1 - d3); Q = A + v * AB; bary = new Vector3(1 - v, v, 0); return; }
        Vector3 CP = P - C; float d5 = Vector3.Dot(AB, CP); float d6 = Vector3.Dot(AC, CP);
        if (d6 >= 0f && d5 <= d6) { Q = C; bary = new Vector3(0, 0, 1); return; }
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f) { float w = d2 / (d2 - d6); Q = A + w * AC; bary = new Vector3(1 - w, 0, w); return; }
        float va = d3 * d6 - d5 * d4;
        if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f) { float w = (d4 - d3) / ((d4 - d3) + (d5 - d6)); Q = B + w * (C - B); bary = new Vector3(0, 1 - w, w); return; }
        float denom = 1f / (va + vb + vc);
        float v2 = vb * denom, w2 = vc * denom; float u2 = 1f - v2 - w2;
        Q = u2 * A + v2 * B + w2 * C; bary = new Vector3(u2, v2, w2);
    }

    void WriteUV2Tiled(Mesh mesh, int framesCount, AtlasLayout layout)
    {
        int vCount = mesh.vertexCount;
        var uv2 = new Vector2[vCount];

        float invW = 1.0f / layout.width;
        float invH = 1.0f / layout.height;

        for (int i = 0; i < vCount; i++)
        {
            int chunk = i / layout.pageHeight;
            int row = i % layout.pageHeight;
            float u = (chunk * framesCount + 0.5f) * invW;
            float v = (row + 0.5f) * invH;
            uv2[i] = new Vector2(u, v);
        }

        mesh.uv2 = uv2;
        EditorUtility.SetDirty(mesh);
    }

    void BakeVAT_Textures_Tiled(
        int lodIndex,
        List<Vector3[]> framesPos,
        List<Vector3[]> framesNrm,
        BaryMap[] map,
        AtlasLayout layout,
        out Texture2D posTex,
        out Texture2D nrmTex,
        out int texWidth,
        out int texHeight,
        out Bounds bounds
    )
    {
        int framesCount = framesPos.Count;
        int vCount = map.Length;

        texWidth = layout.width;
        texHeight = layout.height;


        posTex = new Texture2D(texWidth, texHeight, TextureFormat.RGBAHalf, false, true);
        nrmTex = new Texture2D(texWidth, texHeight, TextureFormat.RGBAHalf, false, true);
        posTex.wrapMode = TextureWrapMode.Clamp; posTex.filterMode = FilterMode.Bilinear;
        nrmTex.wrapMode = TextureWrapMode.Clamp; nrmTex.filterMode = FilterMode.Bilinear;


        var O0 = framesPos[0];
        var base0 = new Vector3[vCount];
        Vector3 bmin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 bmax = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

        for (int i = 0; i < vCount; i++)
        {
            var m = map[i];
            Vector3 p0 = m.bary.x * O0[m.i0] + m.bary.y * O0[m.i1] + m.bary.z * O0[m.i2];
            base0[i] = p0;
            bmin = Vector3.Min(bmin, p0);
            bmax = Vector3.Max(bmax, p0);
        }
        bounds = new Bounds(0.5f * (bmin + bmax), bmax - bmin);


        for (int f = 0; f < framesCount; f++)
        {
            var O = framesPos[f];
            var N = (framesNrm != null && framesNrm.Count > f) ? framesNrm[f] : null;

            for (int i = 0; i < vCount; i++)
            {
                var m = map[i];
                int chunk = i / layout.pageHeight;
                int row = i % layout.pageHeight;
                int x = f + chunk * framesCount;
                int y = row;

                Vector3 p = m.bary.x * O[m.i0] + m.bary.y * O[m.i1] + m.bary.z * O[m.i2];
                Vector3 dp = p - base0[i];

                Vector3 n;
                if (N != null && N.Length > Mathf.Max(m.i0, Mathf.Max(m.i1, m.i2)))
                    n = (m.bary.x * N[m.i0] + m.bary.y * N[m.i1] + m.bary.z * N[m.i2]).normalized;
                else
                {
                    var a = O[m.i0]; var b = O[m.i1]; var c = O[m.i2];
                    n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
                }

                Vector3 n01 = 0.5f * (n + Vector3.one);

                posTex.SetPixel(x, y, new Color(dp.x, dp.y, dp.z, 1f));
                nrmTex.SetPixel(x, y, new Color(n01.x, n01.y, n01.z, 1f));
            }
        }

        posTex.Apply(false, false);
        nrmTex.Apply(false, false);

        string posPath = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(ExportPath, $"{ExportFilename}_LOD{lodIndex}_positions.asset"));
        string nrmPath = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(ExportPath, $"{ExportFilename}_LOD{lodIndex}_normals.asset"));
        AssetDatabase.CreateAsset(posTex, posPath);
        AssetDatabase.CreateAsset(nrmTex, nrmPath);


        var tiPos = AssetImporter.GetAtPath(posPath) as TextureImporter;
        if (tiPos != null)
        {
            tiPos.sRGBTexture = false; tiPos.mipmapEnabled = false;
            tiPos.wrapMode = TextureWrapMode.Clamp; tiPos.filterMode = FilterMode.Bilinear;
            tiPos.textureCompression = TextureImporterCompression.Uncompressed;
            tiPos.SaveAndReimport();
        }
        var tiNrm = AssetImporter.GetAtPath(nrmPath) as TextureImporter;
        if (tiNrm != null)
        {
            tiNrm.sRGBTexture = false; tiNrm.mipmapEnabled = false;
            tiNrm.wrapMode = TextureWrapMode.Clamp; tiNrm.filterMode = FilterMode.Bilinear;
            tiNrm.textureCompression = TextureImporterCompression.Uncompressed;
            tiNrm.SaveAndReimport();
        }
    }
}
