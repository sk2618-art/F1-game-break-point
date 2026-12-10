using UnityEditor;
using UnityEngine;

/// 把这些 Shader.Find 用到的内置 Shader 写进 GraphicsSettings 的 Always Included，
/// 否则打出来的包会因为没被任何材质资产引用而被裁剪，运行期 Shader.Find 返回 null。
[InitializeOnLoad]
public static class ShaderIncludeSetup
{
    static readonly string[] Need = {
        "Skybox/Procedural", "Sprites/Default", "UI/Default",
        "Unlit/Transparent", "Standard", "Unlit/Texture", "Unlit/Color", "Legacy Shaders/Diffuse" };

    static ShaderIncludeSetup() { EditorApplication.delayCall += Ensure; }

    public static void Ensure()
    {
        var gs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
        if (gs == null || gs.Length == 0) return;
        var so = new SerializedObject(gs[0]);
        var arr = so.FindProperty("m_AlwaysIncludedShaders");
        if (arr == null) return;
        bool changed = false;
        for (int k = 0; k < Need.Length; k++)
        {
            var sh = Shader.Find(Need[k]);
            if (sh == null) continue;
            bool has = false;
            for (int i = 0; i < arr.arraySize; i++)
                if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) { has = true; break; }
            if (has) continue;
            arr.InsertArrayElementAtIndex(arr.arraySize);
            arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
            changed = true;
        }
        if (changed) { so.ApplyModifiedProperties(); AssetDatabase.SaveAssets(); Debug.Log("[ShaderInclude] 已补全 Always Included Shaders"); }
    }
}
