using System.Collections.Generic;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;

/// <summary>
/// 运行时加载 glb 车模（glTFast），自动朝向对齐 + 按车长缩放 + 贴地，
/// 加载成功后隐藏原来的方块车，保留物理/吸附逻辑不变。
/// </summary>
public class CarModelLoader : MonoBehaviour
{
    public static string ModelFile = "AMR23.glb";   // StreamingAssets 下的文件名
    public static float TargetLength = 5.45f;       // F1 2026 车长约 5.4-5.6m
    public static bool LogStats = true;

    static GltfImport _cached;
    public static float ModelYaw = 0f;     // 车模朝向修正（度），每帧锁死防止被父级覆盖
    Transform _holder;
    float _yaw;
    static bool _loading;
    static bool _failed;

    public static void Attach(Transform body, Color tint, bool hideWheels = false, int teamId = -1,
                              int number = 0, int driverIndex = -1)
    {
        var go = new GameObject("ModelLoader");
        go.transform.SetParent(body, false);
        var loader = go.AddComponent<CarModelLoader>();
        loader._hideWheels = hideWheels;
        loader._teamId = teamId;
        loader._number = number;
        loader._driverIndex = driverIndex;
        loader.StartCoroutine(loader.Load(body, tint));
    }

    bool _hideWheels;
    int _teamId = -1;
    int _number;
    int _driverIndex = -1;

    // 车队三色：主色 / 副色 / 点缀色（全部 sRGB 输入，材质里按线性使用）
    static readonly Color[][] TeamLivery =
    {
        new[] { new Color(0.00f, 0.80f, 0.73f), new Color(0.05f, 0.06f, 0.07f), new Color(0.86f, 0.88f, 0.90f) }, // Mercedes
        new[] { new Color(0.86f, 0.02f, 0.02f), new Color(0.06f, 0.05f, 0.05f), new Color(0.95f, 0.95f, 0.95f) }, // Ferrari
        new[] { new Color(1.00f, 0.48f, 0.02f), new Color(0.03f, 0.10f, 0.32f), new Color(0.95f, 0.95f, 0.95f) }, // McLaren
        new[] { new Color(0.10f, 0.16f, 0.42f), new Color(0.03f, 0.04f, 0.06f), new Color(0.95f, 0.80f, 0.10f) }, // Red Bull
        new[] { new Color(0.16f, 0.34f, 0.86f), new Color(0.88f, 0.89f, 0.92f), new Color(0.90f, 0.16f, 0.20f) }, // Racing Bulls
        new[] { new Color(0.00f, 0.42f, 0.95f), new Color(0.90f, 0.35f, 0.60f), new Color(0.94f, 0.94f, 0.96f) }, // Alpine
        new[] { new Color(0.88f, 0.88f, 0.90f), new Color(0.08f, 0.08f, 0.09f), new Color(0.85f, 0.10f, 0.12f) }, // Haas
        new[] { new Color(0.72f, 0.74f, 0.78f), new Color(0.06f, 0.06f, 0.07f), new Color(0.80f, 0.10f, 0.10f) }, // Audi
        new[] { new Color(0.10f, 0.34f, 0.95f), new Color(0.92f, 0.93f, 0.95f), new Color(0.35f, 0.85f, 0.95f) }, // Williams
        new[] { new Color(0.02f, 0.42f, 0.34f), new Color(0.05f, 0.06f, 0.06f), new Color(0.80f, 0.92f, 0.20f) }, // Aston Martin
        new[] { new Color(0.72f, 0.60f, 0.32f), new Color(0.06f, 0.06f, 0.07f), new Color(0.95f, 0.95f, 0.95f) }, // Cadillac
    };


    // ---------- 侧箱字标（两个薄 quad，几乎零开销） ----------
    static readonly Material[] _decalMats = new Material[16];
    static Mesh _quadMesh, _quadMeshF;

    static Mesh QuadMesh(bool flipU)
    {
        var cached = flipU ? _quadMeshF : _quadMesh;
        if (cached != null) return cached;
        var m = new Mesh { name = flipU ? "DecalQuadF" : "DecalQuad" };
        m.vertices = new[] { new Vector3(-0.5f,-0.5f,0), new Vector3(0.5f,-0.5f,0), new Vector3(0.5f,0.5f,0), new Vector3(-0.5f,0.5f,0) };
        m.uv = flipU
            ? new[] { new Vector2(1,0), new Vector2(0,0), new Vector2(0,1), new Vector2(1,1) }
            : new[] { new Vector2(0,0), new Vector2(1,0), new Vector2(1,1), new Vector2(0,1) };
        m.triangles = new[] { 0,2,1, 0,3,2 };
        m.RecalculateNormals();
        m.RecalculateBounds();
        if (flipU) _quadMeshF = m; else _quadMesh = m;
        return m;
    }

