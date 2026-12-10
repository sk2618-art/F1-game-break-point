using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 车模轮组：把 glb 里的 4 个轮子聚成 4 组，挂到自转轴心上（随车速滚动），
/// 并在每个轮子的外侧/内侧各贴一圈「胎边色环」（F1 轮胎配方标识：红/黄/白/绿/蓝）。
/// 色环用 Unlit 材质，所有视角（车内 / T-Cam / 追车）都能看到，且不受光照影响不会变暗。
/// </summary>
public class CarWheels : MonoBehaviour
{
    class Wheel
    {
        public Transform pivot;
        public float radius;
        public Vector3 home;      // 车模自带的轮位（车根节点局部坐标）
    }

    CarController _car;
    Transform _body;
    Color? _ring;

    System.Collections.IEnumerator RetryBuild()
    {
        for (int i = 0; i < 16 && _wheels.Count < 4; i++)
        {
            yield return new WaitForSeconds(0.4f);
            if (_body == null) yield break;
            Build(_body, _ring);
        }
    }
    /// <summary>后轮相对车模轮拱的额外后移距离（米）。</summary>
    public const float RearAxleShift = 0.8f;

    /// <summary>前轮整体前移距离（米，车头 +Z）。</summary>
    public const float FrontAxleShift = 0.4f;

    readonly List<Wheel> _wheels = new List<Wheel>();
    readonly List<MeshRenderer> _rings = new List<MeshRenderer>();
    bool _aligned;
    float _angle;
    bool _logged;

    /// <summary>配方色：软=红 中=黄 硬=白 半雨=绿 全雨=蓝</summary>
    public static Color CompoundColor(TyreCompound c)
    {
        switch (c)
        {
            case TyreCompound.Soft: return new Color(0.90f, 0.10f, 0.12f);
            case TyreCompound.Hard: return new Color(0.94f, 0.94f, 0.96f);
            case TyreCompound.Inter: return new Color(0.10f, 0.72f, 0.30f);
            case TyreCompound.Wet: return new Color(0.12f, 0.38f, 0.92f);
            default: return new Color(0.96f, 0.80f, 0.10f);   // Medium 黄
        }
    }

    public static string CompoundName(TyreCompound c)
    {
        switch (c)
        {
            case TyreCompound.Soft: return "软胎 · 红边";
            case TyreCompound.Hard: return "硬胎 · 白边";
            case TyreCompound.Inter: return "半雨 · 绿边";
            case TyreCompound.Wet: return "全雨 · 蓝边";
            default: return "中性 · 黄边";
        }
    }

    /// <summary>在车模上装配轮组。ringColor 为 null 时不画色环（对手车）。</summary>
    public static CarWheels Attach(Transform carRoot, Transform body, Color? ringColor)
    {
        var cw = carRoot.GetComponent<CarWheels>();
        if (cw == null) cw = carRoot.gameObject.AddComponent<CarWheels>();
        cw._car = carRoot.GetComponent<CarController>();
        cw._body = body;
        cw._ring = ringColor;
        cw.Build(body, ringColor);                 // 车模可能还没加载完
        if (cw._wheels.Count < 4) cw.StartCoroutine(cw.RetryBuild());
        return cw;
    }

