using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// URP 移动端收敛（全部走 SerializedObject，避免只读属性差异）：
/// 1) 只保留主光 + 级联阴影，关掉附加光/附加光阴影 → 砍掉巨量 shader 变体；
/// 2) Lit/Unlit/SimpleLit 占位材质放进 Assets/Resources（必然进包），
///    不塞 Always Included（那要编 58 万变体，打包几小时）；
/// 3) HDR、3 级联阴影、软阴影、线性色彩空间、SRP Batcher。
/// </summary>
public static class URPMobileApply
{
    const string ResDir = "Assets/Resources/URPRefs";
    const string AssetPath = "Assets/F1BrakeDemo/URP/F1Pipeline.asset";

    [MenuItem("F1Demo/Apply URP Mobile")]
    public static void Run()
    {
        var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetPath);
        if (asset == null) { Debug.LogError("[URPMobile] 找不到 " + AssetPath); return; }

        var so = new SerializedObject(asset);
        SetInt(so, "m_MSAA", 1);
        SetFloat(so, "m_RenderScale", 1f);
        SetBool(so, "m_SupportsHDR", true);
        SetBool(so, "m_UseSRPBatcher", true);
        SetBool(so, "m_SupportsDynamicBatching", false);

        // 光照：只有一盏方向光
        SetInt(so, "m_MainLightRenderingMode", 2);          // PerPixel
        SetBool(so, "m_MainLightShadowsSupported", true);
        SetInt(so, "m_MainLightShadowmapResolution", 2);    // 2048
        SetInt(so, "m_AdditionalLightsRenderingMode", 0);   // Disabled
        SetBool(so, "m_AdditionalLightShadowsSupported", false);
        SetInt(so, "m_AdditionalLightsPerObjectLimit", 0);
        SetInt(so, "m_AdditionalLightsShadowmapResolution", 0);

        // 阴影
        SetFloat(so, "m_ShadowDistance", 240f);
        SetInt(so, "m_ShadowCascadeCount", 3);
        SetFloat(so, "m_Cascade2Split", 0.25f);
        SetVector2(so, "m_Cascade3Split", new Vector2(0.10f, 0.32f));
        SetVector3(so, "m_Cascade4Split", new Vector3(0.067f, 0.2f, 0.467f));
        SetFloat(so, "m_ShadowDepthBias", 1.0f);
        SetFloat(so, "m_ShadowNormalBias", 0.7f);
        SetBool(so, "m_SoftShadowsSupported", true);

        // 不需要的通道
        SetBool(so, "m_SupportsCameraDepthTexture", false);
        SetBool(so, "m_SupportsCameraOpaqueTexture", false);
        SetBool(so, "m_SupportsTerrainHoles", false);
        SetBool(so, "m_SupportsLODCrossFade", false);
        SetBool(so, "m_SupportVFXGraph", false);
        SetBool(so, "m_UseFastSRGBLinearConversion", false);

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);

        // 从 Always Included 移除重型 shader，避免全变体编译
        ShaderVariantTrim.Run();

        // 占位材质 → Resources（必然进包，且只编用到的关键词组合）
        Directory.CreateDirectory(ResDir);
        EnsureMat(ResDir + "/URPRef_Lit.mat", "Universal Render Pipeline/Lit");
        EnsureMat(ResDir + "/URPRef_Unlit.mat", "Universal Render Pipeline/Unlit");
        EnsureMat(ResDir + "/URPRef_SimpleLit.mat", "Universal Render Pipeline/Simple Lit");
        EnsureMat(ResDir + "/SkyRef_Procedural.mat", "Skybox/Procedural");
        EnsureMat(ResDir + "/SkyRef_Cubemap.mat", "Skybox/Cubemap");

        PlayerSettings.colorSpace = ColorSpace.Linear;
        GraphicsSettings.defaultRenderPipeline = asset;
        QualitySettings.renderPipeline = asset;

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[URPMobile] 完成：主光+3级联阴影/HDR/软阴影/SRP Batcher，附加光关闭，占位材质在 Resources");
    }

    static void SetInt(SerializedObject so, string p, int v)
    { var x = so.FindProperty(p); if (x != null) x.intValue = v; else Debug.LogWarning("[URPMobile] 无属性 " + p); }
    static void SetFloat(SerializedObject so, string p, float v)
    { var x = so.FindProperty(p); if (x != null) x.floatValue = v; else Debug.LogWarning("[URPMobile] 无属性 " + p); }
    static void SetBool(SerializedObject so, string p, bool v)
    { var x = so.FindProperty(p); if (x != null) x.boolValue = v; else Debug.LogWarning("[URPMobile] 无属性 " + p); }
    static void SetVector2(SerializedObject so, string p, Vector2 v)
    { var x = so.FindProperty(p); if (x != null) x.vector2Value = v; else Debug.LogWarning("[URPMobile] 无属性 " + p); }
    static void SetVector3(SerializedObject so, string p, Vector3 v)
    { var x = so.FindProperty(p); if (x != null) x.vector3Value = v; else Debug.LogWarning("[URPMobile] 无属性 " + p); }

    static void EnsureMat(string path, string shaderName)
    {
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
        var sh = Shader.Find(shaderName);
        if (sh == null) { Debug.LogWarning("[URPMobile] 找不到 " + shaderName); return; }
        var m = new Material(sh);
        AssetDatabase.CreateAsset(m, path);
    }
}
