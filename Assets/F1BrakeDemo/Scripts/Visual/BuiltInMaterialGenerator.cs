using GLTFast.Logging;
using GLTFast.Materials;
using GLTFast.Schema;
using UnityEngine;
using Material = UnityEngine.Material;
using MaterialBase = GLTFast.Schema.MaterialBase;
using IGltfReadable = GLTFast.IGltfReadable;

/// <summary>
/// glTFast 6 在 Built-in 管线没有默认材质生成器（会抛 "Could not determine default MaterialGenerator"），
/// 这里自写一个：把 glTF 的 PBR 基色/贴图/粗糙度映射到 Standard 材质。
/// </summary>
public class BuiltInMaterialGenerator : IMaterialGenerator
{
    ICodeLogger _logger;

    public void SetLogger(ICodeLogger logger) { _logger = logger; }

    static bool URPMode { get { return UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null; } }

    static Material NewMat()
    {
        if (URPMode)
        {
            var ush = Shader.Find("Universal Render Pipeline/Lit");
            if (ush == null) ush = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (ush != null)
            {
                var um = new Material(ush);
                um.name = "glTF_URPLit";
                if (um.HasProperty("_Surface")) um.SetFloat("_Surface", 0f);   // Opaque
                if (um.HasProperty("_WorkflowMode")) um.SetFloat("_WorkflowMode", 1f); // Metallic
                um.SetOverrideTag("RenderType", "Opaque");
                um.renderQueue = -1;
                return um;
            }
        }
        var sh = Shader.Find("Standard");
        if (sh == null) sh = Shader.Find("Legacy Shaders/Diffuse");
        if (sh == null) sh = Shader.Find("Unlit/Color");
        var m = new Material(sh);
        m.name = "glTF_Standard";
        return m;
    }

    public Material GetDefaultMaterial(bool pointsSupport = false) { return NewMat(); }

    public Material GenerateMaterial(MaterialBase gltfMaterial, IGltfReadable gltf, bool pointsSupport = false)
    {
        var m = NewMat();
        if (gltfMaterial == null) return m;

        var pbr = gltfMaterial.PbrMetallicRoughness;
        if (pbr != null)
        {
            var baseCol = pbr.BaseColor;
            // 车模大量深色碳纤维/贴图缺失时会黑成一片，抬一个地板亮度保证形体可读
            float lum = 0.299f * baseCol.r + 0.587f * baseCol.g + 0.114f * baseCol.b;
            if (lum < 0.18f)
                baseCol = Color.Lerp(baseCol, new Color(0.55f, 0.57f, 0.60f, baseCol.a), 0.65f);
            baseCol.a = 1f;
            m.color = baseCol;
            bool urp = URPMode;
            if (urp)
            {
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseCol);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Mathf.Clamp(1f - pbr.roughnessFactor * 0.85f, 0.28f, 0.82f));
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", Mathf.Clamp01(pbr.metallicFactor) * 0.55f);
                if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 1f);
                if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 1f);
            }
            else
            {
                m.SetFloat("_Mode", 0f);
                m.SetOverrideTag("RenderType", "Opaque");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                m.SetInt("_ZWrite", 1);
                m.renderQueue = -1;
                m.SetFloat("_Metallic", Mathf.Clamp01(pbr.metallicFactor) * 0.5f);
                m.SetFloat("_Glossiness", Mathf.Clamp(1f - pbr.roughnessFactor, 0.25f, 0.75f));
                if (m.HasProperty("_Smoothness"))
                    m.SetFloat("_Smoothness", Mathf.Clamp01(1f - pbr.roughnessFactor));
            }

            if (pbr.BaseColorTexture != null)
            {
                var tex = gltf.GetTexture(pbr.BaseColorTexture.index);
                if (tex != null)
                {
                    if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                    m.mainTexture = tex;
                }
            }
        }

        return m;
    }
}
