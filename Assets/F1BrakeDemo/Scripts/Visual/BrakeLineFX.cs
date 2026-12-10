using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 动态刹车线（全模式通用）：
/// 沿赛道中心线铺一条 0.52m 宽的贴面条带，颜色由「当前点到下一个刹车点的弧长距离」决定：
///   远（≥窗口）→ 绿，中段 → 黄，到刹车点 → 红。
/// 窗口长度随车速变长（越快越早变红），所以同一条线在快慢时颜色构成不同，是"动态"的。
/// 成本：全赛道 1 个 Mesh + 1 张 1024×1 渐变贴图，每 2 帧刷一次贴图，可忽略。
/// </summary>
public class BrakeLineFX : MonoBehaviour
{
    const int RES = 1024;
        const float Y = 0.055f;          // 略高于干车线（0.0235）

    TrackSpline _track;
    CarController _player;
    BrakeZoneSystem _zones;

    Texture2D _ramp;
    Color32[] _px;
    float[] _dist;

    static readonly Color32 CRed = new Color32(240, 35, 25, 255);
    static readonly Color32 CAmber = new Color32(255, 205, 30, 255);
    static readonly Color32 CGreen = new Color32(130, 250, 165, 255);   // 图1那种亮薄荷绿

    /// <summary>验收用：-blview 时固定一个虚拟车速，让整条赛道的绿/黄/红一次性显形。</summary>
    public static float DebugSpeed = -1f;

    public static BrakeLineFX Attach(Transform parent, TrackSpline track, CarController player, BrakeZoneSystem zones)
    {
        var go = new GameObject("BrakeLineFX");
        go.transform.SetParent(parent, false);
        var fx = go.AddComponent<BrakeLineFX>();
        fx.Init(track, player, zones);
        return fx;
    }

    public void Init(TrackSpline track, CarController player, BrakeZoneSystem zones)
    {
        _track = track;
        _player = player;
        _zones = zones;
        if (_track == null || _track.Count < 4) return;
        BuildRamp();
        BuildVmax();
        BuildMesh();
        Refresh();
    }

    // ------------------------------------------------------------------ 理想线

    Vector3[] _line;    // 理想线上每个采样点的世界坐标

    /// <summary>
    /// 最小曲率线：把所有采样点做拉普拉斯松弛（不断向左右邻居的中点靠拢），每步再夹回路面内，
    /// 收敛后自然形成「外—切apex—外」的走线。纯几何、无寻路，12 圈赛道级别一次算 300ms 以内。
    /// </summary>
    void ComputeRacingLine()
    {
        int n = _track.Count;
        float lim = Mathf.Max(1.2f, _track.roadHalfWidth - 2.1f);   // 留出车宽 + 虚线半宽，避免压到路肩
        var px = new float[n];
        var pz = new float[n];
        for (int i = 0; i < n; i++) { px[i] = _track.points[i].x; pz[i] = _track.points[i].z; }

        for (int it = 0; it < 320; it++)
        {
            for (int i = 0; i < n; i++)
            {
                int a = (i - 1 + n) % n, b = (i + 1) % n;
                px[i] = Mathf.Lerp(px[i], (px[a] + px[b]) * 0.5f, 0.5f);
                pz[i] = Mathf.Lerp(pz[i], (pz[a] + pz[b]) * 0.5f, 0.5f);

                Vector3 p = _track.points[i], r = _track.rights[i];
                float lat = (px[i] - p.x) * r.x + (pz[i] - p.z) * r.z;
                lat = Mathf.Clamp(lat, -lim, lim);
                px[i] = p.x + r.x * lat;
                pz[i] = p.z + r.z * lat;
            }
        }

        _line = new Vector3[n];
        for (int i = 0; i < n; i++) _line[i] = new Vector3(px[i], _track.points[i].y, pz[i]);
    }

    /// <summary>按弧长采样理想线（二分查 distances，线性插值）。</summary>
    void Sample(float s, out Vector3 pos, out Vector3 fwd)
    {
        int n = _line.Length;
        float L = _track.totalLength;
        s = Mathf.Repeat(s, L);
        int lo = 0, hi = n - 1;
        while (lo < hi - 1)
        {
            int mid = (lo + hi) >> 1;
            if (_track.distances[mid] <= s) lo = mid; else hi = mid;
        }
        int j = (lo + 1) % n;
        float seg = Mathf.Max(0.001f, _track.distances[j == 0 ? n - 1 : j] - _track.distances[lo]);
        float t = j == 0 ? (s - _track.distances[lo]) / Mathf.Max(0.001f, L - _track.distances[lo]) : (s - _track.distances[lo]) / seg;
        pos = Vector3.Lerp(_line[lo], _line[j], Mathf.Clamp01(t));
        Vector3 d = _line[j] - _line[lo];
        fwd = d.sqrMagnitude > 1e-5f ? d.normalized : Vector3.forward;
    }

