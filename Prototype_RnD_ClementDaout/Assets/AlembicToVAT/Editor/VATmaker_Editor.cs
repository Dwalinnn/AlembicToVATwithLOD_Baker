using UnityEngine;
using UnityEditor;
using System.Collections;
using System.Collections.Generic;
using Unity.EditorCoroutines.Editor;
using UnityEngine.Rendering.Universal;

public enum TopologyType
{
    Undefined,
    Variable,
    Fixed
}

public class VATmaker_Editor : EditorWindow
{
    public string ExportPath = "Assets/Export/";
    public string ExportFilename = "AlembicVAT";
    public float StartTime = 0.0f;
    public float EndTime = 10.0f;
    public float SampleRate = 24.0f;
    public TopologyType VariableTopology = TopologyType.Variable;

    public Transform AlembicMeshToBake;
    public Material ReferenceMaterial;

    private Texture2D myTexture;

    [MenuItem("Window/VAT Maker")]
    public static void ShowWindow()
    {
        EditorWindow.GetWindow(typeof(VATmaker_Editor));
    }

    public void Awake()
    {
        ReferenceMaterial = Resources.Load<Material>("VATMaterial");
    }

    public void OnEnable()
    {
        myTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/AlembicToVAT/Resources/VATmeme.png");
    }

    void OnGUI()
    {
        GUILayout.Label("Source - Alembic", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        AlembicMeshToBake = EditorGUILayout.ObjectField("Alembic Hierarchy to bake", AlembicMeshToBake, typeof(Transform), true) as Transform;
        if (EditorGUI.EndChangeCheck())
        {
            UpdateAlembicTimes();
        }

        GUILayout.Label("Reference Material", EditorStyles.boldLabel);
        ReferenceMaterial = EditorGUILayout.ObjectField("Reference material", ReferenceMaterial, typeof(Material), true) as Material;

        GUILayout.Space(10);
        GUILayout.Label("Export", EditorStyles.boldLabel);
        ExportPath = EditorGUILayout.TextField("Export path", ExportPath);
        ExportFilename = EditorGUILayout.TextField("Export filename", ExportFilename);
        GUILayout.Space(10);

        GUILayout.Label("Animation Info", EditorStyles.boldLabel);
        StartTime = EditorGUILayout.FloatField("Start time", StartTime);
        EndTime = EditorGUILayout.FloatField("End time", EndTime);
        SampleRate = EditorGUILayout.FloatField("Sample rate", SampleRate);

        GUILayout.Space(10);
        if (GUILayout.Button("Bake Mesh"))
        {
            BakeMesh();
        }
        GUILayout.Space(10);
        if (myTexture != null)
        {
            GUILayout.Box(myTexture, GUILayout.Width(myTexture.width / 1.5f), GUILayout.Height(myTexture.height / 2));
        }
        else
        {
            GUILayout.Label("Image not found.");
        }
    }

    private void UpdateAlembicTimes()
    {
        if (AlembicMeshToBake != null && AlembicMeshToBake.parent != null)
        {
            GameObject parent = AlembicMeshToBake.parent.gameObject;
            var alembicPlayer = parent.GetComponent("AlembicStreamPlayer");

            if (alembicPlayer != null)
            {
                SerializedObject alembicObject = new(alembicPlayer);
                SerializedProperty startTimeProp = alembicObject.FindProperty("startTime");
                SerializedProperty endTimeProp = alembicObject.FindProperty("endTime");

                StartTime = startTimeProp.floatValue;
                EndTime = endTimeProp.floatValue;

                Debug.Log($"Alembic updated: StartTime={StartTime}, EndTime={EndTime}");
            }
            else
            {
                Debug.LogError("Alembic player not found!");
            }
        }
        else
        {
            Debug.LogError("No valid Alembic mesh or parent found!");
        }
    }

    private void BakeMesh()
    {
        EditorCoroutineUtility.StartCoroutine(ExportFrames(), this);
    }

    IEnumerator ExportFrames()
    {
        if (AlembicMeshToBake == null)
        {
            Debug.LogError("No Alembic mesh assigned!");
            yield break;
        }

        GameObject parent = AlembicMeshToBake.parent.gameObject;
        var alembicPlayer = parent.GetComponent("AlembicStreamPlayer");
        if (alembicPlayer == null)
        {
            Debug.LogError("Alembic player not found!");
            yield break;
        }

        SerializedObject alembicObject = new(alembicPlayer);
        SerializedProperty timeProp = alembicObject.FindProperty("currentTime");

        int framesCount = Mathf.RoundToInt((EndTime - StartTime) * SampleRate);
        if (framesCount <= 0)
        {
            Debug.LogError("Invalid frames count: " + framesCount);
            yield break;
        }

        int maxVertexCount = 0;
        int maxTriangleCount = 0;
        List<Vector3[]> verticesList = new();
        List<Vector3[]> normalsList = new();
        List<int[]> trianglesList = new();

        for (int frame = 0; frame < framesCount; frame++)
        {
            float timing = StartTime + ((float)frame) / SampleRate;
            timeProp.floatValue = timing;
            alembicObject.ApplyModifiedProperties();
            yield return null;

            List<Vector3> combinedVertices = new();
            List<Vector3> combinedNormals = new();
            List<int> combinedTriangles = new();
            int vertexOffset = 0;

            foreach (Transform child in AlembicMeshToBake)
            {
                MeshFilter meshFilter = child.GetComponent<MeshFilter>();
                if (meshFilter == null) continue;

                Mesh mesh = meshFilter.sharedMesh;

                combinedVertices.AddRange(mesh.vertices);
                combinedNormals.AddRange(mesh.normals);

                int[] triangles = mesh.triangles;
                for (int i = 0; i < triangles.Length; i++)
                {
                    combinedTriangles.Add(triangles[i] + vertexOffset);
                }

                vertexOffset += mesh.vertexCount;
            }

            verticesList.Add(combinedVertices.ToArray());
            normalsList.Add(combinedNormals.ToArray());
            trianglesList.Add(combinedTriangles.ToArray());

            if (combinedVertices.Count > maxVertexCount)
            {
                maxVertexCount = combinedVertices.Count;
            }

            int triangleCount = combinedTriangles.Count / 3;
            if (triangleCount > maxTriangleCount)
            {
                maxTriangleCount = triangleCount;
            }
        }

        int textureWidth = Mathf.Min(8192, maxVertexCount);
        int textureHeight = Mathf.CeilToInt((float)(framesCount * maxVertexCount) / textureWidth);

        Texture2D positionTexture = new(textureWidth, textureHeight, TextureFormat.RGBAHalf, false, true)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Texture2D normalTexture = new(textureWidth, textureHeight, TextureFormat.RGBAHalf, false, true)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int frame = 0; frame < framesCount; frame++)
        {
            Vector3[] vertices = verticesList[frame];
            Vector3[] normals = normalsList[frame];
            int[] triangles = trianglesList[frame];

            Vector3[] adjustedVertices = new Vector3[maxVertexCount];
            Vector3[] adjustedNormals = new Vector3[maxVertexCount];
            int[] adjustedTriangles = new int[maxTriangleCount * 3];

            System.Array.Copy(vertices, adjustedVertices, vertices.Length);
            System.Array.Copy(normals, adjustedNormals, normals.Length);
            System.Array.Copy(triangles, adjustedTriangles, triangles.Length);

            for (int i = vertices.Length; i < maxVertexCount; i++)
            {
                adjustedVertices[i] = Vector3.zero;
                adjustedNormals[i] = Vector3.up;
            }

            for (int i = triangles.Length; i < adjustedTriangles.Length; i++)
            {
                adjustedTriangles[i] = 0;
            }

            verticesList[frame] = adjustedVertices;
            normalsList[frame] = adjustedNormals;
            trianglesList[frame] = adjustedTriangles;

            for (int i = 0; i < maxVertexCount; i++)
            {
                Vector3 vertex = adjustedVertices[i];
                Vector3 normal = adjustedNormals[i];

                Color posColor = new(vertex.x, vertex.y, vertex.z, 1.0f);
                Color normColor = new(normal.x, normal.y, normal.z, 1.0f);

                int x = i % textureWidth;
                int y = (frame * maxVertexCount + i) / textureWidth;

                positionTexture.SetPixel(x, y, posColor);
                normalTexture.SetPixel(x, y, normColor);
            }
        }

        positionTexture.Apply();
        normalTexture.Apply();

        SaveTexture(positionTexture, ExportFilename + "_position.asset");
        SaveTexture(normalTexture, ExportFilename + "_normal.asset");

        Mesh finalMesh = CreateMesh(verticesList[0], trianglesList[0], maxVertexCount);
        SaveMesh(finalMesh, ExportFilename + "_mesh.asset");

        Material vatMaterial = CreateVATMaterial(framesCount);
        SaveMaterial(vatMaterial, ExportFilename + "_material.mat");

        Mesh resMesh = Resources.Load<Mesh>(ExportFilename + "_mesh");
        Material resMaterial = Resources.Load<Material>(ExportFilename + "_material");

        CreatePrefab(resMesh, resMaterial, ExportFilename + "_prefab.prefab");
    }

