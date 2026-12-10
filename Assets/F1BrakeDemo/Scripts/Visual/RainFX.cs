using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 雨天表现（程序生成，零外部贴图）+ 对标 F1 25 的雨天方案：
///  · RainScreenFX：只剩挡风玻璃上的水珠（落上玻璃 → 聚珠 → 悬停 → 下滑）。
///    车速越高，水珠被"吹"得越斜、下滑越快；停车时才是慢慢淌。
///    旧的屏幕雨丝层已删除（那层就是"灰方块/糊一屏"的来源），雨的存在感交给 wetness 全链路 + 车尾扬水。
///  · RainWorld：世界空间雨丝粒子，强度由 WetnessSystem.RainIntensity 驱动（雨停立刻收）。
/// </summary>
public class RainScreenFX : MonoBehaviour
{
    class Bead { public RectTransform rt; public Image img; public float w, ttl, vy, t, baseA; public int st; }

    Bead[] _beads;     // 会下滑的大水珠
    Bead[] _micro;     // 贴在面镜上的小水点（几乎不动）
    Image _film;       // 面镜边缘的水膜/水汽
    RectTransform _root;
    Vector2 _sz = new Vector2(1000f, 1664f);
    bool _on;

    /// <summary>0~1，由车速写入：影响水珠下滑速度与倾斜角（反向"风"）。</summary>
    public float Speed01 { get; set; }

    /// <summary>-1~1，车身横向速度（右为正）：水珠被吹向行进的反侧，转弯/漂移时明显偏斜。</summary>
    public float SideWind { get; set; }

    /// <summary>0~1，赛道湿度：干了水珠要把自己收掉（不然晴天还挂着雨点）。</summary>
    public float Wet01 { get; set; } = 1f;

    float _wetMul = 1f;

    public static RainScreenFX Attach(Transform canvas)
    {
        var go = new GameObject("RainScreenFX", typeof(RectTransform));
        go.transform.SetParent(canvas, false);
        go.transform.SetAsFirstSibling();     // 在 HUD 之下、3D 之上
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var fx = go.AddComponent<RainScreenFX>();
        fx.Build();
        fx.SetRain(false);
        return fx;
    }

    Sprite _sBead;

    void Build()
    {
        _root = (RectTransform)transform;
        var tex = MakeBeadTex();
        _sBead = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);

        // ① 湿膜：面镜四周一圈水汽，中间留清（不然挡视野）
        var fgo = new GameObject("Film", typeof(RectTransform));
        fgo.transform.SetParent(transform, false);
        fgo.transform.SetAsFirstSibling();
        _film = fgo.AddComponent<Image>();
        _film.sprite = Sprite.Create(MakeFilmTex(), new Rect(0, 0, 256, 256), new Vector2(0.5f, 0.5f), 100f);
        _film.raycastTarget = false;
        _film.color = new Color(0.84f, 0.90f, 1f, 0.28f);
        var frt = (RectTransform)fgo.transform;
        frt.anchorMin = Vector2.zero;
        frt.anchorMax = Vector2.one;
        frt.offsetMin = Vector2.zero;
        frt.offsetMax = Vector2.zero;

        // ② 小水点：数量多、几乎不动，靠边缘更密（面镜边框挂水）
        const int nm = 560;
        _micro = new Bead[nm];
        for (int i = 0; i < nm; i++)
        {
            var b = new Bead();
            b.rt = NewImg("Micro" + i, _sBead, out b.img);
            RespawnMicro(b, true);
            _micro[i] = b;
        }