    // ------------------------------------------------------------------ 网格（沿理想线的一串短节）

    void BuildMesh()
    {
        ComputeRacingLine();

        float L = _track.totalLength;
        const float DashLen = 1.45f;   // 单节"沿走向"的长度（图1那种宽扁小段）
        const float Pitch = 3.05f;     // 节距（段与段之间空 1.6m 左右）
        const float HalfW = 1.05f;     // 单节半宽 → 横向 2.1m

        int cnt = Mathf.CeilToInt(L / Pitch) + 1;
        var verts = new List<Vector3>(cnt * 4);
        var uvs = new List<Vector2>(cnt * 4);
        var tris = new List<int>(cnt * 6);

        for (float s = 0f; s < L; s += Pitch)
        {
            float sc = s + DashLen * 0.5f;
            Sample(sc, out Vector3 c, out Vector3 f);
            Vector3 r = Vector3.Cross(Vector3.up, f).normalized;
            Vector3 fw = f * (DashLen * 0.5f);
            Vector3 rt = r * HalfW;
            Vector3 up = Vector3.up * Y;
            int b = verts.Count;
            verts.Add(c - rt - fw + up);
            verts.Add(c + rt - fw + up);
            verts.Add(c + rt + fw + up);
            verts.Add(c - rt + fw + up);
            float v = Mathf.Repeat(sc, L) / L;
            // 渐变贴图是 1024×1：颜色沿 U 变化，所以 U 放"赛道弧长比例"，V 才是横向
            uvs.Add(new Vector2(v, 0f)); uvs.Add(new Vector2(v, 1f));
            uvs.Add(new Vector2(v, 1f)); uvs.Add(new Vector2(v, 0f));
            tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
            tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
        }

        var mesh = new Mesh { name = "BrakeLineDashes" };
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        var normals = new Vector3[verts.Count];
        for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
        mesh.normals = normals;
        mesh.RecalculateBounds();

        var mf = gameObject.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        var mr = gameObject.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        // 用无光照的 Sprites/Default：URP Lit 在阴雨天环境光下会把亮绿压成墨绿，
        // 这条线是"读信息"用的，必须保持贴图原色。alpha 混合 + ZWrite off 正好合适。
        var sh = Shader.Find("Sprites/Default");
        var mat = sh != null ? new Material(sh) : MaterialFactory.CreateOverlay(_ramp, Color.white, 0.15f);
        mat.name = "BrakeLineMat";
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", _ramp);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        mat.renderQueue = 3010;      // 压在干车线（3000）之上
        mr.sharedMaterial = mat;
    }

    // ------------------------------------------------------------------ 渐变贴图

    void BuildRamp()
    {
        _ramp = new Texture2D(RES, 1, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            name = "BrakeLineRamp"
        };
        _px = new Color32[RES];
        _dist = new float[RES];
        float L = _track.totalLength;
        for (int i = 0; i < RES; i++) _dist[i] = i / (RES - 1f) * L;
        _ramp.SetPixels32(_px);
        // 不要生成 mip：1px 高的贴图在 V 方向导数极大，一开 mip 就会直接采到底层平均色（整条线变橙）
        _ramp.Apply(false, false);
    }

    /// <summary>每个 texel 处的推荐速度（m/s）。</summary>
    float[] _vmax;

    /// <summary>每个 texel 到"前方最近一个刹车起点"的弧长（m）。全赛道预计算一次。</summary>
    float[] _dsb;

    void BuildVmax()
    {
        _vmax = new float[RES];
        if (_track == null || _track.recSpeed == null || _track.recSpeed.Length < 4)
        {
            for (int i = 0; i < RES; i++) _vmax[i] = 999f;
            _dsb = new float[RES];
            return;
        }
        int m = _track.Count, idx = 0;
        for (int i = 0; i < RES; i++)
        {
            float d = _dist[i];
            while (idx < m - 1 && _track.distances[idx + 1] <= d) idx++;
            _vmax[i] = Mathf.Max(8f, _track.recSpeed[idx]);
        }
        BuildBrakeMap();
    }

