using UnityEngine;

/// <summary>
/// 程序化贴图库：沥青、草地、砂石、混凝土、观众、广告牌、天空云。
/// 全部运行时生成，不依赖任何外部美术资源；所有噪声做了无缝（tileable）混合。
/// </summary>
public static class TexGen
{
    // ---------------------------------------------------------------- 基础工具

    /// 无缝 Perlin：把 (u,v) 映射到 4 个角做双线性混合，消除平铺接缝
    static float Seamless(float u, float v, float freq)
    {
        float x = u * freq, y = v * freq;
        float n00 = Mathf.PerlinNoise(x, y);
        float n10 = Mathf.PerlinNoise(x - freq, y);
        float n01 = Mathf.PerlinNoise(x, y - freq);
        float n11 = Mathf.PerlinNoise(x - freq, y - freq);
        float fx = u, fy = v;
        return Mathf.Lerp(Mathf.Lerp(n00, n10, fx), Mathf.Lerp(n01, n11, fx), fy);
    }

    static float Fbm(float u, float v, int octaves, float baseFreq)
    {
        float sum = 0f, amp = 0.5f, f = baseFreq;
        for (int i = 0; i < octaves; i++)
        {
            sum += Seamless(u, v, f) * amp;
            amp *= 0.5f;
            f *= 2f;
        }
        return sum;
    }

