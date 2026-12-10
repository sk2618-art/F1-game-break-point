using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 赛道中心线数据：Catmull-Rom 闭环样条采样 + 进度 / 横向偏移 / 推荐速度查询。
/// 所有采样点位于 XZ 平面（y = 0），其它系统只依赖这里的数学结果，不依赖碰撞体。
/// </summary>
public class TrackSpline : MonoBehaviour
{
    [Header("控制点（闭环，XZ 平面）")]
    public List<Vector3> controlPoints = new List<Vector3>();

    [Header("采样与尺寸")]
    public int samplesPerSegment = 18;
    public float roadHalfWidth = 7f;    // 主路面半宽
    public float kerbWidth = 1.2f;      // 红白路肩宽度（真实 F1 约 1.0~1.2m）
    public float barrierExtra = 0.8f;   // 护栏相对路肩外沿的距离

    [HideInInspector] public Vector3[] points;
    [HideInInspector] public Vector3[] rights;      // 每个采样点的单位右向量
    [HideInInspector] public float[] distances;     // 每个采样点累计弧长
    [HideInInspector] public float[] recSpeed;      // 每个采样点的推荐速度 m/s
    [HideInInspector] public float totalLength = 1f;

    public int Count => points == null ? 0 : points.Length;
    public float KerbHalfWidth => roadHalfWidth + kerbWidth;
    public float BarrierLimit => roadHalfWidth + kerbWidth + barrierExtra;

    /// <summary>当前赛道配置（「赛道即数据」入口，程序化默认赛道为 null）。</summary>
    public TrackConfig config;

    /// <summary>用配置生成整条赛道：路点 → 样条，同时套用路面宽度 / 路肩 / 护栏距离 / 弯道参考速度。</summary>
    public void ApplyConfig(TrackConfig c)
    {
        config = c;
        controlPoints.Clear();
        for (int i = 0; i < c.waypoints.Count; i++) controlPoints.Add(c.waypoints[i].ToVector3());

        samplesPerSegment = Mathf.Clamp(Mathf.RoundToInt(1100f / Mathf.Max(1, c.waypoints.Count)), 6, 18);
        roadHalfWidth = c.RoadHalfWidth;
        kerbWidth = c.kerb.width;
        barrierExtra = c.runoff.width + c.barrier.extraDistance;   // 护栏落在缓冲区外侧

        Build();
        ApplyCornerSpeeds(c);
    }

    /// <summary>把配置里的弯道参考速度接入推荐速度（按均值比例缩放，保留曲率曲线形状）。</summary>
    void ApplyCornerSpeeds(TrackConfig c)
    {
        if (recSpeed == null || c.cornerSpeedSuggest == null || c.cornerSpeedSuggest.Count == 0) return;
        float sumCfg = 0f;
        for (int i = 0; i < c.cornerSpeedSuggest.Count; i++) sumCfg += c.cornerSpeedSuggest[i] / 3.6f;
        sumCfg /= c.cornerSpeedSuggest.Count;

        float sumCur = 0f;
        for (int i = 0; i < recSpeed.Length; i++) sumCur += recSpeed[i];
        sumCur /= recSpeed.Length;
        if (sumCur < 1f) return;

        float k = Mathf.Clamp(sumCfg / sumCur, 0.75f, 1.35f);
        for (int i = 0; i < recSpeed.Length; i++)
        {
            recSpeed[i] = Mathf.Min(recSpeed[i] * k, 92f);   // 上限 331 km/h
        }
        Debug.Log("[TrackSpline] 配置弯速接入，缩放系数 " + k.ToString("0.000"));
    }

    /// <summary>该进度的强制限速（km/h），0 表示无限制。</summary>
    public float SpeedLimitAt(float progress) => config != null ? config.SpeedLimitAt(progress) : 0f;

    // ------------------------------------------------------------------ 构建