        // ③ 会滑的大水珠：数量少、拖长痕
        const int nb = 40;
        _beads = new Bead[nb];
        for (int i = 0; i < nb; i++)
        {
            var b = new Bead();
            b.rt = NewImg("Bead" + i, _sBead, out b.img);
            Respawn(b);
            b.t = Random.Range(0f, b.ttl);
            _beads[i] = b;
        }
    }

    RectTransform NewImg(string name, Sprite sp, out Image img)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(transform, false);
        img = go.AddComponent<Image>();
        img.sprite = sp;
        img.raycastTarget = false;
        img.preserveAspect = false;
        img.color = new Color(1f, 1f, 1f, 0f);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        return rt;
    }

    /// <summary>偏向左右两侧边缘的落点：70% 落在距边缘 45% 的带里，越靠边越密。</summary>
    Vector2 EdgePos()
    {
        float hw = _sz.x * 0.5f, hh = _sz.y * 0.5f;
        float x;
        if (Random.value < 0.78f)
        {
            float side = Random.value < 0.5f ? -1f : 1f;
            float d = Mathf.Pow(Random.value, 2.0f) * hw * 0.40f;
            x = side * (hw - d);
        }
        else x = Random.Range(-hw, hw);
        float y = Random.Range(-hh, hh);
        return new Vector2(x, y);
    }

    void RespawnMicro(Bead b, bool initial)
    {
        float rk = Random.value;
        b.w = rk < 0.10f ? Random.Range(12f, 22f)
            : (rk < 0.38f ? Random.Range(6f, 11.5f) : Random.Range(2.2f, 5.2f));
        b.rt.sizeDelta = new Vector2(b.w, b.w * Random.Range(0.88f, 1.18f));
        b.rt.anchoredPosition = EdgePos();
        b.rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-25f, 25f));
        b.ttl = Random.Range(3.5f, 9f);
        b.t = initial ? Random.Range(0f, b.ttl) : 0f;
        b.baseA = Random.Range(0.45f, 0.88f);
        SetA(b.img, initial ? b.baseA : 0f);
    }

    void Respawn(Bead b)
    {
        float hw = _sz.x * 0.5f - 30f;
        float hh = _sz.y * 0.5f;
        _wetMul = Mathf.Clamp01((Wet01 - 0.34f) / 0.45f);
        b.w = Random.value < 0.14f ? Random.Range(15f, 23f) : Random.Range(7f, 14f);
        b.rt.sizeDelta = new Vector2(b.w, b.w);
        b.rt.anchoredPosition = new Vector2(Random.Range(-hw, hw), Random.Range(-hh + 40f, hh - 40f));
        b.rt.localRotation = Quaternion.identity;
        b.ttl = Random.Range(2.0f, 5.5f);
        b.vy = Random.Range(60f, 190f);
        b.t = 0f;
        b.st = 0;
        b.baseA = 0.62f;
        SetA(b.img, 0f);
    }

    void SetA(Image i, float a)
    {
        var c = i.color;
        c.r = 0.93f; c.g = 0.96f; c.b = 1f; c.a = Mathf.Clamp01(a) * _wetMul;
        i.color = c;
    }

    public void SetRain(bool on)
    {
        _on = on;
        if (gameObject.activeSelf != on) gameObject.SetActive(on);
    }

    void Update()
    {
        if (!_on) return;
        var r = _root.rect;
        if (r.width > 10f) _sz = new Vector2(r.width, r.height);
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        float s = Mathf.Clamp01(Speed01);
        float hh = _sz.y * 0.5f;

        // 车越快，面镜上的水膜被压薄、边缘水汽更明显
        if (_film != null)
        {
            var fc = _film.color;
            fc.a = Mathf.Lerp(0.26f, 0.40f, s) * _wetMul;
            _film.color = fc;
        }

        // —— 小水点：贴上、停留、被风慢慢吹薄消失
        for (int i = 0; i < _micro.Length; i++)
        {
            var b = _micro[i];
            b.t += dt;
            float k = Mathf.Clamp01(b.t / 0.6f) * Mathf.Clamp01((b.ttl - b.t) / 0.9f);
            SetA(b.img, b.baseA * k);
            if (b.t >= b.ttl) RespawnMicro(b, false);
        }

        // 车速越高：水珠被吹得越斜、下滑越快；静止时几乎只慢慢淌
        float side = Mathf.Clamp(SideWind, -1f, 1f);
        float slant = -34f * s - 26f * side;
        float flow = 1f + 3.2f * s + 1.2f * Mathf.Abs(side);
        float drift = -2.4f * s - 3.4f * side;

        for (int i = 0; i < _beads.Length; i++)
        {
            var b = _beads[i];
            b.t += dt;
            if (b.st == 0)
            {
                float k = Mathf.Clamp01(b.t / 0.45f);
                SetA(b.img, b.baseA * k);
                if (k >= 1f)
                {
                    b.st = 1;
                    b.t = 0f;
                    b.ttl *= Mathf.Lerp(1f, 0.22f, s);
                }
            }
            else if (b.st == 1)
            {
                float g = 1f + 0.16f * Mathf.Clamp01(b.t / Mathf.Max(0.1f, b.ttl));
                b.rt.sizeDelta = new Vector2(b.w * g, b.w * g);
                b.rt.localRotation = Quaternion.Euler(0f, 0f, slant * Mathf.Clamp01(b.t * 1.4f));
                SetA(b.img, b.baseA);
                if (b.t > b.ttl)
                {
                    b.t = 0f;
                    b.st = Random.value < (0.55f + 0.4f * s) ? 2 : 3;
                }
            }
            else if (b.st == 2)
            {
                var p = b.rt.anchoredPosition;
                p.y -= b.vy * flow * (1f + 0.06f * b.t) * dt;
                p.x += drift * b.vy * 0.06f * dt + Mathf.Sin(b.t * 5.5f) * (6f - 4f * s) * dt;
                p.x += side * 90f * dt;
                b.rt.anchoredPosition = p;
                float st = Mathf.Min(2.8f, 1f + b.t * (2.2f + 2f * s));
                b.rt.sizeDelta = new Vector2(b.w, b.w * st);
                b.rt.localRotation = Quaternion.Euler(0f, 0f, slant);
                SetA(b.img, Mathf.Lerp(b.baseA, 0.12f, Mathf.Clamp01(b.t / 1.6f)));
                if (p.y < -hh - 70f || Mathf.Abs(p.x) > _sz.x * 0.55f) Respawn(b);
            }
            else
            {
                float k = Mathf.Clamp01(b.t / 0.8f);
                SetA(b.img, b.baseA * (1f - k));
                if (k >= 1f) Respawn(b);
            }
        }
    }

    // ---------------- 程序化贴图 ----------------

    /// <summary>一颗水珠：软边圆 + 暗边 + 边缘反光 + 左上高光（让水滴有体积感）。</summary>
    static Texture2D MakeBeadTex()
    {
        int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n - 0.5f;
                float dy = (y + 0.5f) / n - 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / 0.5f;

                float body = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.50f, 0.98f, d));
                float rim = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.66f, 0.90f, d))
                          * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.92f, 1.0f, d)));
                float hi = Mathf.Exp(-(((dx + 0.13f) * (dx + 0.13f) + (dy - 0.14f) * (dy - 0.14f)) / 0.008f));
                float hi2 = Mathf.Exp(-(((dx - 0.16f) * (dx - 0.16f) + (dy + 0.18f) * (dy + 0.18f)) / 0.012f));

                // 底边比顶边亮（光从下方折射穿过水滴），是一眼像水的关键
                float low = Mathf.Clamp01(dy * 3.2f + 0.5f);
                float rimW = rim * (0.62f + 0.60f * low);
                float a = Mathf.Clamp01(body * 0.26f + rimW * 0.92f + hi * 1.00f + hi2 * 0.30f);
                float c = Mathf.Clamp01(0.74f + rimW * 0.14f + hi * 0.26f);
                px[y * n + x] = new Color32((byte)(c * 246f), (byte)(c * 250f), 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false, false);
        return tex;
    }

    /// <summary>面镜四周的水膜：中间透明，越靠边越白，带一点絮状不均匀。</summary>
    static Texture2D MakeFilmTex()
    {
        int n = 256;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f;
                float v = (y + 0.5f) / n * 2f - 1f;
                // 椭圆形边缘权重（屏幕是竖的，所以 x 方向收得更快）
                float r = Mathf.Sqrt(u * u * 1.0f + v * v * 0.62f);
                float edge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.74f, 1.20f, r));
                float nz = Mathf.PerlinNoise(x * 0.13f, y * 0.13f) * 0.45f
                         + Mathf.PerlinNoise(x * 0.34f, y * 0.34f) * 0.35f
                         + Mathf.PerlinNoise(x * 0.90f, y * 0.90f) * 0.20f;
                float a = Mathf.Clamp01(edge * (0.35f + 0.75f * nz));
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false, false);
        return tex;
    }
}