    static Material DecalMaterial(int teamId)
    {
        int i = Mathf.Clamp(teamId, 0, 15);
        if (_decalMats[i] != null) return _decalMats[i];
        var baseMat = Resources.Load<Material>("Liveries/TeamDecal");
        if (baseMat == null) return null;
        var m = new Material(baseMat);
        var cell = DecalCell(i);
        m.mainTextureScale = new Vector2(cell.z, cell.w);
        m.mainTextureOffset = new Vector2(cell.x, cell.y);
        _decalMats[i] = m;
        return m;
    }

    void AddSideDecals(Transform holder, int teamId)
    {
        var mat = DecalMaterial(teamId);
        if (mat == null) { Debug.LogWarning("[CarModel] 缺 TeamDecal 材质"); return; }

        // 侧箱外壁：z 0.05..0.85，y 0.10..0.40，x ±0.46
        for (int side = 0; side < 2; side++)
        {
            var go = new GameObject("SideDecal" + side);
            go.transform.SetParent(holder, false);
            go.transform.localPosition = new Vector3(side == 0 ? 0.472f : -0.478f, 0.345f, 0.30f);
            go.transform.localRotation = Quaternion.Euler(0, side == 0 ? -90f : 90f, 0f);
            go.transform.localScale = new Vector3(0.64f, 0.165f, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = QuadMesh(false);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
    }


    // 每队：分割高度 / 斜率 / 弧深（沿车长的下弧）
    // ---------- F1 25 风贴花：车号 / 车手缩写 / 国旗 / 赞助标 ----------
    // 坐标全部取自实测车体（侧箱外壁 x≈0.47，尾翼端板 x≈0.414，尾翼顶面 y≈0.70，车鼻 y≈0.39）
    static Texture2D _sheetTex;
    static Material _sheetMat;
    static readonly Dictionary<int, Mesh> _sheetCache = new Dictionary<int, Mesh>();

    static Material SheetMat
    {
        get
        {
            if (_sheetMat == null)
            {
                var baseMat = Resources.Load<Material>("Liveries/TeamDecal");
                if (baseMat != null)
                {
                    _sheetMat = new Material(baseMat);
                    if (_sheetTex == null) _sheetTex = Resources.Load<Texture2D>("Liveries/DecalSheet");
                    if (_sheetTex != null) _sheetMat.mainTexture = _sheetTex;
                    if (_sheetMat.HasProperty("_CullMode")) _sheetMat.SetFloat("_CullMode", 0f);
                }
            }
            return _sheetMat;
        }
    }

    static Mesh SheetQuad(int cell, float w, float h)
    {
        int key = cell * 100000 + Mathf.RoundToInt(w * 1000f) * 100 + Mathf.RoundToInt(h * 1000f);
        Mesh cached;
        if (_sheetCache.TryGetValue(key, out cached) && cached != null) return cached;

        int cx = cell % 8, cyI = cell / 8;
        float u0 = cx / 8f, u1 = (cx + 1) / 8f;
        float v1 = 1f - cyI / 8f, v0 = 1f - (cyI + 1) / 8f;

        var m = new Mesh { name = "Sheet" + cell };
        m.vertices = new[] {
            new Vector3(-w * 0.5f, -h * 0.5f, 0f), new Vector3(w * 0.5f, -h * 0.5f, 0f),
            new Vector3(w * 0.5f,  h * 0.5f, 0f), new Vector3(-w * 0.5f,  h * 0.5f, 0f) };
        m.uv = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
        m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        m.RecalculateNormals(); m.RecalculateBounds();
        _sheetCache[key] = m;
        return m;
    }

    static void AddSheet(Transform hull, string name, int cell, Vector3 pos, Quaternion rot, float w, float h)
    {
        var go = new GameObject(name);
        go.transform.SetParent(hull, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.AddComponent<MeshFilter>().sharedMesh = SheetQuad(cell, w, h);
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = SheetMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    /// 号：逐位拼，居中。rot 决定朝向，digits 沿 rot*right 排列
    static void AddNumber(Transform hull, string name, int number, Vector3 pos, Quaternion rot, float h)
    {
        if (number <= 0) return;
        string t = number.ToString();
        float dw = h * 0.60f, gap = h * 0.05f, pitch = dw + gap;
        int n = t.Length;
        for (int i = 0; i < n; i++)
        {
            float off = (i - (n - 1) * 0.5f) * pitch;
            AddSheet(hull, name + i, t[i] - '0', pos + rot * new Vector3(off, 0f, 0f), rot, dw, h);
        }
    }

    void AddBranding(Transform hull, int teamId, int number, int driverIndex)
    {
        if (SheetMat == null) { Debug.LogWarning("[Decal] 缺 DecalSheet/TeamDecal"); return; }
        int drv = Mathf.Clamp(driverIndex, 0, 24);

        for (int side = 0; side < 2; side++)
        {
            float sx = side == 0 ? 0.474f : -0.480f;
            var rot = Quaternion.Euler(0f, side == 0 ? -90f : 90f, 0f);

            // 侧箱后段：大号车号
            AddNumber(hull, "SideNum" + side, number, new Vector3(sx, 0.300f, -0.30f), rot, 0.175f);
            // 侧箱下沿：国旗 + 车手缩写
            AddSheet(hull, "Flag" + side, 24 + drv % 16, new Vector3(sx - 0.008f, 0.210f, 0.055f), rot, 0.082f, 0.046f);
            AddSheet(hull, "Name" + side, 32 + drv, new Vector3(sx - 0.008f, 0.207f, 0.225f), rot, 0.125f, 0.048f);
            // 尾翼端板：赞助标一排
            int[] cells = { 8, 14, 20 };
            for (int i = 0; i < cells.Length; i++)
                AddSheet(hull, "Sp" + side + "_" + i, cells[i],
                    new Vector3(side == 0 ? 0.416f : -0.416f, 0.600f, -1.400f + i * 0.100f), rot, 0.082f, 0.048f);
        }

        // 尾翼顶面：大号车号（追车视角第一眼）
        AddNumber(hull, "TopNum", number, new Vector3(0f, 0.702f, -1.330f), Quaternion.Euler(90f, 0f, 0f), 0.235f);
        // 车鼻顶面：小号车号
        AddNumber(hull, "NoseNum", number, new Vector3(0f, 0.392f, 1.720f), Quaternion.Euler(90f, 0f, 0f), 0.090f);
    }

    // 调试：把车模顶点坐标（holder 局部空间）导出，便于精确算侧箱/车鼻表面
    static void DumpMesh(Transform holder)
    {
        var args = System.Environment.GetCommandLineArgs();
        bool on = false;
        foreach (var a in args) if (a == "-dumpmesh") on = true;
        if (!on) return;
        var sb = new System.Text.StringBuilder();
        foreach (var mf in holder.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = mf.sharedMesh;
            if (mesh == null) continue;
            var vs = mesh.vertices;
            for (int i = 0; i < vs.Length; i += 3)
            {
                Vector3 w = holder.InverseTransformPoint(mf.transform.TransformPoint(vs[i]));
                sb.Append(w.x.ToString("F3")).Append(',').Append(w.y.ToString("F3")).Append(',').Append(w.z.ToString("F3")).Append('\n');
            }
        }
        string path = "/Users/mac/Doubao/chats/2026-12-07/new-chat-2/mesh_dump.txt";
        System.IO.File.WriteAllText(path, sb.ToString());
        Debug.Log("[Dump] " + path + " lines=" + (sb.Length / 20));
    }

    static readonly float[][] SplitPresets =
    {
        new[] { 0.40f, -0.17f, 0.10f }, // Mercedes
        new[] { 0.46f, -0.14f, 0.06f }, // Ferrari
        new[] { 0.36f, -0.20f, 0.12f }, // McLaren
        new[] { 0.50f, -0.18f, 0.08f }, // Red Bull
        new[] { 0.40f, -0.16f, 0.10f }, // Racing Bulls
        new[] { 0.38f, -0.19f, 0.12f }, // Alpine
        new[] { 0.44f, -0.20f, 0.08f }, // Haas
        new[] { 0.30f, -0.08f, 0.22f }, // Audi（与 Haas 拉开差异：分界更低、弧更大）
        new[] { 0.36f, -0.22f, 0.12f }, // Williams
        new[] { 0.40f, -0.18f, 0.10f }, // Aston Martin
        new[] { 0.46f, -0.15f, 0.08f }, // Cadillac
    };

    static Texture2D _decalTex;
    static Texture2D DecalTex
    {
        get
        {
            if (_decalTex == null) _decalTex = Resources.Load<Texture2D>("Liveries/LiveryDecals");
            return _decalTex;
        }
    }

    /// <summary>512 图集 4x4：第 i 格 → uv 矩形。</summary>
    static Vector4 DecalCell(int teamId)
    {
        int i = Mathf.Clamp(teamId, 0, 15);
        int cx = i % 4, cy = i / 4;
        return new Vector4(cx * 0.25f, 1f - (cy + 1) * 0.25f, 0.25f, 0.25f);
    }

    static bool _liveryLogged;
    static Material _liveryMat;
    static Material LiveryMaterial
    {
        get
        {
            if (_liveryMat == null) _liveryMat = Resources.Load<Material>("Liveries/Livery");
            return _liveryMat;
        }
    }

    /// <summary>队伍色亮度归一：高饱和主色压到车漆亮度，避免金属高光下发光。</summary>
    static Color Paintify(Color c)
    {
        float lum = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
        if (lum > 0.80f) c = Color.Lerp(c, Color.black, 1f - 0.80f / lum);
        return c;
    }

    IEnumerator Load(Transform body, Color tint)
    {
        string path = Path.Combine(Application.streamingAssetsPath, ModelFile);
        if (!File.Exists(path))
        {
            Debug.LogWarning("[CarModel] 找不到车模：" + path);
            yield break;
        }
        if (_failed) yield break;

        if (_cached == null)
        {
            while (_loading) yield return null;     // 多车共用一次加载
            if (_cached == null)
            {
                _loading = true;
                var gltf = new GltfImport(materialGenerator: new BuiltInMaterialGenerator());
                Task<bool> t = gltf.Load(new System.Uri(path).AbsoluteUri);
                while (!t.IsCompleted) yield return null;
                _loading = false;
                if (t.IsFaulted || !t.Result)
                {
                    _failed = true;
                    Debug.LogError("[CarModel] 加载失败：" + (t.Exception != null ? t.Exception.Message : "unknown"));
                    yield break;
                }
                _cached = gltf;
            }
        }

        var holder = new GameObject("CarModel");
        holder.transform.SetParent(body, false);
        _holder = holder.transform;
        _yaw = ModelYaw;

        Task<bool> inst = _cached.InstantiateSceneAsync(holder.transform);
        while (!inst.IsCompleted) yield return null;
        if (inst.IsFaulted || !inst.Result)
        {
            Debug.LogError("[CarModel] 实例化失败");
            Object.Destroy(holder);
            yield break;
        }

        FitToCar(holder.transform, tint);
        HideBlockCar(body, _hideWheels);
        AddSideDecals(holder.transform, _teamId);
        AddBranding(holder.transform, _teamId, _number, _driverIndex);
        DumpMesh(holder.transform);
        CarLod.Apply(holder.transform);          // 生成 LOD1/LOD2 并按屏幕占比切换
        if (LogStats) ReportStats(holder);
    }

    void LateUpdate()
    {
        if (_holder != null) _holder.localRotation = Quaternion.Euler(0f, _yaw, 0f);
    }

    /// 统一尺寸/朝向/落地：最长水平轴对齐 +Z，长度 = TargetLength，底部贴 y=0
    void FitToCar(Transform root, Color tint)
    {
        var renderers = root.GetComponentsInChildren<Renderer>();
        foreach (var rd in renderers) { rd.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; rd.receiveShadows = false; }
        if (renderers.Length == 0) return;

        Bounds b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);

        // 最长水平轴判定车头方向
        Vector3 size = b.size;
        // 实测 AMR23 车身长轴在 X，需绕 Y 转 -90° 才朝向 +Z（车头向前）
        bool alongX = size.x > size.z;
        root.localRotation = Quaternion.Euler(0f, ModelYaw, 0f);
        _yaw = ModelYaw;

        // 重新计算包围盒后缩放
        b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        float len = Mathf.Max(Mathf.Max(b.size.x, b.size.z), 0.001f);   // 用水平长边，避免旋转后取到车宽
        float s = TargetLength / len;
        root.localScale = Vector3.one * s;

        // 重新计算并贴地 + 居中
        b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        Vector3 shift = new Vector3(b.center.x - root.position.x, b.min.y - root.position.y + 0.02f, b.center.z - root.position.z);
        root.position -= shift;

        // 涂装：全车共用一个 Livery 材质（Resources/Liveries/Livery），
        // 每台车只传三色 + 分割参数（MaterialPropertyBlock），不克隆材质、不新增贴图。
        Color[] trio = (_teamId >= 0 && _teamId < TeamLivery.Length) ? TeamLivery[_teamId] : null;
        Color c1 = trio != null ? trio[0] : tint;
        Color c2 = trio != null ? trio[1] : new Color(0.06f, 0.06f, 0.07f);
        Color c3 = trio != null ? trio[2] : new Color(0.90f, 0.90f, 0.92f);
        c1 = Paintify(c1);

        var livery = LiveryMaterial;
        if (livery != null && DecalTex != null) livery.SetTexture("_DecalTex", DecalTex);
        if (livery == null)
            Debug.LogWarning("[CarModel] 找不到 Resources/Liveries/Livery，回退纯色");
        else if (!_liveryLogged)
        {
            _liveryLogged = true;
        }

        int bodyCount = 0;
        foreach (var r in renderers)
        {
            if (livery != null)
            {
                var slots = r.sharedMaterials;
                for (int k = 0; k < slots.Length; k++) slots[k] = livery;
                r.sharedMaterials = slots;

                int ti = Mathf.Clamp(_teamId, 0, SplitPresets.Length - 1);
                var sp = SplitPresets[ti];
                var mpb = new MaterialPropertyBlock();
                mpb.SetColor("_Color1", c1);
                mpb.SetColor("_Color2", c2);
                mpb.SetColor("_Color3", c3);
                mpb.SetColor("_Color4", c3 * 0.92f);
                mpb.SetColor("_DecalTint", c3.grayscale > 0.6f ? new Color(0.97f, 0.97f, 0.98f) : new Color(0.96f, 0.96f, 0.96f));
                mpb.SetFloat("_Smoothness", 0.64f);
                mpb.SetFloat("_SplitY", sp[0]);
                mpb.SetFloat("_SplitSlope", sp[1]);
                mpb.SetFloat("_SplitArc", sp[2]);
                mpb.SetFloat("_DecalOn", 0f);
                mpb.SetVector("_DecalCell", DecalCell(_teamId));
                r.SetPropertyBlock(mpb);
                bodyCount++;
                continue;
            }

            // 兜底：找不到涂装材质时沿用旧的纯色方案
            var srcMats = r.sharedMaterials;
            var clone = new Material[srcMats.Length];
            for (int k = 0; k < srcMats.Length; k++)
                clone[k] = srcMats[k] != null ? new Material(srcMats[k]) : null;
            r.sharedMaterials = clone;

            var mats = r.materials;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null) continue;
                m.mainTexture = null;
                m.SetTexture("_BaseMap", null);
                m.color = c1;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c1);
            }
            bodyCount++;
        }
        Debug.Log("[CarModel] 涂装完成：renderer " + bodyCount + " 个 · 队伍 " + _teamId +
                  " · 主色 " + ColorUtility.ToHtmlStringRGB(c1) + " 副色 " + ColorUtility.ToHtmlStringRGB(c2) +
                  " 点缀 " + ColorUtility.ToHtmlStringRGB(c3));
    }

