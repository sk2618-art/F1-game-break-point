using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 赛道视觉精修：路肩三型（平/低锯齿/高锯齿+香肠）、护栏三型（TecPro/混凝土/轮胎墙）、
/// 主看台 + 人群 + 顶棚、广告牌图集、远景山体。同类构件全部合并 mesh，控制 draw call。
/// </summary>
public static class TrackDresser
{
    // ------------------------------------------------------------ 材质
    public static Material RoadMat, KerbAMat, KerbBMat, KerbCMat, SausageMat;
    public static Material GravelMat, GrassMat, ConcreteMat, TecProMat, TyreMat, FenceMat;
    public static Material CrowdMat, StandMat, RoofMat, BoardMat, MountainMat;

    static readonly Color RoadBase = new Color(0.20f, 0.21f, 0.22f);

    public static void BuildMaterials()
    {
        // 参照真实现场：新沥青中灰偏冷、砂石暖米、草地饱和绿
        // 沥青用 Unlit + 自带贴图：颜色全由贴图决定，不再被环境光/镜面洗白
        RoadMat = Mat(TexGen.Asphalt(512), Color.white, 0.05f);   // 改用 Lit：wetness 才能真的驱动 roughness/metallic
        RoadMat.name = "RoadAsphalt";
        // 积水反光：水洼遮罩当 emission 贴图，湿天由 TrackBuilder.SetWet 抬 _EmissionColor（干天为黑，不发光）
        var puddle = TexGen.PuddleMask(256);
        RoadMat.SetTexture("_EmissionMap", puddle);
        RoadMat.SetTextureScale("_EmissionMap", new Vector2(1f, 1f));
        // 同一张遮罩当 metallic/gloss 图：alpha=水洼光滑度 → 只有水洼处镜面反射天空，其余粗糙发黑
        RoadMat.SetTexture("_MetallicGlossMap", puddle);
        RoadMat.SetTextureScale("_MetallicGlossMap", new Vector2(1f, 1f));
        RoadMat.EnableKeyword("_METALLICGLOSSMAP");
        RoadMat.EnableKeyword("_EMISSION");
        if (RoadMat.HasProperty("_EmissionColor")) RoadMat.SetColor("_EmissionColor", Color.black);
        GravelMat = Mat(TexGen.Gravel(256), new Color(0.70f, 0.63f, 0.49f), 0.03f);
        GrassMat = Mat(TexGen.Grass(256), new Color(0.30f, 0.52f, 0.24f), 0.02f);

        // 三种路肩：红白条 / 蓝白条 / 黄白条，靠贴图区分
        KerbAMat = StripMat(new Color(0.86f, 0.12f, 0.12f), Color.white, 85f, 0.28f);
        KerbBMat = StripMat(new Color(0.10f, 0.30f, 0.72f), Color.white, 110f, 0.28f);
        KerbCMat = StripMat(new Color(0.95f, 0.78f, 0.10f), new Color(0.10f, 0.10f, 0.12f), 140f, 0.26f);
        SausageMat = MatSolid(new Color(0.92f, 0.72f, 0.05f), 0.35f);

        ConcreteMat = Mat(TexGen.Concrete(256), Color.white, 0.18f);
        TecProMat = MatSolid(new Color(0.09f, 0.32f, 0.62f), 0.34f);
        TyreMat = Mat(TexGen.TyreWall(256), Color.white, 0.10f);
        FenceMat = MatSolid(new Color(0.62f, 0.65f, 0.70f), 0.55f);

        CrowdMat = MatUnlit(TexGen.Crowd(256));
        StandMat = MatSolid(new Color(0.42f, 0.44f, 0.48f), 0.22f);
        RoofMat = MatSolid(new Color(0.86f, 0.87f, 0.90f), 0.45f);
        BoardMat = MatUnlit(TexGen.Billboard(256));
        MountainMat = MatSolid(new Color(0.36f, 0.42f, 0.40f), 0.02f);
    }