/// <summary>世界空间雨丝：一个跟随相机的 Box 发射器，Stretched Billboard，1 个 draw call；强度由 wetness 驱动。</summary>
public class RainWorld : MonoBehaviour
{
    Transform _cam;
    ParticleSystem _ps;
    bool _on;
    float _rate = 600f;

    public static RainWorld Attach(Transform parent, Camera cam)
    {
        var go = new GameObject("RainWorld");
        go.transform.SetParent(parent, false);
        var rw = go.AddComponent<RainWorld>();
        rw._cam = cam != null ? cam.transform : null;
        rw.Build();
        rw.SetRain(false);
        return rw;
    }

    void Build()
    {
        _ps = gameObject.AddComponent<ParticleSystem>();
        _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = _ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = 1.05f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
        main.startColor = new Color(0.88f, 0.93f, 1f, 0.24f);
        main.maxParticles = 520;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 0f;

        var em = _ps.emission;
        em.enabled = true;
        em.rateOverTime = 0f;

        var shape = _ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(46f, 1f, 46f);
        shape.position = new Vector3(0f, 12f, 0f);

        var vel = _ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-2.5f, 2.5f);
        vel.y = new ParticleSystem.MinMaxCurve(-26f, -34f);
        vel.z = new ParticleSystem.MinMaxCurve(-2.5f, 2.5f);

        var r = GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.009f;
        r.lengthScale = 2.8f;
        r.material = MakeMat();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortingFudge = 0f;
    }

    static Material MakeMat()
    {
        var m = MaterialFactory.CreateOverlay(null, new Color(0.88f, 0.92f, 1f, 0.60f), 0.2f);
        m.name = "RainStreak";
        return m;
    }

    public void SetRain(bool on)
    {
        _on = on;
        if (_ps == null) return;
        if (on)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            _ps.Play();
        }
        else
        {
            _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    void Update()
    {
        if (!_on || _ps == null) return;
        // 降水强度：雨停 → 立刻收（但赛道还会湿一阵）
        float k = Mathf.Clamp01(WetnessSystem.RainIntensity);
        var em = _ps.emission;
        em.rateOverTime = Mathf.MoveTowards(em.rateOverTime.constant, _rate * k, 900f * Time.deltaTime);
    }

    void LateUpdate()
    {
        if (_cam == null) return;
        Vector3 f = _cam.forward;
        f.y = 0f;
        if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
        f.Normalize();
        transform.position = _cam.position + f * 14f - Vector3.up * 6f;
    }
}