    public void Build()
    {
        int n = controlPoints.Count;
        if (n < 4)
        {
            Debug.LogError("[TrackSpline] 至少需要 4 个控制点");
            return;
        }

        // 1. 采样
        var list = new List<Vector3>();
        for (int i = 0; i < n; i++)
        {
            Vector3 p0 = controlPoints[(i - 1 + n) % n];
            Vector3 p1 = controlPoints[i];
            Vector3 p2 = controlPoints[(i + 1) % n];
            Vector3 p3 = controlPoints[(i + 2) % n];
            for (int k = 0; k < samplesPerSegment; k++)
                list.Add(CatmullRom(p0, p1, p2, p3, (float)k / samplesPerSegment));
        }
        points = list.ToArray();

        int m = points.Length;
        rights = new Vector3[m];
        distances = new float[m];

        for (int i = 0; i < m; i++)
        {
            int prev = (i - 1 + m) % m;
            int next = (i + 1) % m;
            Vector3 tangent = points[next] - points[prev];
            tangent.y = 0f;
            if (tangent.sqrMagnitude < 1e-6f) tangent = Vector3.forward;
            rights[i] = Vector3.Cross(Vector3.up, tangent.normalized).normalized;

            if (i > 0) distances[i] = distances[i - 1] + Vector3.Distance(points[i - 1], points[i]);
        }
        totalLength = distances[m - 1] + Vector3.Distance(points[m - 1], points[0]);
        if (totalLength < 1f) totalLength = 1f;

        // 2. 推荐速度：曲率 -> 允许侧向加速度（每套赛道配置可覆盖，街道赛更低）
        recSpeed = new float[m];
        float aLat = config != null ? Mathf.Clamp(config.aLatAccel, 7f, 13f) : 11f;
        float vMax = config != null ? Mathf.Clamp(config.maxSpeedKph / 3.6f, 60f, 95f) : 62f;
        for (int i = 0; i < m; i++)
        {
            Vector3 t0 = points[i] - points[(i - 1 + m) % m]; t0.y = 0f;
            Vector3 t1 = points[(i + 1) % m] - points[i]; t1.y = 0f;
            float ds = Mathf.Max(0.3f, (t0.magnitude + t1.magnitude) * 0.5f);
            float angle = Vector3.Angle(t0, t1) * Mathf.Deg2Rad;
            float curvature = angle / ds;
            float v = curvature > 1e-4f ? Mathf.Sqrt(aLat / curvature) : 200f;
            recSpeed[i] = Mathf.Clamp(v, 15f, vMax);   // 最紧的弯约 14m 半径，下限 15 保证 AI 能咬住线
        }

        // 3. 反向传播：入弯提前刹车
        const float aBrake = 14f;
        for (int pass = 0; pass < 3; pass++)
        {
            for (int i = m - 1; i >= 0; i--)
            {
                float ds = Mathf.Max(0.3f, SegmentLength(i));
                float limit = Mathf.Sqrt(recSpeed[(i + 1) % m] * recSpeed[(i + 1) % m] + 2f * aBrake * ds);
                if (recSpeed[i] > limit) recSpeed[i] = limit;
            }
        }

        // 4. 正向传播：出弯加速上限
        const float aAccel = 9f;
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 1; i < m; i++)
            {
                float ds = Mathf.Max(0.3f, SegmentLength(i - 1));
                float limit = Mathf.Sqrt(recSpeed[i - 1] * recSpeed[i - 1] + 2f * aAccel * ds);
                if (recSpeed[i] > limit) recSpeed[i] = limit;
            }
        }
    }

    /// <summary>把一个世界坐标反算成 (进度 0~1, 横向偏移 m)，用于把配置里的发车格坐标落到环上。</summary>
    public float ProgressOf(Vector3 world, out float lane)
    {
        lane = 0f;
        if (points == null || points.Length < 2) return 0f;
        int best = 0;
        float bestD = float.MaxValue;
        for (int i = 0; i < points.Length; i++)
        {
            float d = (points[i] - world).sqrMagnitude;
            if (d < bestD) { bestD = d; best = i; }
        }
        lane = Vector3.Dot(world - points[best], rights[best]);
        return Mathf.Repeat(distances[best] / Mathf.Max(1f, totalLength), 1f);
    }

    // ------------------------------------------------------------------ 查询

    /// <summary>返回世界坐标在赛道上的进度（0~1，闭环）。hint 作为增量搜索缓存。</summary>
    public float GetProgress(Vector3 worldPos, ref int hint)
    {
        if (Count < 2) return 0f;
        int i = Nearest(worldPos, hint);
        hint = i;

        int j = (i + 1) % Count;
        Vector3 a = points[i];
        Vector3 ab = points[j] - a;
        float t = ab.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector3.Dot(worldPos - a, ab) / ab.sqrMagnitude) : 0f;
        float d = distances[i] + t * Vector3.Distance(a, points[j]);
        return Mathf.Repeat(d / totalLength, 1f);
    }

    /// <summary>沿用进度缓存，直接得到赛道进度。</summary>
    public float ProgressAt(Vector3 worldPos, ref int hint)
    {
        return GetProgress(worldPos, ref hint);
    }

    /// <summary>横向偏移（右为正），同时给出最近点与所在采样段。</summary>
    public float GetLateral(Vector3 worldPos, ref int hint, out Vector3 closest, out int index)
    {
        closest = worldPos;
        index = 0;
        if (Count < 2) return 0f;

        int i = Nearest(worldPos, hint);
        hint = i;
        int j = (i + 1) % Count;
        Vector3 a = points[i];
        Vector3 ab = points[j] - a;
        float t = ab.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector3.Dot(worldPos - a, ab) / ab.sqrMagnitude) : 0f;
        closest = a + ab * t;
        index = t < 0.5f ? i : j;

        Vector3 flat = worldPos - closest;
        flat.y = 0f;
        return Vector3.Dot(flat, rights[index]);
    }

    /// <summary>只要横向偏移，不关心最近点时用这个重载。</summary>
    public float GetLateral(Vector3 worldPos, ref int hint)
    {
        return GetLateral(worldPos, ref hint, out Vector3 _, out int _);
    }

    public Vector3 PointAt(float progress)
    {
        if (Count == 0) return Vector3.zero;
        float d = Mathf.Repeat(progress, 1f) * totalLength;
        int i = IndexByDistance(d);
        int j = (i + 1) % Count;
        float seg = Mathf.Max(1e-4f, SegmentLength(i));
        float t = Mathf.Clamp01((d - distances[i]) / seg);
        return Vector3.Lerp(points[i], points[j], t);
    }

    public Vector3 TangentAt(float progress)
    {
        if (Count == 0) return Vector3.forward;
        int i = IndexByDistance(Mathf.Repeat(progress, 1f) * totalLength);
        Vector3 d = points[(i + 1) % Count] - points[i];
        d.y = 0f;
        return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward;
    }

    public Vector3 RightAt(float progress)
    {
        return Vector3.Cross(Vector3.up, TangentAt(progress)).normalized;
    }

    public float SpeedAt(float progress)
    {
        if (Count == 0) return 60f;
        int i = IndexByDistance(Mathf.Repeat(progress, 1f) * totalLength);
        return recSpeed[i];
    }

    /// <summary>车辆前方 lookAhead 米处的目标点（含车道横向偏移），给 AI 走线用。</summary>
    public Vector3 PointAhead(Vector3 worldPos, float lookAheadMeters, float lateralOffset, ref int hint)
    {
        if (Count < 2) return worldPos;
        int i = Nearest(worldPos, hint);
        hint = i;
        float progress = Mathf.Repeat((distances[i] + lookAheadMeters) / totalLength, 1f);
        return PointAt(progress) + RightAt(progress) * lateralOffset;
    }

    // ------------------------------------------------------------------ 内部

    int Nearest(Vector3 p, int hint)
    {
        int m = Count;
        if (m == 0) return 0;
        hint = Mathf.Clamp(hint, 0, m - 1);

        float best = float.MaxValue;
        int bestIndex = hint;
        const int window = 40;
        for (int k = -window; k <= window; k++)
        {
            int i = (hint + k + m) % m;
            float d = SqrDistanceXZ(p, points[i]);
            if (d < best) { best = d; bestIndex = i; }
        }

        // 兜底全局搜索（例如重开、瞬移后被甩出局部窗口）
        if (best > 6400f)
        {
            best = float.MaxValue;
            for (int i = 0; i < m; i++)
            {
                float d = SqrDistanceXZ(p, points[i]);
                if (d < best) { best = d; bestIndex = i; }
            }
        }
        return bestIndex;
    }

    int IndexByDistance(float d)
    {
        int m = Count;
        if (m == 0) return 0;
        int lo = 0, hi = m - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (distances[mid] <= d) lo = mid; else hi = mid - 1;
        }
        return lo;
    }

    float SegmentLength(int i)
    {
        return Vector3.Distance(points[i], points[(i + 1) % Count]);
    }

    static float SqrDistanceXZ(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return dx * dx + dz * dz;
    }

    static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }
}