    static void HideBlockCar(Transform body, bool hideWheels = false)
    {
        if (hideWheels)
        {
            foreach (var mr in body.GetComponentsInChildren<MeshRenderer>(true))
                if (mr.gameObject.name.StartsWith("Wheel")) mr.enabled = false;
        }
        // 只关方块车自身的车身：VehicleBody 直接挂在 body 上，轮胎/Wheel*、车模子树都保留
        foreach (var mr in body.GetComponents<MeshRenderer>())
            mr.enabled = false;
        foreach (Transform child in body)
        {
            string cn = child.name;
            if (cn.StartsWith("Wheel") || cn.Contains("CarModel") || cn.Contains("ModelLoader")) continue;
            foreach (var mr in child.GetComponents<MeshRenderer>())
            {
                if (mr.gameObject.name.StartsWith("Wheel")) continue;
                mr.enabled = false;
            }
        }
    }

    static void ReportStats(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        int tris = 0, mats = 0;
        foreach (var r in rs)
        {
            if (r is MeshRenderer || r is SkinnedMeshRenderer)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) tris += mf.sharedMesh.triangles.Length / 3;
                mats += r.sharedMaterials.Length;
            }
        }
        Debug.Log("[CarModel] 车模就绪：renderer=" + rs.Length + " tris=" + tris + " materialSlots=" + mats);
    }
}
