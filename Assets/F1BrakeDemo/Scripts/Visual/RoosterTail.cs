using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 车尾扬水（rooster tail）：沿用 RainWorld 的粒子思路，挂在每台车两个后轮位置。
/// 发射率 = 车速 × 局部湿度；**全场每台车都发射**，高度压到 2~3m（太高会糊住整个画面）。
/// 单束上限 200 粒子，11 车 × 2 束 ≈ 4400 粒子封顶。
/// </summary>
public class RoosterTail : MonoBehaviour
{
    public CarController car;

    ParticleSystem[] _jets = new ParticleSystem[2];
    static readonly List<RoosterTail> _all = new List<RoosterTail>();
    static Material _mat;
    static Texture2D _tex;



    public static RoosterTail Attach(Transform carRoot, CarController c)
    {
        var go = new GameObject("RoosterTail");
        go.transform.SetParent(carRoot, false);
        var r = go.AddComponent<RoosterTail>();
        r.car = c;
        r.Build();
        return r;
    }

    void OnEnable() { if (!_all.Contains(this)) _all.Add(this); }
    void OnDisable() { _all.Remove(this); }

    static void EnsureAssets()
    {
        if (_tex == null) _tex = MakeTex();
        if (_mat == null)
        {
            var m = MaterialFactory.CreateOverlay(_tex, new Color(0.95f, 0.97f, 1f, 0.75f), 0.55f);
            _mat = m;
        }
    }

    void Build()
    {
        EnsureAssets();
        // 左后 / 右后各一束水雾
        Vector3[] pos = { new Vector3(-0.82f, 0.30f, -1.25f), new Vector3(0.82f, 0.30f, -1.25f) };
        for (int i = 0; i < 2; i++)
        {
            var go = new GameObject("Spray" + i);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos[i];

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.78f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.40f, 0.75f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.96f, 0.98f, 1f, 0.34f),
                                                                new Color(0.90f, 0.94f, 0.99f, 0.16f));
            main.gravityModifier = 0.75f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 150;

            var em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 0f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 26f;
            shape.radius = 0.18f;
            shape.rotation = new Vector3(-72f, 0f, 0f);   // 朝车后上方喷
            shape.scale = new Vector3(1f, 1f, 1f);

            // 速度：向车后 + 向上（Local 空间 → 跟着车头朝向走）
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = new ParticleSystem.MinMaxCurve(-0.9f, 0.9f);
            vel.y = new ParticleSystem.MinMaxCurve(2.2f, 3.6f);    // 适中高度：约 2~3m 就散掉
            vel.z = new ParticleSystem.MinMaxCurve(-2.0f, -0.8f);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.45f, 1f, 1.55f));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.55f, 0.35f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.material = _mat;
            r.sortingFudge = 10f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            ps.Play();
            _jets[i] = ps;
        }
    }

    /// <summary>全场每台车都发射，不再按距离裁剪（远处车自然被透视压小）。</summary>
    public static void TickAll(float dt)
    {
        if (_all.Count == 0) return;
        float wet = WetnessSystem.Value;
        for (int i = 0; i < _all.Count; i++)
        {
            RoosterTail r = _all[i];
            if (r == null || r.car == null) continue;
            r.Apply(wet, dt);
        }
    }

    void Apply(float wet, float dt)
    {
        float speed = car != null ? car.Speed : 0f;
        // 车速 20 m/s 以上才起水雾，越高越浓
        float k = Mathf.Clamp01((speed - 18f) / 55f) * Mathf.Clamp01((wet - 0.15f) / 0.65f);
        if (car != null && car.Spinning) k = Mathf.Max(k, 0.35f * wet);
        float targetRate = 230f * k * wet;

        for (int i = 0; i < _jets.Length; i++)
        {
            ParticleSystem ps = _jets[i];
            if (ps == null) continue;
            var em = ps.emission;
            float cur = em.rateOverTime.constant;
            em.rateOverTime = Mathf.MoveTowards(cur, targetRate, 900f * dt);
            var main = ps.main;
            main.startSizeMultiplier = Mathf.Lerp(0.80f, 1.15f, wet);
        }
    }

    static Texture2D MakeTex()
    {
        const int s = 64;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f) / s - 0.5f;
                float dy = (y + 0.5f) / s - 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                float a = Mathf.Pow(Mathf.Clamp01(1f - d), 1.8f);
                a *= 0.65f + 0.35f * Mathf.PerlinNoise(x * 0.21f, y * 0.21f);   // 轻微絮状
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        return tex;
    }
}
