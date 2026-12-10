using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 变体裁剪：URP Lit 默认会编出十几万变体（各种 lightmap / 附加光 / 光照探针组合）。
/// 这套游戏只有：一盏主光 + 3 级联软阴影 + 指数雾 + 少量自发光，没有烘焙、没有附加光、没有法线贴图。
/// 所以只保留「关键词集合全部落在白名单内」的变体，其余在打包期直接丢掉。
/// </summary>
public class URPShaderStripper : IPreprocessShaders
{
    // 全场景真正会用到的关键词
    static readonly HashSet<string> Keep = new HashSet<string>
    {
        "_MAIN_LIGHT_SHADOWS",
        "_MAIN_LIGHT_SHADOWS_CASCADE",
        "_MAIN_LIGHT_SHADOWS_SCREEN",
        "_SHADOWS_SOFT",
        "_SHADOWS_SOFT_LOW",
        "_SHADOWS_SOFT_MEDIUM",
        "_SHADOWS_SOFT_HIGH",
        "FOG_LINEAR",
        "FOG_EXP",
        "FOG_EXP2",
        "_EMISSION",
        "_ENVIRONMENTREFLECTIONS_OFF",
        "_SPECULARHIGHLIGHTS_OFF",
        "_RECEIVE_SHADOWS_OFF",
        "_SPECULAR_SETUP",
        "_ALPHATEST_ON",
        "_WRITE_RENDERING_LAYERS",
    };

    public int callbackOrder { get { return 0; } }

    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
    {
        string n = shader.name;
        // 暂时停用：允许表太窄会把运行期需要的变体一起裁掉（材质退回洋红错误着色器）
        if (true) return;
        bool heavy = n == "Universal Render Pipeline/Lit";

        int before = data.Count;
        for (int i = data.Count - 1; i >= 0; i--)
        {
            var kws = data[i].shaderKeywordSet.GetShaderKeywords();
            bool ok = true;
            for (int k = 0; k < kws.Length; k++)
            {
                string kn = kws[k].name;
                if (string.IsNullOrEmpty(kn)) continue;
                if (kn.StartsWith("SHADER_API_")) continue;   // 平台宏不参与裁剪
                if (kn.StartsWith("UNITY_")) continue;
                if (!Keep.Contains(kn)) { ok = false; break; }
            }
            if (!ok) data.RemoveAt(i);
        }
        if (before != data.Count)
            Debug.Log("[Stripper] " + n + " / " + snippet.passName + " : " + before + " -> " + data.Count);
    }
}
