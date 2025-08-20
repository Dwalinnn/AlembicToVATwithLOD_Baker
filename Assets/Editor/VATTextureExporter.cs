using System.IO;
using UnityEditor;
using UnityEngine;

public static class VATTextureExporter
{
    const string DefaultOut = "Assets/Export/Resultdata/Textures";

    [MenuItem("Tools/VAT/Export Selected VAT Textures ▶ PNG (8-bit)")]
    public static void ExportSelectedToPNG()
    {
        ExportSelected(saveAsExr: false, packNormals01: true, visualizePositions01: true);
    }

    [MenuItem("Tools/VAT/Export Selected VAT Textures ▶ EXR (Half)")]
    public static void ExportSelectedToEXR()
    {
        ExportSelected(saveAsExr: true, packNormals01: false, visualizePositions01: false);
    }

    static void ExportSelected(bool saveAsExr, bool packNormals01, bool visualizePositions01)
    {
        var objs = Selection.objects;
        if (objs == null || objs.Length == 0)
        {
            Debug.LogWarning("Sélectionne des assets Texture2D (.asset) dans le Project.");
            return;
        }

        var outDir = EditorUtility.SaveFolderPanel("Choisir dossier d'export", DefaultOut, "");
        if (string.IsNullOrEmpty(outDir)) return;

        int ok = 0, ko = 0;
        foreach (var obj in objs)
        {
            Texture2D tex = obj as Texture2D;
            if (!tex)
            {
                string assetPath = AssetDatabase.GetAssetPath(obj);
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            }
            if (!tex) { ko++; continue; }

            bool isHDRSource = IsHDR(tex);
            bool looksLikeNormals = tex.name.ToLower().Contains("nrm") || tex.name.ToLower().Contains("normal");
            bool looksLikePositions = tex.name.ToLower().Contains("pos") || tex.name.ToLower().Contains("position");

            var readable = CopyToReadable(tex, preferHDR: isHDRSource);

            if (!saveAsExr)
            {
                if (looksLikeNormals && packNormals01) RemapNormalsMinus1To01(readable);
                if (looksLikePositions && visualizePositions01) NormalizeTexture01(readable);
            }

            byte[] bytes = saveAsExr
                ? readable.EncodeToEXR(Texture2D.EXRFlags.OutputAsFloat | Texture2D.EXRFlags.CompressZIP)
                : readable.EncodeToPNG();

            string fileName = Sanitize(tex.name) + (saveAsExr ? ".exr" : ".png");
            string outPath = Path.Combine(outDir, fileName);
            File.WriteAllBytes(outPath, bytes);
            ok++;

            Object.DestroyImmediate(readable);
        }

        AssetDatabase.Refresh();
        Debug.Log($"Export terminé. OK={ok}, KO={ko}. Dossier: {outDir}");
    }

    static string Sanitize(string s)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s;
    }

    static bool IsHDR(Texture t)
    {
#if UNITY_2021_2_OR_NEWER
        var t2 = t as Texture2D;
        var gf = t2 ? t2.graphicsFormat : UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm;
        string n = gf.ToString();
        return n.Contains("R16G16B16A16_SFloat") || n.Contains("R11G11B10_UFloat") || n.Contains("B10G11R11_UFloat");
#else
        return false;
#endif
    }

    static Texture2D CopyToReadable(Texture tex, bool preferHDR)
    {
        int w = tex.width, h = tex.height;
        var rtFmt = preferHDR ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
        var texFmt = preferHDR ? TextureFormat.RGBAHalf : TextureFormat.RGBA32;

        var rt = RenderTexture.GetTemporary(w, h, 0, rtFmt, RenderTextureReadWrite.Linear);
        Graphics.Blit(tex, rt);

        var prev = RenderTexture.active;
        RenderTexture.active = rt;

        var outTex = new Texture2D(w, h, texFmt, false, true);
        outTex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        outTex.Apply();

        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        return outTex;
    }

    static void RemapNormalsMinus1To01(Texture2D t)
    {
        var cols = t.GetPixels();
        for (int i = 0; i < cols.Length; i++)
        {
            var c = cols[i];
            c.r = 0.5f * (c.r + 1f);
            c.g = 0.5f * (c.g + 1f);
            c.b = 0.5f * (c.b + 1f);
            cols[i] = c;
        }
        t.SetPixels(cols); t.Apply(false, false);
    }

    static void NormalizeTexture01(Texture2D t)
    {
        var cols = t.GetPixels();
        Vector3 min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

        for (int i = 0; i < cols.Length; i++)
        {
            var c = cols[i];
            if (c.r < min.x) min.x = c.r; if (c.g < min.y) min.y = c.g; if (c.b < min.z) min.z = c.b;
            if (c.r > max.x) max.x = c.r; if (c.g > max.y) max.y = c.g; if (c.b > max.z) max.z = c.b;
        }
        Vector3 range = max - min;
        range.x = Mathf.Max(range.x, 1e-6f);
        range.y = Mathf.Max(range.y, 1e-6f);
        range.z = Mathf.Max(range.z, 1e-6f);

        for (int i = 0; i < cols.Length; i++)
        {
            var c = cols[i];
            c.r = Mathf.Clamp01((c.r - min.x) / range.x);
            c.g = Mathf.Clamp01((c.g - min.y) / range.y);
            c.b = Mathf.Clamp01((c.b - min.z) / range.z);
            cols[i] = c;
        }
        t.SetPixels(cols); t.Apply(false, false);
    }
}