    void Build(Transform body, Color? ringColor)
    {
        if (_wheels.Count > 0) return;
        _wheels.Clear();

        // 1) 收集轮子网格（排除 LOD 克隆，避免破坏 LODGroup）
        var renderers = body.GetComponentsInChildren<MeshRenderer>(true);
        var candidates = new List<MeshRenderer>();
        foreach (var r in renderers)
        {
            string n = (r.gameObject.name + " " + r.name).ToLowerInvariant();
            if (n.Contains("lod1") || n.Contains("lod2")) continue;
            if (n.Contains("wheel") || n.Contains("tyre") || n.Contains("tire") || n.Contains("rim"))
                candidates.Add(r);
        }
        if (candidates.Count < 4)
        {
            if (!_logged) { _logged = true; foreach (var r in renderers) Debug.Log("[CarWheels] mesh=" + r.gameObject.name); }
            return;
        }
        foreach (var r in candidates) Debug.Log("[CarWheels] wheel=" + r.gameObject.name + " c=" + r.bounds.center);

        // 2) 按空间位置聚类成 4 组（阈值 0.55m）
        var groups = new List<List<MeshRenderer>>();
        foreach (var r in candidates)
        {
            Vector3 c = r.bounds.center;
            List<MeshRenderer> hit = null;
            foreach (var g in groups)
            {
                Vector3 gc = Vector3.zero;
                foreach (var x in g) gc += x.bounds.center;
                gc /= g.Count;
                if ((gc - c).sqrMagnitude < 0.55f * 0.55f) { hit = g; break; }
            }
            if (hit != null) hit.Add(r);
            else groups.Add(new List<MeshRenderer> { r });
        }

        // 2.5) F1 只有 4 个轮子：保留体积最大的 4 组（彼此间距 > 1.2m），其余多余轮子隐藏
        if (groups.Count > 4)
        {
            groups.Sort((a, b) => GroupVolume(b).CompareTo(GroupVolume(a)));
            var keep = new List<List<MeshRenderer>>();
            foreach (var g in groups)
            {
                if (keep.Count >= 4) break;
                Vector3 c = GroupCenter(g);
                bool far = true;
                foreach (var k in keep) if ((GroupCenter(k) - c).sqrMagnitude < 1.2f * 1.2f) { far = false; break; }
                if (far) keep.Add(g);
            }
            foreach (var g in groups)
            {
                if (keep.Contains(g)) continue;
                foreach (var r in g)
                {
                    r.enabled = false;                       // 隐藏多余轮子（不删父节点，避免破坏车模层级）
                    Debug.Log("[CarWheels] 隐藏多余轮子 " + r.gameObject.name);
                }
            }
            groups = keep;
        }

        // 3) 每组建一个自转轴 + 胎边色环
        var ringMesh = ringColor.HasValue ? MakeRingMesh(28, 0.86f, 1.0f, 0.07f) : null;
        foreach (var g in groups)
        {
            // 半径只取「最大单体网格」的包围盒：合并包围盒会把悬挂/刹车导风也算进去，导致色环偏大
            MeshRenderer core = g[0];
            float bestVol = -1f;
            foreach (var r in g)
            {
                Vector3 rs = r.bounds.size;
                float v = rs.x * rs.y * rs.z;
                if (v > bestVol) { bestVol = v; core = r; }
            }
            Bounds b = core.bounds;

            var pivotGo = new GameObject("WheelPivot");
            pivotGo.transform.SetParent(transform, false);
            pivotGo.transform.position = b.center;
            pivotGo.transform.rotation = transform.rotation;          // 与车身同向：本地 X 即车宽方向

            foreach (var r in g)
            {
                if (r.transform.IsChildOf(pivotGo.transform)) continue;
                r.transform.SetParent(pivotGo.transform, true);
            }

            Debug.Log(string.Format("[CarWheels] grp size={0} euler={1} rootScale={2} bodyScale={3} local={4}",
                b.size, pivotGo.transform.eulerAngles, transform.lossyScale, body.lossyScale,
                transform.InverseTransformPoint(b.center)));
            Vector3 sz = pivotGo.transform.InverseTransformVector(b.size);
            sz = new Vector3(Mathf.Abs(sz.x), Mathf.Abs(sz.y), Mathf.Abs(sz.z));
            float radius = Mathf.Max(sz.y, sz.z) * 0.5f;
            radius = Mathf.Clamp(radius, 0.24f, 0.36f);   // F1 干胎半径约 0.36m
            // 世界 AABB 的 x 尺寸随车头朝向变化，不能当胎宽用；F1 胎宽 0.30~0.40m
            float halfW = 0.15f;
            if (radius < 0.15f) continue;

            if (ringMesh != null && ringColor.HasValue)
            {
                var mat = MakeRingMat(ringColor.Value);
                // 只在车轮「外侧」贴一圈：左右轮按车体局部 X 判断朝向，避免色环跑到舱内挡住视线
                float side = pivotGo.transform.localPosition.x >= 0f ? 1f : -1f;
                for (int k = 0; k < 1; k++)
                {
                    var ring = new GameObject("TyreRing");
                    ring.transform.SetParent(pivotGo.transform, false);
                    ring.transform.localPosition = new Vector3(side * (halfW - 0.012f), 0f, 0f);
                    ring.transform.localScale = Vector3.one * radius * 0.99f;
                    ring.AddComponent<MeshFilter>().sharedMesh = ringMesh;
                    var mr = ring.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    _rings.Add(mr);
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                }
            }

            _wheels.Add(new Wheel
            {
                pivot = pivotGo.transform,
                radius = radius,
                home = transform.InverseTransformPoint(b.center)
            });
        }

        Debug.Log("[CarWheels] 轮组 " + _wheels.Count + " 个，色环=" + (ringColor.HasValue ? "有" : "无"));
        AlignWheels();
    }

