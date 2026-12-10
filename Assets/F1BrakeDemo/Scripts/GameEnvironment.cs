using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// P1-2 光照预设：正午 / 黄昏 / 夜战。天气不再硬编码一套倍率，
/// 而是先算出「全干基准」，再交给 WetnessSystem.ApplyWetness(wet) 用同一个 0~1 湿度插值：
///   太阳强度、环境光、天空亮度、雾浓度全部随湿度连续变化。
/// </summary>
public static class GameEnvironment
{
    public static Light Sun;
    public static Camera Cam;

    // 干地基准（由 Apply 按时段算好，ApplyWetness 每帧只做插值）
    static Color _sunColor, _ambient, _bg, _fogColor;
    static float _sunIntensity, _ambientIntensity, _fogDensity;
    static TimeOfDay _tod = TimeOfDay.Noon;
    static bool _ready;
    static float _lastWet = -1f;

    public static void Configure(Light sun, Camera cam)
    {
        Sun = sun;
        Cam = cam;
    }

    public static void Apply(TimeOfDay tod, Weather weather)
    {
        _tod = tod;

        switch (tod)
        {
            case TimeOfDay.Dusk:
                _sunColor = new Color(1f, 0.62f, 0.38f);
                _sunIntensity = 0.80f;
                _ambient = new Color(0.34f, 0.28f, 0.3f);
                _ambientIntensity = 0.75f;
                _bg = new Color(0.42f, 0.28f, 0.26f);
                _fogColor = new Color(0.5f, 0.35f, 0.3f);
                _fogDensity = 0.004f;
                break;
            case TimeOfDay.Night:
                _sunColor = new Color(0.52f, 0.64f, 1f);
                _sunIntensity = 0.32f;
                _ambient = new Color(0.14f, 0.16f, 0.24f);
                _ambientIntensity = 0.55f;
                _bg = new Color(0.04f, 0.06f, 0.12f);
                _fogColor = new Color(0.05f, 0.07f, 0.13f);
                _fogDensity = 0.006f;
                break;
            default:
                _sunColor = new Color(1f, 0.97f, 0.92f);
                _sunIntensity = 0.95f;
                _ambient = new Color(0.55f, 0.60f, 0.68f);
                _ambientIntensity = 1.25f;
                _bg = new Color(0.55f, 0.68f, 0.82f);
                _fogColor = new Color(0.6f, 0.7f, 0.8f);
                _fogDensity = 0.0015f;
                break;
        }

        if (Sun != null)
        {
            Vector3 euler = tod == TimeOfDay.Dusk ? new Vector3(12f, -70f, 0f)
                          : tod == TimeOfDay.Night ? new Vector3(38f, -20f, 0f)
                          : new Vector3(48f, -35f, 0f);
            Sun.transform.rotation = Quaternion.Euler(euler);
            Sun.color = _sunColor;
        }

        _ready = true;
        _lastWet = -1f;
        ApplyWetness(WetnessSystem.Value);

        VisualRig.SetupSky(tod, WetnessSystem.Value > 0.5f ? Weather.Rain : weather);
        if (Cam != null)
        {
            VisualRig.EnableCameraPost(Cam);
        }
    }

    /// <summary>唯一入口：一个 0~1 湿度同时压太阳、环境光、天空亮度与雾浓度。</summary>
    public static void ApplyWetness(float wet)
    {
        if (!_ready) return;
        wet = Mathf.Clamp01(wet);
        if (Mathf.Abs(wet - _lastWet) < 0.002f) return;
        _lastWet = wet;

        float sunI = _sunIntensity * Mathf.Lerp(1f, 0.74f, wet);
        Color ambient = _ambient * Mathf.Lerp(1f, 1.04f, wet);
        Color bg = Color.Lerp(_bg, new Color(0.60f, 0.64f, 0.68f), 0.70f * wet);
        Color fog = Color.Lerp(_fogColor, new Color(0.58f, 0.62f, 0.66f), 0.65f * wet);
        float fogD = _fogDensity * Mathf.Lerp(1f, 1.45f, wet);

        // 天空亮度：unity_SpecCube0 由 SetupSky 的天空盒决定，这里直接压主光与环境光照射的天空色调
        if (Sun != null) Sun.intensity = sunI;

        RenderSettings.ambientLight = ambient * _ambientIntensity;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = fog;
        RenderSettings.fogDensity = fogD;

        if (Cam != null)
        {
            bool skyOk = RenderSettings.skybox != null && RenderSettings.skybox.shader != null && RenderSettings.skybox.shader.isSupported;
            Cam.clearFlags = skyOk ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            Cam.backgroundColor = bg;
        }
    }
}