    /// 路肩条纹：沿赛道方向交替色带（贴图纵向切条，UV 的 v 沿赛道）
    static Material StripMat(Color a, Color b, float bandsPerUnit, float smoothness)
    {
        int h = 256;
        var tex = new Texture2D(4, h, TextureFormat.RGBA32, true)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 8,
            name = "KerbStripes"
        };
        var px = new Color[4 * h];
        int band = Mathf.Max(2, Mathf.RoundToInt(h / (bandsPerUnit * 0.2f)));
        for (int y = 0; y < h; y++)
        {
            Color c = ((y / band) % 2 == 0) ? a : b;
            for (int x = 0; x < 4; x++) px[y * 4 + x] = c;
        }
        tex.SetPixels(px);
        tex.Apply(true);
        return Mat(tex, Color.white, smoothness);
    }

    static Material Mat(Texture2D tex, Color tint, float smoothness)
    {
        var sh = MaterialFactory.LitShader;
        var m = new Material(sh);
        m.SetTexture("_BaseMap", tex);
        m.SetTexture("_MainTex", tex);
        m.SetColor("_BaseColor", tint);
        m.SetColor("_Color", tint);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.0f);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        m.mainTextureScale = new Vector2(1f, 1f);
        return m;
    }

    static Material MatSolid(Color c, float smoothness)
    {
        var m = MaterialFactory.Create(c, smoothness);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        return m;
    }

    static Material MatUnlit(Texture2D tex)
    {
        var sh = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null
            ? MaterialFactory.RefShader("URPRefs/URPRef_Unlit", "Universal Render Pipeline/Unlit")
            : Shader.Find("Unlit/Texture");
        if (sh == null) sh = Shader.Find("Unlit/Texture");
        if (sh == null) sh = Shader.Find("Standard");
        if (sh == null) sh = MaterialFactory.LitShader;
        var m = new Material(sh);
        m.SetTexture("_BaseMap", tex);
        m.SetTexture("_MainTex", tex);
        m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        return m;
    }

    // ------------------------------------------------------------ 主入口

    public static void Build(Transform root, TrackSpline track)
    {
        BuildMaterials();

        BuildKerbs(root, track);
        BuildBarriers(root, track);
        // 看台已按需求移除（只保留自然地形与护栏）
        BuildBillboards(root, track);
        BuildDistance(root, track);
    }

    // ------------------------------------------------------------ 路肩三型

    /// 按弯道曲率分配路肩类型：直道平路肩、中速弯低锯齿、慢弯高锯齿、最急弯加香肠
    static void BuildKerbs(Transform root, TrackSpline track)
    {
        var flat = new MeshBuilder();     // 平路肩
        var low = new MeshBuilder();      // 低锯齿
        var high = new MeshBuilder();     // 高锯齿
        var sausage = new MeshBuilder();  // 香肠路肩

        float roadHalf = track.roadHalfWidth;
        float kerbHalf = track.KerbHalfWidth;
        int m = track.Count;
        int step = 2;

        for (int i = 0; i < m; i += step)
        {
            int i2 = (i + step) % m;
            Vector3 a = track.points[i], b = track.points[i2];
            Vector3 ra = track.rights[i], rb = track.rights[i2];
            float curv = Mathf.Abs(SignedCurvature(track, i));
            float radius = curv > 1e-5f ? 1f / curv : 9999f;

            int type = radius > 220f ? 0 : (radius > 90f ? 1 : (radius > 34f ? 2 : 3));

            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 a0 = a + ra * (roadHalf * side);
                Vector3 a1 = a + ra * (kerbHalf * side);
                Vector3 b0 = b + rb * (roadHalf * side);
                Vector3 b1 = b + rb * (kerbHalf * side);

                float h = type == 0 ? 0.030f : (type == 1 ? 0.045f : 0.062f);
                var mb = type == 0 ? flat : (type == 1 ? low : high);

                // 路面 → 路肩：一段斜坡 + 一段平面，锯齿体现在高度上
                Vector3 a0h = a0 + Vector3.up * h * 0.55f;
                Vector3 a1h = a1 + Vector3.up * h;
                Vector3 b0h = b0 + Vector3.up * h * 0.55f;
                Vector3 b1h = b1 + Vector3.up * h;

                mb.Quad(a0h, a1h, b1h, b0h, side > 0);

                // 侧壁，避免从低角度看穿
                Vector3 aEdge = a1 + Vector3.up * 0.02f;
                Vector3 bEdge = b1 + Vector3.up * 0.02f;
                mb.Quad(a1h, aEdge, bEdge, b1h, side < 0);

                if (type == 3)
                {
                    // 香肠路肩：最外侧一排半圆柱（用低多边形圆台近似）
                    float t = 0f;
                    float segLen = Vector3.Distance(a, b);
                    int count = Mathf.Max(1, Mathf.RoundToInt(segLen / 0.55f));
                    for (int k = 0; k < count; k++)
                    {
                        Vector3 pa = Vector3.Lerp(a1, b1, (k + 0.15f) / count);
                        Vector3 pb = Vector3.Lerp(a1, b1, (k + 0.85f) / count);
                        Sausage(sausage, pa, pb, side, 0.14f);
                        t += 1f;
                    }
                }
            }
        }

        // 全部红白路肩（真实 F1 统一配色）：只保留高度/锯齿差异，配色不再分蓝白/黄白
        Dump(root, "KerbFlat", flat, KerbAMat);
        Dump(root, "KerbLow", low, KerbAMat);
        Dump(root, "KerbHigh", high, KerbAMat);
        Dump(root, "KerbSausage", sausage, KerbAMat);
    }

    /// 香肠路肩：沿两点之间放一段多边形条（截面近似半圆）
    static void Sausage(MeshBuilder mb2, Vector3 a, Vector3 b, int side, float r)
    {
        Vector3 dir = (b - a);
        if (dir.sqrMagnitude < 1e-6f) return;
        Vector3 fwd = dir.normalized;
        Vector3 up = Vector3.up;
        Vector3 sideDir = Vector3.Cross(up, fwd).normalized * (side > 0 ? 1f : -1f);

        Vector3 baseA = a + up * 0.01f;
        Vector3 baseB = b + up * 0.01f;
        int segs = 6;
        Vector3 prevA = baseA + sideDir * r;
        Vector3 prevB = baseB + sideDir * r;
        for (int s = 1; s <= segs; s++)
        {
            float ang = Mathf.PI * s / segs;
            Vector3 off = up * Mathf.Sin(ang) * r - sideDir * Mathf.Cos(ang) * r;
            Vector3 curA = baseA + off;
            Vector3 curB = baseB + off;
            mb2.Quad(prevA, curA, curB, prevB, true);
            prevA = curA; prevB = curB;
        }
    }

    // ------------------------------------------------------------ 护栏三型

    static void BuildBarriers(Transform root, TrackSpline track)
    {
        var tecpro = new MeshBuilder();
        var concrete = new MeshBuilder();
        var tyre = new MeshBuilder();
        var posts = new MeshBuilder();

        float limit = track.BarrierLimit;
        int m = track.Count;
        int step = 3;

        for (int i = 0; i < m; i += step)
        {
            int i2 = (i + step) % m;
            Vector3 a = track.points[i], b = track.points[i2];
            Vector3 ra = track.rights[i], rb = track.rights[i2];
            float curv = Mathf.Abs(SignedCurvature(track, i));
            float radius = curv > 1e-5f ? 1f / curv : 9999f;

            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 a0 = a + ra * (limit * side);
                Vector3 b0 = b + rb * (limit * side);

                // 分段轮换：急弯轮胎墙、中弯混凝土、直道 TecPro
                int kind = radius > 150f ? 0 : (radius > 55f ? 1 : 2);
                var mb = kind == 0 ? tecpro : (kind == 1 ? concrete : tyre);
                float h = kind == 2 ? 0.95f : (kind == 1 ? 1.15f : 1.05f);
                float thick = kind == 2 ? 0.55f : 0.34f;

                Vector3 up = Vector3.up * h;
                Vector3 outer = ra * (thick * side) * 0.5f;
                Vector3 outerB = rb * (thick * side) * 0.5f;

                Vector3 p0 = a0 - outer + Vector3.up * h * 0.5f;
                Vector3 p1 = b0 - outerB + Vector3.up * h * 0.5f;
                AddBox(mb, p0, p1, thick * 0.5f, h, ra);

                // TecPro 顶部白条 / 混凝土顶部广告条
                if (kind == 0)
                {
                    Vector3 q0 = a0 - outer + Vector3.up * (h + 0.06f);
                    Vector3 q1 = b0 - outerB + Vector3.up * (h + 0.06f);
                    AddBox(tecpro, q0, q1, thick * 0.5f, 0.12f, ra);
                }
            }

            // 护网立柱
            if (i % 12 == 0)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 p = track.points[i] + track.rights[i] * ((limit + 0.75f) * side);
                    AddBox(posts, p + Vector3.up * 1.4f, p + Vector3.up * 1.4f, 0.07f, 2.8f, track.rights[i]);
                }
            }
        }

        Dump(root, "BarrierTecPro", tecpro, TecProMat);
        Dump(root, "BarrierConcrete", concrete, ConcreteMat);
        Dump(root, "BarrierTyre", tyre, TyreMat);
        Dump(root, "CatchFencePosts", posts, FenceMat);
    }

    // ------------------------------------------------------------ 看台

    static void BuildGrandstands(Transform root, TrackSpline track)
    {
        var steps = new MeshBuilder();
        var roofs = new MeshBuilder();
        var crowd = new MeshBuilder();

        float[] wanted = { 0.005f, 0.32f, 0.66f };
        int n = track.Count;

        for (int k = 0; k < wanted.Length; k++)
        {
            float p0 = NearestStraight(track, wanted[k], 300f);
            float length = k == 0 ? 72f : 44f;
            int tiers = 9;
            float tierDepth = 1.25f, tierHeight = 0.62f;
            float dist = track.BarrierLimit + (k == 0 ? 17f : 13f);

            // 沿赛道逐段贴合生成（每段约 6m），弯道也不会切进路面
            int i0 = Mathf.RoundToInt(p0 * n) % n;
            int segs = Mathf.Max(2, Mathf.RoundToInt(length / 6.3f));

            for (int sgi = 0; sgi < segs; sgi++)
            {
                int ia = (i0 + sgi * 2) % n;
                int ib = (i0 + (sgi + 1) * 2) % n;
                Vector3 A = track.points[ia], B = track.points[ib];
                Vector3 ra = track.rights[ia], rb = track.rights[ib];

                for (int side = -1; side <= 1; side += 2)
                {
                    for (int t = 0; t < tiers; t++)
                    {
                        float off = dist + t * tierDepth;
                        Vector3 a = A + ra * (off * side) + Vector3.up * (t * tierHeight + tierHeight * 0.5f);
                        Vector3 b = B + rb * (off * side) + Vector3.up * (t * tierHeight + tierHeight * 0.5f);
                        AddBox(steps, a, b, tierDepth * 0.46f, tierHeight, ra);
                    }

                    // 人群斜面
                    Vector3 fa = A + ra * (dist * side) + Vector3.up * 0.3f;
                    Vector3 fb = B + rb * (dist * side) + Vector3.up * 0.3f;
                    Vector3 ba = A + ra * ((dist + tiers * tierDepth) * side) + Vector3.up * (tiers * tierHeight - 0.15f);
                    Vector3 bb = B + rb * ((dist + tiers * tierDepth) * side) + Vector3.up * (tiers * tierHeight - 0.15f);
                    crowd.Quad(fa, fb, bb, ba, side > 0);

                    // 顶棚
                    Vector3 c0 = A + ra * ((dist + tiers * tierDepth * 0.5f) * side) + Vector3.up * (tiers * tierHeight + 2.4f);
                    Vector3 c1 = B + rb * ((dist + tiers * tierDepth * 0.5f) * side) + Vector3.up * (tiers * tierHeight + 2.4f);
                    AddBox(roofs, c0, c1, tiers * tierDepth * 0.55f, 0.18f, ra);
                }
            }
        }

        Dump(root, "GrandstandSteps", steps, StandMat);
        Dump(root, "GrandstandRoof", roofs, RoofMat);
        Dump(root, "GrandstandCrowd", crowd, CrowdMat);
    }

    // ------------------------------------------------------------ 广告牌

    static void BuildBillboards(Transform root, TrackSpline track)
    {
        var board = new MeshBuilder();
        var leg = new MeshBuilder();
        float limit = track.BarrierLimit;
        int m = track.Count;

        for (int i = 0; i < m; i += 16)
        {
            if (RadiusAt(track, i / (float)m) < 200f) continue;   // 弯道不立广告牌，避免横穿赛道
            Vector3 right = track.rights[i];
            Vector3 fwd = TangentAt(track, i);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 basePos = track.points[i] + right * ((limit + 3.2f) * side);
                Vector3 c = basePos + Vector3.up * 1.55f;
                // 面向赛道：贴图平面法线朝 -right*side
                Quaternion rot = Quaternion.LookRotation(-right * side, Vector3.up);
                board.QuadWorld(c - rot * Vector3.right * 3.2f - Vector3.up * 0.55f,
                                c + rot * Vector3.right * 3.2f - Vector3.up * 0.55f,
                                c + rot * Vector3.right * 3.2f + Vector3.up * 0.55f,
                                c - rot * Vector3.right * 3.2f + Vector3.up * 0.55f,
                                true);
                AddBox(leg, basePos + Vector3.up * 0.45f, basePos + Vector3.up * 0.45f, 0.08f, 0.9f, right);
            }
        }
        Dump(root, "Billboards", board, BoardMat);
        Dump(root, "BillboardLegs", leg, StandMat);
    }

    // ------------------------------------------------------------ 远景

    static void BuildDistance(Transform root, TrackSpline track)
    {
        var hills = new MeshBuilder();
        // 赛道包围盒中心
        Vector3 center = Vector3.zero;
        for (int i = 0; i < track.Count; i++) center += track.points[i];
        center /= track.Count;

        // 山体必须完全落在赛道包围盒之外，否则会在赛道里冒出"墙"
        float maxR = 0f;
        for (int i = 0; i < track.Count; i++) maxR = Mathf.Max(maxR, (track.points[i] - center).magnitude);
        float radius = maxR + 90f;
        for (int i = 0; i < 26; i++)
        {
            float ang = i * Mathf.PI * 2f / 26f;
            float r = radius + (i % 4) * 34f;
            Vector3 p = center + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
            float h = 16f + (i % 5) * 9f;
            float w = 46f + (i % 3) * 18f;
            // 用三棱柱近似山体
            AddCone(hills, p, w * 0.5f, h);
        }
        Dump(root, "FarHills", hills, MountainMat);
    }

    // ------------------------------------------------------------ 几何工具

    /// 该进度处的曲率半径（米），越大越直
    static float RadiusAt(TrackSpline track, float p)
    {
        int i = Mathf.RoundToInt(p * track.Count) % track.Count;
        float c = Mathf.Abs(SignedCurvature(track, i));
        return c > 1e-5f ? 1f / c : 9999f;
    }

    /// 从 p 往后找最近的直道点（避免看台/广告牌落在弯心、横穿赛道）
    static float NearestStraight(TrackSpline track, float p, float minRadius = 260f)
    {
        int n = track.Count;
        int start = Mathf.RoundToInt(p * n) % n;
        for (int k = 0; k < n; k++)
        {
            int idx = (start + k) % n;
            float c = Mathf.Abs(SignedCurvature(track, idx));
            if (c < 1e-5f || 1f / c > minRadius) return idx / (float)n;
        }
        return p;
    }

    static float SignedCurvature(TrackSpline track, int i)
    {
        int m = track.Count;
        Vector3 a = track.points[(i - 2 + m) % m];
        Vector3 b = track.points[i];
        Vector3 c = track.points[(i + 2) % m];
        Vector3 ab = b - a, bc = c - b;
        float len = (ab.magnitude + bc.magnitude) * 0.5f;
        if (len < 1e-4f) return 0f;
        float cross = Vector3.Cross(ab.normalized, bc.normalized).y;
        return cross / len;
    }

    static Vector3 TangentAt(TrackSpline track, int i)
    {
        int m = track.Count;
        Vector3 t = track.points[(i + 1) % m] - track.points[(i - 1 + m) % m];
        t.y = 0f;
        return t.sqrMagnitude > 1e-6f ? t.normalized : Vector3.forward;
    }

    /// 以 a→b 为轴线放一个盒子（用于护栏/看台/柱子）
    static void AddBox(MeshBuilder mb, Vector3 a, Vector3 b, float halfThick, float height, Vector3 right, float explicitLen = -1f)
    {
        Vector3 dir = b - a;
        float len = explicitLen > 0f ? explicitLen : dir.magnitude * 1.12f;
        Vector3 fwd = dir.sqrMagnitude > 1e-8f ? dir.normalized : Vector3.forward;
        right = Vector3.Cross(Vector3.up, fwd).normalized;
        Vector3 center = (a + b) * 0.5f;
        Vector3 hf = fwd * (len * 0.5f);
        Vector3 hr = right * halfThick;
        Vector3 hu = Vector3.up * (height * 0.5f);

        Vector3 p0 = center - hf - hr - hu;
        Vector3 p1 = center + hf - hr - hu;
        Vector3 p2 = center + hf + hr - hu;
        Vector3 p3 = center - hf + hr - hu;
        Vector3 p4 = p0 + hu * 2f, p5 = p1 + hu * 2f, p6 = p2 + hu * 2f, p7 = p3 + hu * 2f;

        mb.Quad(p4, p5, p6, p7, true);          // 顶
        mb.Quad(p0, p1, p2, p3, false);         // 底
        mb.Quad(p3, p2, p6, p7, true);          // 内侧
        mb.Quad(p0, p1, p5, p4, true);          // 外侧
        mb.Quad(p1, p2, p6, p5, true);          // 前
        mb.Quad(p0, p3, p7, p4, true);          // 后
    }

    static void AddCone(MeshBuilder mb, Vector3 basePos, float radius, float height)
    {
        int segs = 7;
        Vector3 apex = basePos + Vector3.up * height;
        for (int i = 0; i < segs; i++)
        {
            float a0 = i * Mathf.PI * 2f / segs;
            float a1 = (i + 1) * Mathf.PI * 2f / segs;
            Vector3 p0 = basePos + new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
            Vector3 p1 = basePos + new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
            mb.Tri(p0, p1, apex, true);
        }
    }

    static void Dump(Transform root, string name, MeshBuilder mb, Material mat)
    {
        if (mb == null || mb.VertexCount == 0 || mat == null) return;
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        var mf = go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        mf.sharedMesh = mb.ToMesh(name);
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        mr.receiveShadows = true;
    }
}