    /// <summary>换胎后刷新胎边色环颜色（进站换配方时调用）。</summary>
    public void SetCompoundColor(Color c)
    {
        for (int i = 0; i < _rings.Count; i++)
        {
            if (_rings[i] == null) continue;
            var m = new Material(_rings[i].sharedMaterial);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.SetColor("_Color", c);
            _rings[i].sharedMaterial = m;
        }
        _ring = c;
        Debug.Log("[CarWheels] 胎边色环更新为 " + ColorUtility.ToHtmlStringRGB(c));
    }

    /// <summary>
    /// 把 4 个轮子吸附到 F1 标准轮位（前轴 +1.80m / 后轴 -1.85m，轮距 ±0.85m，胎半径 0.36m），
    /// 并按标准直径缩放轮子——解决 glb 里轮子被压在车身内侧、尺寸不对的问题。
    /// 只移动 pivot（轮子 + 色环都是它的子物体），自转逻辑不受影响。
    /// </summary>
    void AlignWheels()
    {
        if (_aligned || _wheels.Count != 4) return;
        _aligned = true;

        Vector3 fwd = transform.forward;
        Vector3 right = transform.right;
        Vector3 center = transform.position;

        bool init = false;
        Bounds bb = new Bounds(center, Vector3.zero);
        foreach (var r in transform.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!r.enabled) continue;
            bool underPivot = false;
            Transform t = r.transform;
            while (t != null && t != transform)
            {
                if (t.name.StartsWith("WheelPivot")) { underPivot = true; break; }
                t = t.parent;
            }
            if (underPivot) continue;
            if (!init) { bb = r.bounds; init = true; }
            else bb.Encapsulate(r.bounds);
        }
        center = new Vector3(bb.center.x, transform.position.y, bb.center.z);

        const float targetRadius = 0.36f;