    static Texture2D New(int size, string name)
    {
        return new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = name,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 8
        };
    }

    static System.Random _rng = new System.Random(20261208);
    static float Rnd() { return (float)_rng.NextDouble(); }

    // ---------------------------------------------------------------- 路面

    /// 沥青：底色 + 骨料颗粒 + 大尺度斑驳 + 沿 V 方向的两条轮迹（更深更亮）
    public static Texture2D Asphalt(int size = 512)
    {
        var tex = New(size, "Asphalt");
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = y / (float)size;
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size;
                float grit = Rnd();                                   // 骨料
                float patch = Fbm(u, v, 4, 6f);                       // 修补斑块
                float fine = Fbm(u, v, 3, 40f);                       // 细纹

                float baseV = 0.185f + patch * 0.055f + fine * 0.03f + grit * 0.045f;

                // 轮迹：两条沿赛道方向的带子更干净更亮（橡胶抛光）
                float laneDist = Mathf.Min(Mathf.Abs(u - 0.30f), Mathf.Abs(u - 0.70f));
                float racing = Mathf.Clamp01(1f - laneDist / 0.10f);
                baseV += racing * 0.05f * (0.6f + patch * 0.4f);

                // 极少数亮点（石子反光）
                if (grit > 0.992f) baseV += 0.10f;

                px[y * size + x] = new Color(baseV * 1.02f, baseV, baseV * 0.98f, 1f);
            }
        }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    /// <summary>积水遮罩：不规则水洼（沿赛道方向拉长），用作路面 emission 贴图 → 湿天出现不规则反光。</summary>
    public static Texture2D PuddleMask(int size = 256)
    {
        var tex = New(size, "PuddleMask");
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = y / (float)size;
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size;
                // 沿 v 拉伸的低频噪声 → 细长水洼；叠一层高频做水洼边缘的碎边
                float big = Fbm(u * 0.55f, v * 0.13f, 4, 5f);
                float mid = Fbm(u * 1.8f, v * 0.55f, 3, 11f);
                float edge = Fbm(u * 4f, v * 1.6f, 2, 26f);
                float m = big * 0.62f + mid * 0.26f + edge * 0.12f;
                // 阈值：只有一小部分路面是水洼
                float w = Mathf.Clamp01((m - 0.437f) / 0.100f);
                w = w * w * (3f - 2f * w);
                float grain = (Rnd() - 0.5f) * 0.06f;
                float c = Mathf.Clamp01(w * 0.92f + grain * w);
                px[y * size + x] = new Color(c, c, c, Mathf.Clamp01(w));   // alpha = 光滑度（水洼才反光）
            }
        }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    /// 草地：深浅绿噪声 + 少量枯黄斑
    public static Texture2D Grass(int size = 256)
    {
        var tex = New(size, "Grass");
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = y / (float)size;
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size;
                float n = Fbm(u, v, 4, 10f);
                float fine = Fbm(u, v, 2, 48f);
                float dry = Mathf.Clamp01(Fbm(u, v, 2, 3f) - 0.55f) * 2f;

                Color green = new Color(0.20f + n * 0.10f, 0.36f + n * 0.16f, 0.17f + n * 0.09f);
                Color hay = new Color(0.42f, 0.44f, 0.22f);
                Color c = Color.Lerp(green, hay, dry * 0.55f);
                c *= 0.92f + fine * 0.16f;
                c.a = 1f;
                px[y * size + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    /// 砂石：浅褐颗粒，靠赛道一侧更细
    public static Texture2D Gravel(int size = 256)
    {
        var tex = New(size, "Gravel");
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = y / (float)size;
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size;
                float n = Fbm(u, v, 3, 24f);
                float g = Rnd();
                float val = 0.50f + n * 0.18f + g * 0.16f;
                px[y * size + x] = new Color(val * 1.02f, val * 0.94f, val * 0.80f, 1f);
            }
        }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    /// 混凝土墙：浅灰 + 竖向伸缩缝 + 污渍
    public static Texture2D Concrete(int size = 256)
    {
        var tex = New(size, "Concrete");
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = y / (float)size;
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size;
                float n = Fbm(u, v, 4, 8f);
                float stain = Fbm(u, v, 2, 3.5f);
                float val = 0.66f + n * 0.10f - Mathf.Clamp01(stain - 0.5f) * 0.18f;

                // 每 1/4 一条竖缝
                float seam = Mathf.Repeat(u * 4f, 1f);
                if (seam < 0.012f) val *= 0.55f;

                px[y * size + x] = new Color(val, val * 0.99f, val * 0.96f, 1f);
            }
        }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    // ---------------------------------------------------------------- 环境

    /// 观众人群：远看是彩色点阵，带纵向排布（模拟一排排座位）
    public static Texture2D Crowd(int size = 256)
    {
        var tex = New(size, "Crowd");
        var px = new Color[size * size];
        Color[] shirts =
        {
            new Color(0.85f,0.16f,0.16f), new Color(0.95f,0.78f,0.18f),
            new Color(0.14f,0.42f,0.78f), new Color(0.92f,0.92f,0.92f),
            new Color(0.18f,0.62f,0.32f), new Color(0.20f,0.20f,0.24f),
            new Color(0.86f,0.42f,0.12f), new Color(0.62f,0.20f,0.66f)
        };
        int rows = 16, cols = 32;
        for (int y = 0; y < size; y++)
        {
            int row = y * rows / size;
            for (int x = 0; x < size; x++)
            {
                int col = x * cols / size;
                float localX = (x * cols % size) / (float)size;
                float localY = (y * rows % size) / (float)size;
                // 每个座位一个人头 + 肩膀
                bool head = localY > 0.55f && localY < 0.92f && Mathf.Abs(localX - 0.5f) < 0.26f;
                bool body = localY <= 0.55f && Mathf.Abs(localX - 0.5f) < 0.36f;
                if (head || body)
                {
                    int idx = (row * 31 + col * 17) % shirts.Length;
                    Color c = head ? new Color(0.78f, 0.62f, 0.50f) : shirts[idx];
                    c *= 0.85f + 0.3f * Mathf.PerlinNoise(x * 0.7f, y * 0.7f);
                    c.a = 1f;
                    px[y * size + x] = c;
                }
                else
                {
                    float v = 0.16f + 0.06f * Mathf.PerlinNoise(x * 0.2f, y * 0.2f);
                    px[y * size + x] = new Color(v, v * 1.02f, v * 1.1f, 1f);
                }
            }
        }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    /// 广告牌图集：横条色块 + 竖条 + 大字母块（不依赖字体）
    public static Texture2D Billboard(int size = 256)
    {
        var tex = New(size, "Billboard");
        var px = new Color[size * size];
        Color[] palette =
        {
            new Color(0.90f,0.10f,0.08f), new Color(0.98f,0.76f,0.10f),
            new Color(0.08f,0.52f,0.86f), new Color(0.12f,0.66f,0.34f),
            new Color(0.95f,0.95f,0.95f), new Color(0.08f,0.08f,0.10f)
        };
        int band = size / 6;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Color c;
                int b = y / band;
                if (b == 0 || b == 4)
                {
                    // 上下留白边框
                    c = new Color(0.94f, 0.94f, 0.94f);
                }
                else
                {
                    c = palette[(b + x / (size / 2)) % palette.Length];
                    // 叠一些字母块，看起来像 logo
                    float fx = Mathf.Repeat(x / (float)size * 6f, 1f);
                    float fy = Mathf.Repeat(y / (float)size * 12f, 1f);
                    if (fx > 0.30f && fx < 0.62f && fy > 0.28f && fy < 0.72f)
                        c = Color.Lerp(c, Color.white, 0.75f);
                }
                c.a = 1f;
                px[y * size + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    /// 云层（给天空盒的云的替代：用作远景大平面）
    public static Texture2D Clouds(int size = 512)
    {
        var tex = New(size, "Clouds");
        tex.wrapMode = TextureWrapMode.Repeat;
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = y / (float)size;
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size;
                float n = Fbm(u, v, 5, 4f);
                float a = Mathf.Clamp01((n - 0.52f) * 3.2f);
                px[y * size + x] = new Color(1f, 1f, 1f, a * 0.85f);
            }
        }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    /// 轮胎墙贴图：黑底 + 一圈圈轮胎
    public static Texture2D TyreWall(int size = 256)
    {
        var tex = New(size, "TyreWall");
        var px = new Color[size * size];
        int cell = size / 4;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int cx = x % cell, cy = y % cell;
                float dx = (cx - cell * 0.5f) / (cell * 0.5f);
                float dy = (cy - cell * 0.5f) / (cell * 0.5f);
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float v = 0.10f + 0.05f * Mathf.PerlinNoise(x * 0.3f, y * 0.3f);
                if (r < 0.42f) v = 0.16f;                 // 轮胎内圈
                else if (r < 0.46f) v = 0.30f;            // 胎侧高光
                else if (r < 0.95f) v = 0.20f + 0.06f * Mathf.PerlinNoise(cx * 0.5f, cy * 0.5f);
                px[y * size + x] = new Color(v, v, v * 1.02f, 1f);
            }
        }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }
}