    /// <summary>
    /// 从推荐速度曲线里找"刹车起点"：前方 30m 内推荐速度掉超过 5 m/s 的地方。
    /// 再给每个 texel 记下"到下一个刹车起点还有多远"，颜色只依赖这个距离。
    /// </summary>
    void BuildBrakeMap()
    {
        float step = _track.totalLength / (RES - 1f);
        int w = Mathf.Max(2, Mathf.RoundToInt(32f / step));   // ±32m 平滑窗

        // 1. 平滑推荐速度（原始曲线毛刺很多，直接求导会满屏都是"刹车点"）
        var sm = new float[RES];
        for (int i = 0; i < RES; i++)
        {
            float sum = 0f;
            int n = 0;
            for (int k = -w; k <= w; k++)
            {
                sum += _vmax[((i + k) % RES + RES) % RES];
                n++;
            }
            sm[i] = sum / n;
        }

        // 2. 未来 64m 内掉速 > 9 m/s 的地方算刹车起点，并取局部最陡
        var mark = new bool[RES];
        for (int i = 0; i < RES; i++)
        {
            float drop = sm[((i - w) % RES + RES) % RES] - sm[(i + w) % RES];
            if (drop < 9f) continue;
            bool local = true;
            for (int k = -w; k <= w; k++)
            {
                int j = ((i + k) % RES + RES) % RES;
                float dj = sm[((j - w) % RES + RES) % RES] - sm[(j + w) % RES];
                if (dj > drop + 0.01f) { local = false; break; }
            }
            if (local) mark[i] = true;
        }

        // 3. 80m 内只留一个
        int minGap = Mathf.Max(2, Mathf.RoundToInt(80f / step));
        int last = -99999;
        int cnt = 0;
        for (int i = 0; i < RES; i++)
        {
            if (!mark[i]) continue;
            if (i - last < minGap) { mark[i] = false; continue; }
            last = i;
            cnt++;
        }

        // 4. 每个 texel 记"到下一个刹车起点还有多远"
        _dsb = new float[RES];
        for (int i = 0; i < RES; i++) _dsb[i] = 9999f;
        float back = 1400f;
        for (int i = 0; i < RES; i++)
        {
            if (!mark[i]) continue;
            for (float d = 0f; d < back; d += step)
            {
                int t = Mathf.RoundToInt(i - d / step);
                t = ((t % RES) + RES) % RES;
                if (d < _dsb[t]) _dsb[t] = d;
            }
        }
        for (int i = 0; i < RES; i++) if (_dsb[i] > 9990f) _dsb[i] = 1400f;


    }

    void Refresh()
    {
        if (_track == null || _player == null || _ramp == null) return;
        if (_vmax == null) BuildVmax();

        float v = DebugSpeed > 0f ? DebugSpeed : Mathf.Max(0f, _player.Speed);
        // 越快，绿→红拉得越长：120 km/h ≈ 110m，330 km/h ≈ 320m
        float window = Mathf.Clamp(v * 3.2f, 110f, 320f);

        // 玩家在赛道上的弧长，以及"我离下一个刹车点还有多远"
        float L = _track.totalLength;
        float pd = _track.GetProgress(_player.transform.position, ref _progHint) * L;
        int pIdx = Mathf.Clamp(Mathf.RoundToInt(pd / L * (RES - 1f)), 0, RES - 1);
        float dPlayer = _dsb[pIdx];

        for (int i = 0; i < RES; i++)
        {
            // 该 texel 在玩家前方多远（环回）
            float ahead = Mathf.Repeat(_dist[i] - pd, L);
            // 越过刹车点之后（已经进弯/出弯）一律绿；进弯前按"离刹车点还有多远"做绿→黄→红
            float k = ahead > dPlayer ? 1f : Mathf.Clamp01((dPlayer - ahead) / window);

            Color32 c;
            if (k < 0.5f)
            {
                float f = k / 0.5f;
                c = new Color32((byte)(CRed.r + (CAmber.r - CRed.r) * f),
                                (byte)(CRed.g + (CAmber.g - CRed.g) * f),
                                (byte)(CRed.b + (CAmber.b - CRed.b) * f), 255);
            }
            else
            {
                float f = (k - 0.5f) / 0.5f;
                c = new Color32((byte)(CAmber.r + (CGreen.r - CAmber.r) * f),
                                (byte)(CAmber.g + (CGreen.g - CAmber.g) * f),
                                (byte)(CAmber.b + (CGreen.b - CAmber.b) * f), 255);
            }
            float a = Mathf.Lerp(1.00f, 0.90f, k);
            c.a = (byte)(Mathf.Clamp01(a) * 255f);
            _px[i] = c;
        }

        _ramp.SetPixels32(_px);
        // 不要生成 mip：1px 高的贴图在 V 方向导数极大，一开 mip 就会直接采到底层平均色（整条线变橙）
        _ramp.Apply(false, false);
    }

    int _progHint;

    void LateUpdate()
    {
        if (_ramp == null) return;
        if (Time.frameCount % 2 == 0) Refresh();
    }
}