    private Mesh CreateMesh(Vector3[] vertices, int[] triangles, int maxVertexCount)
    {
        Mesh mesh = new()
        {
            indexFormat = UnityEngine.Rendering.IndexFormat.UInt32,
            vertices = vertices,
            triangles = triangles
        };

        mesh.RecalculateBounds();
        mesh.RecalculateNormals();

        return mesh;
    }

    private void SaveMesh(Mesh mesh, string path)
    {
        AssetDatabase.CreateAsset(mesh, ExportPath + "Resources/" + path);
        AssetDatabase.SaveAssets();
    }

    private Material CreateVATMaterial(int framesCount)
    {
        Material mat = new(ReferenceMaterial.shader);
        mat.SetTexture("_VAT_positions", Resources.Load<Texture2D>(ExportFilename + "_position"));
        mat.SetTexture("_VAT_normals", Resources.Load<Texture2D>(ExportFilename + "_normal"));
        mat.SetFloat("_FrameCount", (float)framesCount);
        return mat;
    }

    private void SaveMaterial(Material material, string path)
    {
        AssetDatabase.CreateAsset(material, ExportPath + "Resources/" + path);
        AssetDatabase.SaveAssets();
    }

    private void CreatePrefab(Mesh mesh, Material material, string path)
    {
        GameObject vatObject = new(ExportFilename + "_Object");
        MeshFilter meshFilter = vatObject.AddComponent<MeshFilter>();
        meshFilter.mesh = mesh;

        MeshRenderer renderer = vatObject.AddComponent<MeshRenderer>();
        renderer.material = material;

        PrefabUtility.SaveAsPrefabAsset(vatObject, ExportPath + "Resources/" + path);
        DestroyImmediate(vatObject);
    }

    private void SaveTexture(Texture2D texture, string path)
    {
        AssetDatabase.CreateAsset(texture, ExportPath + "Resources/" + path);
        AssetDatabase.SaveAssets();
    }
}
