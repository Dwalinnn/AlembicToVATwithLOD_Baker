using UnityEngine;

[ExecuteAlways]
public class VATPlayer : MonoBehaviour
{
    public Material vatMaterial;
    public int vertexCount;
    public int texWidth;
    public int texHeight;
    public int frameCount;
    public float fps = 30f;
    private float time;

    void Update()
    {
        if (vatMaterial == null || frameCount <= 0) return;

        time += Time.deltaTime * fps;
        int frame = Mathf.FloorToInt(time) % frameCount;
        vatMaterial.SetFloat("_Frame", frame);
    }
}
