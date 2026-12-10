using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// URP 表现层：全局后处理 Volume（ACES 色调映射 + Bloom + 暗角 + 色彩 + 颗粒）与程序化天空盒。
/// 目标：1080p 60fps 的"转播感"，不追求物理正确。
/// </summary>
public static class VisualRig
{
    static Material _sky;
    static bool _postReady;

    public static void SetupPostFX()
    {
        if (_postReady) return;
        _postReady = true;

        var go = new GameObject("PostFX_Volume");
        var vol = go.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.priority = 10f;

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        vol.profile = profile;

        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);

        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(1.05f);
        bloom.intensity.Override(0.30f);
        bloom.scatter.Override(0.72f);
        bloom.tint.Override(new Color(1f, 0.97f, 0.94f));

        var ca = profile.Add<ColorAdjustments>(true);
        ca.postExposure.Override(-0.25f);
        ca.contrast.Override(16f);
        ca.saturation.Override(8f);
        ca.colorFilter.Override(new Color(1f, 0.99f, 0.98f));

        var smh = profile.Add<ShadowsMidtonesHighlights>(true);
        smh.shadows.Override(new Vector4(0.92f, 0.96f, 1.04f, 0f));
        smh.highlights.Override(new Vector4(1.04f, 1.01f, 0.96f, 0f));

        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.24f);
        vig.smoothness.Override(0.45f);
        vig.color.Override(new Color(0.02f, 0.02f, 0.03f));

        var grain = profile.Add<FilmGrain>(true);
        grain.type.Override(FilmGrainLookup.Thin1);
        grain.intensity.Override(0.12f);

        var ca2 = Camera.main;
        if (ca2 != null) EnableCameraPost(ca2);
    }

    public static void EnableCameraPost(Camera cam)
    {
        if (cam == null) return;
        var data = cam.GetComponent<UniversalAdditionalCameraData>();
        if (data == null) data = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.TemporalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;
        data.renderShadows = true;
    }

    // ---------------------------------------------------------------- 天空

    static Cubemap _cube;
    static GameObject _dome;
    static Material _domeMat;
    static int _skyHash;

    public static void SetupSky(TimeOfDay tod, Weather weather)
    {
        Color zenith, horizon, groundCol, sunCol;
        float sunYaw, sunPitch;

        switch (tod)
        {
            case TimeOfDay.Dusk:
                zenith = new Color(0.20f, 0.30f, 0.55f);
                horizon = new Color(0.98f, 0.58f, 0.32f);
                groundCol = new Color(0.16f, 0.12f, 0.12f);
                sunCol = new Color(1f, 0.72f, 0.42f);
                sunYaw = -70f; sunPitch = 12f;
                break;
            case TimeOfDay.Night:
                zenith = new Color(0.02f, 0.04f, 0.10f);
                horizon = new Color(0.10f, 0.16f, 0.28f);
                groundCol = new Color(0.03f, 0.03f, 0.05f);
                sunCol = new Color(0.55f, 0.65f, 1f);
                sunYaw = -20f; sunPitch = 38f;
                break;
            default:
                zenith = new Color(0.16f, 0.34f, 0.72f);
                horizon = new Color(0.66f, 0.78f, 0.90f);
                groundCol = new Color(0.26f, 0.27f, 0.26f);
                sunCol = new Color(1f, 0.97f, 0.90f);
                sunYaw = -35f; sunPitch = 48f;
                break;
        }

        if (weather == Weather.Rain)
        {
            zenith = Color.Lerp(zenith, new Color(0.28f, 0.30f, 0.34f), 0.85f);
            horizon = Color.Lerp(horizon, new Color(0.52f, 0.55f, 0.58f), 0.85f);
        }
        else if (weather == Weather.Cloudy)
        {
            zenith = Color.Lerp(zenith, new Color(0.52f, 0.58f, 0.66f), 0.7f);
            horizon = Color.Lerp(horizon, new Color(0.74f, 0.78f, 0.82f), 0.7f);
        }

        int hash = zenith.GetHashCode() ^ horizon.GetHashCode() ^ groundCol.GetHashCode() ^ sunCol.GetHashCode()
                 ^ Mathf.RoundToInt(sunYaw * 10f) ^ Mathf.RoundToInt(sunPitch * 10f);
        if (_dome == null) BuildDome();
        if (hash != _skyHash)
        {
            _skyHash = hash;
            var tex = MakeSkyTexture(zenith, horizon, groundCol, sunCol, sunYaw, sunPitch);
            if (_domeMat != null)
            {
                _domeMat.SetTexture("_BaseMap", tex);
                _domeMat.SetTexture("_MainTex", tex);
            }
            _cube = BuildCubemap(tex);
            RenderSettings.customReflectionTexture = _cube;
        }

        // 天空穹顶自己就是背景；环境光与反射都用烘焙出来的 cubemap（无 Skybox shader 也能有 IBL）
        RenderSettings.skybox = null;
        RenderSettings.sun = GameEnvironment.Sun;
        Color amb = Color.Lerp(horizon, zenith, 0.35f) * (tod == TimeOfDay.Night ? 0.22f : 0.26f);
        RenderSettings.ambientMode = AmbientMode.Custom;
        RenderSettings.ambientLight = amb;
        RenderSettings.ambientIntensity = 0.6f;
        DynamicGI.UpdateEnvironment();
    }

    static void BuildDome()
    {
        var go = new GameObject("SkyDome");
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = MakeDomeMesh(28, 64);

        var mr = go.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = LightProbeUsage.Off;
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;

        var sh = MaterialFactory.RefShader("URPRefs/URPRef_Unlit", "Universal Render Pipeline/Unlit");
        _domeMat = new Material(sh) { name = "SkyDomeMat" };
        if (_domeMat.HasProperty("_Surface")) _domeMat.SetFloat("_Surface", 0f);
        if (_domeMat.HasProperty("_Cull")) _domeMat.SetFloat("_Cull", 1f);      // 只渲染内表面
        if (_domeMat.HasProperty("_ZWrite")) _domeMat.SetFloat("_ZWrite", 0f);
        if (_domeMat.HasProperty("_BaseColor")) _domeMat.SetColor("_BaseColor", Color.white);
        _domeMat.SetColor("_Color", Color.white);
        _domeMat.renderQueue = 1000;                                          // Background
        mr.sharedMaterial = _domeMat;
        _dome = go;
    }

    static Cubemap BuildCubemap(Texture2D equirect)
    {
        const int S = 64;
        var cube = new Cubemap(S, TextureFormat.RGBA32, false);
        for (int f = 0; f < 6; f++)
        {
            var face = (CubemapFace)f;
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
            {
                float v = (y + 0.5f) / S * 2f - 1f;
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2f - 1f;
                    Vector3 dir;
                    switch (face)
                    {
                        case CubemapFace.PositiveX: dir = new Vector3(1f, -v, -u); break;
                        case CubemapFace.NegativeX: dir = new Vector3(-1f, -v, u); break;
                        case CubemapFace.PositiveY: dir = new Vector3(u, 1f, v); break;
                        case CubemapFace.NegativeY: dir = new Vector3(u, -1f, -v); break;
                        case CubemapFace.PositiveZ: dir = new Vector3(u, -v, 1f); break;
                        default: dir = new Vector3(-u, -v, -1f); break;
                    }
                    dir.Normalize();
                    float yaw = Mathf.Atan2(dir.z, dir.x);
                    float eu = Mathf.Repeat(yaw / (Mathf.PI * 2f) + 0.5f, 1f);
                    float ev = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) / Mathf.PI + 0.5f;
                    px[y * S + x] = equirect.GetPixelBilinear(eu, ev);
                }
            }
            cube.SetPixels(px, face);
        }
        cube.Apply(false, false);
        return cube;
    }

    static Mesh MakeDomeMesh(int rings, int segs)
    {
        var verts = new Vector3[(rings + 1) * (segs + 1)];
        var uvs = new Vector2[verts.Length];
        var tris = new System.Collections.Generic.List<int>(rings * segs * 6);
        for (int r = 0; r <= rings; r++)
        {
            float v = (float)r / rings;
            float phi = (v - 0.5f) * Mathf.PI;            // -90°..+90°
            for (int s = 0; s <= segs; s++)
            {
                float u = (float)s / segs;
                float theta = u * Mathf.PI * 2f;
                int i = r * (segs + 1) + s;
                float cy = Mathf.Cos(phi), sy = Mathf.Sin(phi);
                verts[i] = new Vector3(cy * Mathf.Cos(theta), sy, cy * Mathf.Sin(theta)) * 4000f;
                uvs[i] = new Vector2(u, v);
            }
        }
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < segs; s++)
            {
                int i0 = r * (segs + 1) + s;
                int i1 = i0 + 1;
                int i2 = i0 + segs + 1;
                int i3 = i2 + 1;
                tris.Add(i0); tris.Add(i2); tris.Add(i1);
                tris.Add(i1); tris.Add(i2); tris.Add(i3);
            }
        }
        var m = new Mesh { name = "SkyDome" };
        m.vertices = verts;
        m.uv = uvs;
        m.triangles = tris.ToArray();
        m.RecalculateBounds();
        m.bounds = new Bounds(Vector3.zero, Vector3.one * 9000f);
        return m;
    }

    static Texture2D MakeSkyTexture(Color zenith, Color horizon, Color ground, Color sunCol, float sunYaw, float sunPitch)
    {
        const int W = 512, H = 256;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false, false);
        tex.wrapModeU = TextureWrapMode.Repeat;
        tex.wrapModeV = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color[W * H];

        float sunU = Mathf.Repeat((sunYaw + 180f) / 360f, 1f);
        float sunV = 0.5f + Mathf.Clamp(sunPitch, -85f, 85f) / 180f;

        for (int y = 0; y < H; y++)
        {
            float v = (y + 0.5f) / H;
            float elev = (v - 0.5f) * 180f;                  // -90..90
            for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f) / W;
                Color c;
                if (elev >= 0f)
                {
                    float t = Mathf.Clamp01(elev / 90f);
                    c = Color.Lerp(horizon, zenith, Mathf.Pow(t, 0.55f));
                }
                else
                {
                    c = Color.Lerp(horizon, ground, Mathf.Clamp01(-elev / 18f));
                }

                // 太阳辉光（球面角度距离）
                float du = Mathf.Abs(u - sunU); du = Mathf.Min(du, 1f - du) * 360f * Mathf.Cos(elev * Mathf.Deg2Rad);
                float dv = elev - sunPitch;
                float d = Mathf.Sqrt(du * du + dv * dv);
                float core = Mathf.Exp(-Mathf.Pow(d / 2.2f, 2f));
                float halo = Mathf.Exp(-Mathf.Pow(d / 18f, 2f)) * 0.55f;
                c += sunCol * (core * 0.9f + halo);
                c.a = 1f;
                px[y * W + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.Apply(false, false);
        return tex;
    }
}
