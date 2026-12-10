using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// 把 URP 的 Lit/Unlit 从 Always Included 里移出来，改用"占位材质资产"引用，
/// 这样 shader 会被打包但只保留材质用到的关键词组合，避免 58 万变体导致打包几小时。
public static class ShaderVariantTrim
{
    const string Dir = "Assets/F1BrakeDemo/URP";
    static readonly string[] Heavy = {
        "Universal Render Pipeline/Lit",
        "Universal Render Pipeline/Unlit",
        "Universal Render Pipeline/Simple Lit",
        "Universal Render Pipeline/Particles/Unlit"
    };

    [MenuItem("F1Demo/Trim Shader Variants")]
    public static void Run()
    {
        // 1) 从 Always Included 移除重型 shader
        var objs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
        if (objs != null && objs.Length > 0)
        {
            var so = new SerializedObject(objs[0]);
            var arr = so.FindProperty("m_AlwaysIncludedShaders");
            if (arr != null)
            {
                for (int i = arr.arraySize - 1; i >= 0; i--)
                {
                    var sh = arr.GetArrayElementAtIndex(i).objectReferenceValue as Shader;
                    if (sh == null) continue;
                    foreach (var h in Heavy)
                        if (sh.name == h) { arr.DeleteArrayElementAtIndex(i); break; }
                }
                so.ApplyModifiedProperties();
            }
        }

        // 2) 生成占位材质，保证 shader 被引用进包
        System.IO.Directory.CreateDirectory(Dir);
        EnsureMat(Dir + "/_RefLit.mat", "Universal Render Pipeline/Lit");
        EnsureMat(Dir + "/_RefUnlit.mat", "Universal Render Pipeline/Unlit");
        EnsureMat(Dir + "/_RefSimpleLit.mat", "Universal Render Pipeline/Simple Lit");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[ShaderTrim] 完成：已移除重型 shader 的 Always Included，并生成占位材质");
    }

    static void EnsureMat(string path, string shaderName)
    {
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
        var sh = Shader.Find(shaderName);
        if (sh == null) { Debug.LogWarning("[ShaderTrim] 找不到 shader " + shaderName); return; }
        var m = new Material(sh);
        AssetDatabase.CreateAsset(m, path);
    }
}
