using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// 一键创建并启用 URP：生成 UniversalRendererData + UniversalRenderPipelineAsset，
/// 写到 Assets/F1BrakeDemo/URP/，并挂到 GraphicsSettings / QualitySettings。
public static class URPSetup
{
    const string Dir = "Assets/F1BrakeDemo/URP";

    [MenuItem("F1Demo/Setup URP")]
    public static void Setup()
    {
        Directory.CreateDirectory(Dir);
        var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Dir + "/F1Renderer.asset");
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(data, Dir + "/F1Renderer.asset");
        }

        var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Dir + "/F1Pipeline.asset");
        if (asset == null)
        {
            asset = UniversalRenderPipelineAsset.Create(data);
            AssetDatabase.CreateAsset(asset, Dir + "/F1Pipeline.asset");
        }

        // 画质参数（1080p 60 目标）
        asset.supportsHDR = true;
        asset.msaaSampleCount = 1;                 // 用 TAA 代替 MSAA
        asset.renderScale = 1.0f;
        asset.shadowDistance = 180f;
        asset.shadowCascadeCount = 3;
        asset.supportsCameraDepthTexture = true;
        asset.supportsCameraOpaqueTexture = true;

        var so = new SerializedObject(asset);
        var soft = so.FindProperty("m_SoftShadowsSupported");
        if (soft != null) { soft.boolValue = true; so.ApplyModifiedProperties(); }

        GraphicsSettings.defaultRenderPipeline = asset;
        QualitySettings.renderPipeline = asset;
        PlayerSettings.colorSpace = ColorSpace.Linear;
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[URP] 已启用 URP，asset=" + AssetDatabase.GetAssetPath(asset));
    }
}
