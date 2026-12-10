using UnityEngine;
using UnityEditor;

public static class DebugLivery
{
    public static void Run()
    {
        var m = Resources.Load<Material>("Liveries/Livery");
        Debug.Log("[DbgLivery] mat=" + m);
        if (m == null) return;
        Debug.Log("[DbgLivery] shader=" + (m.shader == null ? "NULL" : m.shader.name) + " supported=" + (m.shader != null && m.shader.isSupported));
        var t1 = m.GetTexture("_BaseMap");
        var t2 = m.GetTexture("_PaintMask");
        Debug.Log("[DbgLivery] baseMap=" + (t1 == null ? "NULL" : t1.name + " " + t1.width + "x" + t1.height));
        Debug.Log("[DbgLivery] paintMask=" + (t2 == null ? "NULL" : t2.name + " " + t2.width + "x" + t2.height + " fmt=" + t2.graphicsFormat));
        Debug.Log("[DbgLivery] color1=" + m.GetColor("_Color1"));
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/F1BrakeDemo/Resources/Liveries/PaintMask.png");
        Debug.Log("[DbgLivery] maskAsset=" + (tex == null ? "NULL" : tex.name + " " + tex.width + " fmt=" + tex.graphicsFormat));
    }
}