/// <summary>极简 mesh 合并器：只做顶点/法线/UV/三角形累积。</summary>
public class MeshBuilder
{
    readonly List<Vector3> _v = new List<Vector3>();
    readonly List<Vector3> _n = new List<Vector3>();
    readonly List<Vector2> _uv = new List<Vector2>();
    readonly List<int> _t = new List<int>();

    public int VertexCount => _v.Count;

    public void Tri(Vector3 a, Vector3 b, Vector3 c, bool flatUp)
    {
        Vector3 n = flatUp ? Vector3.up : Vector3.Cross(b - a, c - a).normalized;
        int i0 = _v.Count;
        _v.Add(a); _v.Add(b); _v.Add(c);
        _n.Add(n); _n.Add(n); _n.Add(n);
        _uv.Add(new Vector2(0f, 0f)); _uv.Add(new Vector2(1f, 0f)); _uv.Add(new Vector2(1f, 1f));
        _t.Add(i0); _t.Add(i0 + 1); _t.Add(i0 + 2);
    }

    /// 四边形（a→b→c→d 顺序绕行）
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool upFacing)
    {
        Vector3 n = Vector3.Cross(b - a, c - a);
        if (n.sqrMagnitude < 1e-10f) n = Vector3.Cross(c - a, d - a);
        if (n.sqrMagnitude < 1e-10f) n = Vector3.up;
        n.Normalize();
        if (upFacing && Vector3.Dot(n, Vector3.up) < 0f) { n = -n; }

        float len1 = Vector3.Distance(a, b);
        float len2 = Vector3.Distance(b, c);
        int i0 = _v.Count;
        _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
        _n.Add(n); _n.Add(n); _n.Add(n); _n.Add(n);
        _uv.Add(new Vector2(0f, 0f));
        _uv.Add(new Vector2(1f, 0f));
        _uv.Add(new Vector2(1f, 1f));
        _uv.Add(new Vector2(0f, 1f));
        _t.Add(i0); _t.Add(i0 + 1); _t.Add(i0 + 2);
        _t.Add(i0); _t.Add(i0 + 2); _t.Add(i0 + 3);
    }

    /// 世界坐标四边形（UV 按实际尺寸展开，便于贴图不拉伸）
    public void QuadWorld(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool upFacing)
    {
        Quad(a, b, c, d, upFacing);
    }

    public Mesh ToMesh(string name)
    {
        var mesh = new Mesh { name = name };
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(_v);
        mesh.SetNormals(_n);
        mesh.SetUVs(0, _uv);
        mesh.SetTriangles(_t, 0);
        mesh.RecalculateBounds();
        return mesh;
    }
}
