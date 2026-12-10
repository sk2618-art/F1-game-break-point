using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// 一键把渲染管线切回 Built-in（清空 Graphics/Quality 上的 SRP 资产）。
public static class DisableURP
{
    public static void Run()
    {
        GraphicsSettings.renderPipelineAsset = null;
        var q = QualitySettings.GetQualityLevel();
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = null;
        }
        QualitySettings.SetQualityLevel(q, false);
        AssetDatabase.SaveAssets();
        Debug.Log("[DisableURP] 已切回 Built-in");
    }
}