        for (int i = 0; i < _wheels.Count; i++)
        {
            Wheel w = _wheels[i];
            if (w.pivot == null) continue;

            // 直接回到车模自带轮位（AMR23 原厂约 ±0.82 / 前后 ±1.10~1.15），保证和轮拱重合
            Vector3 home = w.home;
            home.x = Mathf.Sign(home.x) * 0.82f;
            home.y = 0.36f;
            if (home.z < 0f) home.z -= RearAxleShift;   // 后轮整体后移（车头 +Z）
            else home.z += FrontAxleShift;              // 前轮整体前移
            w.pivot.localPosition = home;

            float scale = Mathf.Clamp(targetRadius / Mathf.Max(0.05f, w.radius), 0.35f, 3.0f);
            w.pivot.localScale = w.pivot.localScale * scale;
            w.radius = targetRadius;

            w.pivot.rotation = transform.rotation;
        }
        string dump = "";
        foreach (var w in _wheels) dump += string.Format("({0:0.00},{1:0.00},{2:0.00}) ", w.pivot.localPosition.x, w.pivot.localPosition.y, w.pivot.localPosition.z);
        Debug.Log("[CarWheels] 轮位已对齐 " + (transform.GetComponent<CarController>() != null && transform.GetComponent<CarController>().isPlayer ? "玩家车" : "AI车")
            + " rearShift=" + RearAxleShift + " frontShift=" + FrontAxleShift + " " + dump);
    }

    static Bounds GroupBounds(List<MeshRenderer> g)
    {
        Bounds b = g[0].bounds;
        for (int i = 1; i < g.Count; i++) b.Encapsulate(g[i].bounds);
        return b;
    }

    static Vector3 GroupCenter(List<MeshRenderer> g) => GroupBounds(g).center;

    static float GroupVolume(List<MeshRenderer> g)
    {
        Vector3 s = GroupBounds(g).size;
        return s.x * s.y * s.z;
    }

    static Material _ringMat;
    static int _ringColorKey = -999;

    static Material MakeRingMat(Color c)
    {
        int key = c.GetHashCode();
        if (_ringMat != null && key == _ringColorKey) return _ringMat;
        var sh = MaterialFactory.RefShader("URPRefs/URPRef_Unlit", "Universal Render Pipeline/Unlit");
        var m = new Material(sh) { name = "TyreRing_" + key };
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 0f);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);      // 双面可见
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.SetColor("_Color", c);
        _ringMat = m;
        _ringColorKey = key;
        return m;
    }

    /// <summary>带厚度的胎边色环（法线沿 X），单位半径，靠 scale 缩放。</summary>
    static Mesh MakeRingMesh(int segs, float inner, float outer, float depth)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        float h = depth * 0.5f;
        // 每个分段 4 个点：+X 面的内/外，-X 面的内/外
        for (int i = 0; i <= segs; i++)
        {
            float a = Mathf.PI * 2f * i / segs;
            float cs = Mathf.Cos(a), sn = Mathf.Sin(a);
            verts.Add(new Vector3(h, cs * inner, sn * inner));      // 0 前内
            verts.Add(new Vector3(h, cs * outer, sn * outer));      // 1 前外
            verts.Add(new Vector3(-h, cs * inner, sn * inner));     // 2 后内
            verts.Add(new Vector3(-h, cs * outer, sn * outer));     // 3 后外
        }
        for (int i = 0; i < segs; i++)
        {
            int b = i * 4, n = b + 4;
            // 前环面
            tris.Add(b); tris.Add(b + 1); tris.Add(n + 1);
            tris.Add(b); tris.Add(n + 1); tris.Add(n);
            // 后环面
            tris.Add(b + 2); tris.Add(n + 3); tris.Add(b + 3);
            tris.Add(b + 2); tris.Add(n + 2); tris.Add(n + 3);
            // 外圆柱面
            tris.Add(b + 1); tris.Add(b + 3); tris.Add(n + 3);
            tris.Add(b + 1); tris.Add(n + 3); tris.Add(n + 1);
            // 内圆柱面
            tris.Add(b); tris.Add(n); tris.Add(n + 2);
            tris.Add(b); tris.Add(n + 2); tris.Add(b + 2);
        }
        var m = new Mesh { name = "TyreRing" };
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    void Update()
    {
        if (_wheels.Count == 0 || _car == null) return;
        float speed = _car.Speed;
        for (int i = 0; i < _wheels.Count; i++)
        {
            var w = _wheels[i];
            if (w.pivot == null) continue;
            float deg = speed / Mathf.Max(0.15f, w.radius) * Mathf.Rad2Deg * Time.deltaTime;
            // 车头 +Z、车宽 +X：前进时绕车宽方向反向自转
            w.pivot.Rotate(Vector3.right, -deg, Space.Self);
        }
    }
}
