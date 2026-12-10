using System.Collections.Generic;
using UnityEngine;

/// <summary>程序化生成赛道视觉：路面、白线、红白路肩、砂石带、草地、三类护栏、广告牌、发车格、看台与树。</summary>
public static class TrackBuilder
{
    public static Material RoadMat;
    public static Material KerbMat;
    public static Material GrassMat;
    public static Material GravelMat;
    public static Material DryLineMat;      // 干车线叠加层（湿天才可见）

    static readonly Color RoadBase = new Color(0.98f, 0.98f, 1.00f);
    static readonly Color GrassBase = new Color(0.24f, 0.40f, 0.24f);
    static readonly Color GravelBase = new Color(0.55f, 0.48f, 0.38f);
    static readonly Color DryLineColor = new Color(0.52f, 0.53f, 0.56f);   // 干车线：比镜面湿面更亮更哑（水被刮开）

    /// <summary>
    /// 湿滑路面：颜色 / roughness / metallic 都用同一个 wetness 插值。
    /// 同时让干车线叠加层随湿度淡入（干车线本身由 WetnessSystem 给出局部湿度）。
    /// </summary>
    public static void SetWet(float wet)
    {
        wet = Mathf.Clamp01(wet);
        if (RoadMat != null)
        {
            // 黑灰沥青：干天就是深灰，湿天再压暗一点（水把沥青浸黑）
            MaterialFactory.SetColor(RoadMat, Color.Lerp(new Color(1.55f, 1.55f, 1.58f), new Color(0.22f, 0.23f, 0.26f), Mathf.Pow(Mathf.Clamp01(wet), 0.8f)));
            float sm = Mathf.Lerp(0.06f, 0.92f, wet);        // 湿路面镜面反射
            if (RoadMat.HasProperty("_Smoothness")) RoadMat.SetFloat("_Smoothness", sm);
            if (RoadMat.HasProperty("_Glossiness")) RoadMat.SetFloat("_Glossiness", sm);
            if (RoadMat.HasProperty("_Metallic")) RoadMat.SetFloat("_Metallic", Mathf.Lerp(0.02f, 0.16f, wet));
            // 积水反光：只在水洼遮罩里亮（不规则反光），越湿越亮
            if (RoadMat.HasProperty("_EmissionColor"))
            {
                float e = Mathf.SmoothStep(0f, 1f, wet) * 0.35f;
                RoadMat.SetColor("_EmissionColor", new Color(0.50f, 0.56f, 0.64f) * e);
            }
            if (RoadMat.HasProperty("_SpecularHighlights")) RoadMat.SetFloat("_SpecularHighlights", wet > 0.05f ? 1f : 0f);
        }
        if (GrassMat != null)
            MaterialFactory.SetColor(GrassMat, Color.Lerp(GrassBase, new Color(0.12f, 0.18f, 0.12f), wet));
        if (GravelMat != null)
            MaterialFactory.SetColor(GravelMat, Color.Lerp(GravelBase, new Color(0.30f, 0.26f, 0.22f), wet));

        if (DryLineMat != null)
        {
            // 干车线：半透明浅色带，只在湿滑时浮出来，越湿越明显（视觉上就是"水被轮胎刮开的一条缝"）
            Color c = DryLineColor;
            c.a = 0.50f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((wet - 0.05f) / 0.55f));
            MaterialFactory.SetColor(DryLineMat, c);
            float dsm = Mathf.Lerp(0.04f, 0.22f, wet);       // 比湿路面粗糙：就是干的
            if (DryLineMat.HasProperty("_Smoothness")) DryLineMat.SetFloat("_Smoothness", dsm);
            if (DryLineMat.HasProperty("_Glossiness")) DryLineMat.SetFloat("_Glossiness", dsm);
        }
    }

    public static void Build(TrackSpline track, Transform parent)
    {
        var root = new GameObject("TrackVisual").transform;
        root.SetParent(parent, false);

        TrackDresser.BuildMaterials();
        Material roadMat = TrackDresser.RoadMat;
        Material grassMat = TrackDresser.GrassMat;
        Material gravelMat = TrackDresser.GravelMat;
        Material whiteMat = MaterialFactory.Create(new Color(0.95f, 0.95f, 0.95f), 0.12f);
        if (whiteMat.HasProperty("_Cull")) whiteMat.SetFloat("_Cull", 0f);
        Material kerbMat = TrackDresser.KerbAMat;
        Material checkerMat = MaterialFactory.CreateChecker(new Color(0.95f, 0.95f, 0.95f), new Color(0.08f, 0.08f, 0.09f), 8);

        RoadMat = roadMat;
        KerbMat = kerbMat;
        GrassMat = grassMat;
        GravelMat = gravelMat;

        // ---- 草地 / 砂石 / 路面 / 白线 / 路肩（顺序决定叠放层级）
        float limit = track.BarrierLimit;
        AddStrip(root, "GrassLeft", MakeStrip(track, -limit - 14f, -limit, 0.004f, 1f / 6f), grassMat);
        AddStrip(root, "GrassRight", MakeStrip(track, limit, limit + 14f, 0.004f, 1f / 6f), grassMat);
        AddStrip(root, "GravelLeft", MakeStrip(track, -limit, -track.KerbHalfWidth, 0.012f, 1f / 4f), gravelMat);
        AddStrip(root, "GravelRight", MakeStrip(track, track.KerbHalfWidth, limit, 0.012f, 1f / 4f), gravelMat);

        AddStrip(root, "Road", MakeStrip(track, -track.roadHalfWidth, track.roadHalfWidth, 0.02f, 1f / 6f), roadMat);

        // ---- 干车线：贴在路面上的一条半透明带（湿天才会浮出来，宽 2.6m 车线 + 1.2m 过渡）
        DryLineMat = MaterialFactory.CreateOverlay(MakeDryLineTexture(), DryLineColor, 0.04f);
        AddStrip(root, "DryLine", MakeStrip(track, -1.8f, 1.8f, 0.0235f, 1f / 8f), DryLineMat);

        AddStrip(root, "LineLeft", MakeStrip(track, -track.roadHalfWidth + 0.02f, -track.roadHalfWidth + 0.26f, 0.026f, 2f), whiteMat);
        AddStrip(root, "LineRight", MakeStrip(track, track.roadHalfWidth - 0.26f, track.roadHalfWidth - 0.02f, 0.026f, 2f), whiteMat);


        // ---- 起跑线与发车格
        Vector3 startPoint = track.PointAt(0f);
        Vector3 startTangent = track.TangentAt(0f);
        var startLine = GameObject.CreatePrimitive(PrimitiveType.Cube);
        startLine.name = "StartLine";
        startLine.transform.SetParent(root, false);
        startLine.transform.position = startPoint + Vector3.up * 0.04f;
        startLine.transform.rotation = Quaternion.LookRotation(startTangent, Vector3.up);
        startLine.transform.localScale = new Vector3(track.roadHalfWidth * 2f, 0.02f, 1.4f);
        startLine.GetComponent<Renderer>().sharedMaterial = checkerMat;
        Object.Destroy(startLine.GetComponent<Collider>());

        float[] lanes = { -2.6f, 2.6f, -5.2f, 5.2f };
        for (int i = 0; i < lanes.Length; i++)
        {
            float p = Mathf.Repeat(-0.006f * (i + 1), 1f);
            Vector3 gp = track.PointAt(p);
            Vector3 gt = track.TangentAt(p);
            var slot = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slot.name = "GridSlot" + i;
            slot.transform.SetParent(root, false);
            slot.transform.position = gp + track.RightAt(p) * lanes[i] + Vector3.up * 0.03f;
            slot.transform.rotation = Quaternion.LookRotation(gt, Vector3.up);
            slot.transform.localScale = new Vector3(2.2f, 0.02f, 0.14f);
            slot.GetComponent<Renderer>().sharedMaterial = whiteMat;
            Object.Destroy(slot.GetComponent<Collider>());

            var slot2 = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slot2.name = "GridSlotV" + i;
            slot2.transform.SetParent(root, false);
            slot2.transform.position = gp + track.RightAt(p) * (lanes[i] - 1.3f) + Vector3.up * 0.03f;
            slot2.transform.rotation = Quaternion.LookRotation(gt, Vector3.up);
            slot2.transform.localScale = new Vector3(0.14f, 0.02f, 2.6f);
            slot2.GetComponent<Renderer>().sharedMaterial = whiteMat;
            Object.Destroy(slot2.GetComponent<Collider>());
        }

        // ---- 大地基面：把护栏外的「蓝洞」填成草地/土壤，远景不再露天空
        var ground = GameObject.CreatePrimitive(PrimitiveType.Quad);
        ground.name = "Ground";
        ground.transform.SetParent(root, false);
        Vector3 gc = track.PointAt(0.5f);
        ground.transform.position = new Vector3(gc.x, -0.03f, gc.z);
        ground.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        ground.transform.localScale = new Vector3(12000f, 12000f, 1f);
        Material earthMat = MaterialFactory.Create(new Color(0.20f, 0.27f, 0.14f), 0.02f);
        if (earthMat.HasProperty("_Cull")) earthMat.SetFloat("_Cull", 0f);
        ground.GetComponent<Renderer>().sharedMaterial = earthMat;
        Object.Destroy(ground.GetComponent<Collider>());

        // ---- 维修通道（P 房）：按配置 pitLaneLayout.offset 在赛道外侧铺通道 + 工位标线
        if (track.config != null)
        {
            float off = track.config.pitLaneLayout.offset;
            float entry = track.config.pitEntryNode.progress;
            float exit = track.config.pitExitNode.progress;
            AddStrip(root, "PitLaneA", MakeStripRange(track, entry, 1f, off, off + 7.5f, 0.016f, 1f / 6f), roadMat);
            AddStrip(root, "PitLaneB", MakeStripRange(track, 0f, exit, off, off + 7.5f, 0.016f, 1f / 6f), roadMat);
            // 工位标线（白短线，等间距）
            int stations = Mathf.Max(1, track.config.pitLaneLayout.stations);
            for (int i = 0; i < stations; i++)
            {
                float p = Mathf.Repeat(entry + 0.004f + (exit + 1f - entry) * (i + 0.5f) / stations, 1f);
                Vector3 bp = track.PointAt(p) + track.RightAt(p) * (off + 3.7f);
                Vector3 bt = track.TangentAt(p);
                var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.name = "PitBox" + i;
                bar.transform.SetParent(root, false);
                bar.transform.position = bp + Vector3.up * 0.03f;
                bar.transform.rotation = Quaternion.LookRotation(bt, Vector3.up);
                bar.transform.localScale = new Vector3(6.6f, 0.02f, 0.12f);
                bar.GetComponent<Renderer>().sharedMaterial = whiteMat;
                Object.Destroy(bar.GetComponent<Collider>());
            }
        }

        // ---- 路肩三型 / 护栏三型 / 看台 / 广告牌 / 远景：交给 TrackDresser
        TrackDresser.Build(root, track);
    }

    static Vector3 TangentAt(TrackSpline track, int i)    {
        int m = track.Count;
        Vector3 t = track.points[(i + 1) % m] - track.points[(i - 1 + m) % m];
        t.y = 0f;
        return t.sqrMagnitude > 1e-6f ? t.normalized : Vector3.forward;
    }

    static void AddStrip(Transform parent, string name, Mesh mesh, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
    }

    /// <summary>只生成环上一段进度区间 [p0,p1] 的带状网格（用于维修通道）。</summary>
    static Mesh MakeStripRange(TrackSpline track, float p0, float p1, float latA, float latB, float y, float uvPerMeter)
    {
        int m = track.Count;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        float accum = 0f;
        int prev = -1;
        int first = -1;
        for (int i = 0; i <= m; i++)
        {
            int idx = i % m;
            float pr = track.distances[idx] / Mathf.Max(1f, track.totalLength);
            bool inside = p0 <= p1 ? (pr >= p0 && pr <= p1) : (pr >= p0 || pr <= p1);
            if (!inside) continue;
            Vector3 p = track.points[idx];
            p.y = y;
            Vector3 r = track.rights[idx];
            verts.Add(p + r * latA);
            verts.Add(p + r * latB);
            if (prev >= 0)
            {
                accum += Vector3.Distance(track.points[idx], track.points[prev]);
            }
            uvs.Add(new Vector2(0f, accum * uvPerMeter));
            uvs.Add(new Vector2(1f, accum * uvPerMeter));
            int cur = verts.Count - 2;
            if (prev >= 0 && first >= 0)
            {
                int a0 = cur - 2, a1 = cur - 1;
                tris.Add(a0); tris.Add(a1); tris.Add(cur);
                tris.Add(a1); tris.Add(cur + 1); tris.Add(cur);
            }
            if (first < 0) first = cur;
            prev = idx;
        }
        var mesh = new Mesh { name = "PitStrip" };
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        var normals = new Vector3[verts.Count];
        for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
        mesh.normals = normals;
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>干车线的横向 alpha 剖面：中间 2.6m 实心，向 3.8m 处平滑淡出（沿长度方向恒定）。</summary>
    static Texture2D MakeDryLineTexture()
    {
        const int w = 128, h = 4;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        for (int x = 0; x < w; x++)
        {
            float u = (x + 0.5f) / w;
            float d = Mathf.Abs(u - 0.5f) * 2f;          // 0 中心 → 1 边缘
            float a = 1f - Mathf.SmoothStep(0.55f, 1f, d);
            for (int y = 0; y < h; y++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();
        return tex;
    }

    /// <summary>沿赛道生成一条带状网格（横向从 latA 到 latB）。</summary>
    static Mesh MakeStrip(TrackSpline track, float latA, float latB, float y, float uvPerMeter)
    {
        int m = track.Count;
        var verts = new List<Vector3>(m * 2);
        var uvs = new List<Vector2>(m * 2);
        var tris = new List<int>(m * 6);

        float accum = 0f;
        for (int i = 0; i < m; i++)
        {
            Vector3 p = track.points[i];
            p.y = y;
            Vector3 r = track.rights[i];
            verts.Add(p + r * latA);
            verts.Add(p + r * latB);
            uvs.Add(new Vector2(0f, accum * uvPerMeter));
            uvs.Add(new Vector2(1f, accum * uvPerMeter));
            if (i + 1 < m) accum += Vector3.Distance(track.points[i], track.points[i + 1]);
        }

        for (int i = 0; i < m; i++)
        {
            int i0 = i * 2, i1 = i * 2 + 1;
            int j0 = ((i + 1) % m) * 2, j1 = ((i + 1) % m) * 2 + 1;
            tris.Add(i0); tris.Add(i1); tris.Add(j0);
            tris.Add(i1); tris.Add(j1); tris.Add(j0);
        }

        var mesh = new Mesh { name = "TrackStrip" };
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);

        var normals = new Vector3[verts.Count];
        for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
        mesh.normals = normals;
        mesh.RecalculateBounds();
        return mesh;
    }
}

/// <summary>材质工厂：URP Lit 优先，内置管线回退，不依赖任何预制体 / 贴图资源。</summary>
public static class MaterialFactory
{
    public static Shader LitShader
    {
        get
        {
            // 按当前管线选着色器：URP 下必须用 URP Lit，否则整片洋红
            // 关键：打包后 Shader.Find("Universal Render Pipeline/Lit") 可能返回 null，
            // 所以先从 Resources 里的占位材质拿 shader 引用（保证 shader 进包）
            bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            Shader sh = null;
            if (srp) sh = RefShader("URPRefs/URPRef_Lit", "Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Legacy Shaders/Diffuse");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
            return sh;
        }
    }

    static readonly System.Collections.Generic.Dictionary<string, Shader> _refCache = new System.Collections.Generic.Dictionary<string, Shader>();

    /// <summary>从 Resources 占位材质取 shader（打包后最可靠），拿不到再 Shader.Find。</summary>
    public static Shader RefShader(string resPath, string shaderName)
    {
        Shader sh;
        if (_refCache.TryGetValue(resPath, out sh) && sh != null) return sh;
        var m = Resources.Load<Material>(resPath);
        if (m != null && m.shader != null) sh = m.shader;
        else sh = Shader.Find(shaderName);
        _refCache[resPath] = sh;
        return sh;
    }

    public static Material Create(Color color, float smoothness = 0.2f)
    {
        var m = new Material(LitShader);
        SetColor(m, color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.1f);
        return m;
    }

    /// <summary>透明叠加材质（URP Lit 的 Transparent 模式）：用于干车线、水花这类贴面效果。</summary>
    public static Material CreateOverlay(Texture tex, Color color, float smoothness = 0.1f)
    {
        var m = new Material(LitShader);
        AssignTexture(m, tex);
        SetColor(m, color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.2f);

        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);      // URP: 1 = Transparent
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);          // Alpha
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHATEST_ON");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return m;
    }

    public static Material CreateStriped(Color a, Color b, int bands = 2)    {
        Texture2D tex = MakeStripeTexture(a, b, bands);
        var m = Create(Color.white);
        AssignTexture(m, tex);
        return m;
    }

    public static Material CreateChecker(Color a, Color b, int cells = 8)
    {
        Texture2D tex = MakeCheckerTexture(a, b, cells);
        var m = Create(Color.white);
        AssignTexture(m, tex);
        return m;
    }

    /// <summary>Linear 色彩空间下把按 Gamma 时代调好的颜色转成线性，否则整车/赛道整体发白。</summary>
    public static Color Srgb(Color c)
    {
        if (QualitySettings.activeColorSpace != ColorSpace.Linear) return c;
        var l = c.linear;
        l.a = c.a;
        return l;
    }

    public static void SetColor(Material m, Color c)
    {
        if (m == null) return;
        c = Srgb(c);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }

    public static void AssignTexture(Material m, Texture tex)
    {
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
    }

    static Texture2D MakeStripeTexture(Color a, Color b, int bands)
    {
        int h = 64;
        var tex = new Texture2D(4, h, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Point
        };
        for (int y = 0; y < h; y++)
        {
            Color c = ((y * bands / h) % 2 == 0) ? a : b;
            for (int x = 0; x < 4; x++) tex.SetPixel(x, y, c);
        }
        tex.Apply();
        return tex;
    }

    static Texture2D MakeCheckerTexture(Color a, Color b, int cells)
    {
        int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Point
        };
        int cell = Mathf.Max(1, size / cells);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool dark = ((x / cell) + (y / cell)) % 2 == 0;
                tex.SetPixel(x, y, dark ? a : b);
            }
        }
        tex.Apply();
        return tex;
    }
}
