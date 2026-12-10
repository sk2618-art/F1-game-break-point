using UnityEngine;

/// <summary>
/// 座舱道具：F1 方向盘（弧形盘面 + 拇指握把 + 手套 + 换挡 LED 灯条 + 中央屏）与碳纤维底板 / 扩散器。
/// 方向盘随转向转动（前轮角 + 横摆率共同驱动，放到 ±110° 观感）。
/// </summary>
public class CarCockpitProps : MonoBehaviour
{
    public Transform wheel;
    public float steerGain = 3.2f;
    public float yawRateGain = 1.8f;
    public float wheelTilt = 14f;

    Material[] _ledMats = new Material[0];
    CarController _car;
    float _angle;
    float _lastYaw;
    float _smoothedRate;

    static readonly Color LedOff = new Color(0.06f, 0.06f, 0.06f);
    static readonly Color LedGreen = new Color(0.10f, 0.95f, 0.35f);
    static readonly Color LedRed = new Color(1.00f, 0.12f, 0.08f);
    static readonly Color LedBlue = new Color(0.20f, 0.55f, 1.00f);

    public static void Attach(Transform body)
    {
        var go = new GameObject("CockpitProps");
        go.transform.SetParent(body, false);
        var props = go.AddComponent<CarCockpitProps>();
        props.Build(body);
    }

    void Build(Transform body)
    {
        var carbon = MakeMat("Carbon", new Color(0.075f, 0.080f, 0.085f), 0.50f, 0.30f);
        var carbonSoft = MakeMat("CarbonSoft", new Color(0.11f, 0.115f, 0.12f), 0.35f, 0.15f);
        var green = MakeMat("Accent", new Color(0.05f, 0.55f, 0.30f), 0.35f, 0.20f);
        var screen = MakeMat("Screen", new Color(0.015f, 0.02f, 0.02f), 0.92f, 0.10f);
        var glove = MakeMat("Glove", new Color(0.20f, 0.22f, 0.24f), 0.35f, 0.05f);
        var gloveTrim = MakeMat("GloveTrim", new Color(0.12f, 0.34f, 0.24f), 0.30f, 0.05f);

        // ---------- 方向盘 ----------
        var wheelRoot = new GameObject("SteeringWheel");
        wheelRoot.transform.SetParent(body, false);
        wheelRoot.transform.localPosition = new Vector3(0f, 0.80f, 0.16f);
        wheelRoot.transform.localRotation = Quaternion.Euler(wheelTilt, 0f, 0f);
        wheel = wheelRoot.transform;

        // 弧形盘面（上宽下窄、四角倒角）
        CurvedPlate(wheel, carbon);

        Box(wheel, "GripL", new Vector3(-0.163f, -0.015f, 0f), new Vector3(0.048f, 0.155f, 0.048f), carbonSoft);
        Box(wheel, "GripR", new Vector3(0.163f, -0.015f, 0f), new Vector3(0.048f, 0.155f, 0.048f), carbonSoft);
        Box(wheel, "PaddleL", new Vector3(-0.095f, 0.088f, -0.028f), new Vector3(0.062f, 0.018f, 0.010f), green);
        Box(wheel, "PaddleR", new Vector3(0.095f, 0.088f, -0.028f), new Vector3(0.062f, 0.018f, 0.010f), green);

        Box(wheel, "Display", new Vector3(0f, 0.000f, -0.022f), new Vector3(0.105f, 0.072f, 0.008f), screen);
        Box(wheel, "DisplayFrame", new Vector3(0f, 0.000f, -0.019f), new Vector3(0.118f, 0.085f, 0.004f), carbonSoft);

        // 换挡 LED 灯条（5 颗，按速度递进点亮）
        _ledMats = new Material[5];
        for (int i = 0; i < 5; i++)
        {
            var m = MakeMat("Led" + i, LedOff, 0.95f, 0.05f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", LedOff);
            _ledMats[i] = m;
            float x = -0.048f + i * 0.024f;
            Box(wheel, "Led" + i, new Vector3(x, 0.064f, -0.026f), new Vector3(0.014f, 0.014f, 0.006f), m);
        }

        // ---------- 手套（握手处，随盘一起转） ----------
        Box(wheel, "HandL", new Vector3(-0.168f, -0.050f, -0.012f), new Vector3(0.058f, 0.088f, 0.062f), glove);
        Box(wheel, "HandR", new Vector3(0.168f, -0.050f, -0.012f), new Vector3(0.058f, 0.088f, 0.062f), glove);
        Box(wheel, "CuffL", new Vector3(-0.168f, -0.100f, -0.012f), new Vector3(0.064f, 0.026f, 0.068f), gloveTrim);
        Box(wheel, "CuffR", new Vector3(0.168f, -0.100f, -0.012f), new Vector3(0.064f, 0.026f, 0.068f), gloveTrim);

        Box(body, "SteerColumn", new Vector3(0f, 0.74f, 0.06f), new Vector3(0.05f, 0.10f, 0.22f), carbon);

        // ---------- 底板 / 扩散器 ----------
        var ft = new GameObject("Floor").transform;
        ft.SetParent(body, false);
        Box(ft, "UnderFloor", new Vector3(0f, 0.055f, 0.15f), new Vector3(1.85f, 0.045f, 3.6f), carbon);
        Box(ft, "SkirtL", new Vector3(-0.93f, 0.10f, 0.15f), new Vector3(0.07f, 0.10f, 3.4f), carbon);
        Box(ft, "SkirtR", new Vector3(0.93f, 0.10f, 0.15f), new Vector3(0.07f, 0.10f, 3.4f), carbon);
        for (int i = -2; i <= 2; i++)
            Box(ft, "DiffuserF" + i, new Vector3(i * 0.32f, 0.14f, -1.55f), new Vector3(0.03f, 0.22f, 0.55f), carbon);
    }

    /// <summary>F1 风格弧形平板：上宽下窄、四角倒角，扇形三角化 + 挤出厚度。</summary>
    static void CurvedPlate(Transform parent, Material mat)
    {
        Vector2[] p =
        {
            new Vector2(-0.150f,  0.030f),
            new Vector2(-0.150f,  0.062f),
            new Vector2(-0.100f,  0.075f),
            new Vector2( 0.000f,  0.080f),
            new Vector2( 0.100f,  0.075f),
            new Vector2( 0.150f,  0.062f),
            new Vector2( 0.150f,  0.030f),
            new Vector2( 0.134f, -0.035f),
            new Vector2( 0.098f, -0.072f),
            new Vector2( 0.000f, -0.080f),
            new Vector2(-0.098f, -0.072f),
            new Vector2(-0.134f, -0.035f),
        };
        const float halfT = 0.018f;
        int n = p.Length;
        var verts = new System.Collections.Generic.List<Vector3>();
        var tris = new System.Collections.Generic.List<int>();

        for (int i = 0; i < n; i++) verts.Add(new Vector3(p[i].x, p[i].y, -halfT));
        int backCenter = verts.Count; verts.Add(new Vector3(0f, 0f, -halfT));
        for (int i = 0; i < n; i++)
        {
            int a = i, b = (i + 1) % n;
            tris.Add(backCenter); tris.Add(a); tris.Add(b);
        }

        int fBase = verts.Count;
        for (int i = 0; i < n; i++) verts.Add(new Vector3(p[i].x, p[i].y, halfT));
        int frontCenter = verts.Count; verts.Add(new Vector3(0f, 0f, halfT));
        for (int i = 0; i < n; i++)
        {
            int a = fBase + i, b = fBase + (i + 1) % n;
            tris.Add(frontCenter); tris.Add(b); tris.Add(a);
        }

        for (int i = 0; i < n; i++)
        {
            int i2 = (i + 1) % n;
            int a0 = i, a1 = i2, b0 = fBase + i, b1 = fBase + i2;
            tris.Add(a0); tris.Add(b0); tris.Add(b1);
            tris.Add(a0); tris.Add(b1); tris.Add(a1);
        }

        var mesh = new Mesh { name = "WheelPlate" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        var go = new GameObject("WheelPlate");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    void Start()
    {
        _car = GetComponentInParent<CarController>();
    }

    void LateUpdate()
    {
        if (wheel == null) return;
        if (_car == null) { _car = GetComponentInParent<CarController>(); if (_car == null) return; }

        float dt = Mathf.Max(0.001f, Time.deltaTime);
        float yaw = _car.Yaw;
        float yawRate = Mathf.DeltaAngle(_lastYaw, yaw) / dt;
        _lastYaw = yaw;
        _smoothedRate = Mathf.Lerp(_smoothedRate, yawRate, dt * 8f);

        float target = Mathf.Clamp(-(_car.VisualSteer * steerGain + _smoothedRate * yawRateGain), -110f, 110f);
        _angle = Mathf.Lerp(_angle, target, dt * 9f);
        wheel.localRotation = Quaternion.Euler(wheelTilt, 0f, _angle);

        UpdateLeds();
    }

    void UpdateLeds()
    {
        if (_car == null || _ledMats.Length == 0) return;
        float ratio = Mathf.Clamp01(_car.Speed / Mathf.Max(1f, _car.maxSpeed));
        int lit = Mathf.FloorToInt(ratio * 5.9f);
        bool over = ratio > 0.96f;
        for (int i = 0; i < _ledMats.Length; i++)
        {
            Color c = LedOff;
            if (i < lit) c = i < 3 ? LedGreen : (i == 3 ? Color.Lerp(LedGreen, LedRed, 0.55f) : LedRed);
            else if (i == lit) c = over ? LedBlue : Color.Lerp(LedOff, i < 3 ? LedGreen : LedRed, 0.55f);
            _ledMats[i].color = c;
            _ledMats[i].SetColor("_EmissionColor", c == LedOff ? Color.black : c * 1.6f);
            _ledMats[i].EnableKeyword("_EMISSION");
            if (_ledMats[i].HasProperty("_BaseColor")) _ledMats[i].SetColor("_BaseColor", c);
        }
    }

    static Material MakeMat(string name, Color c, float smooth, float metal)
    {
        // 走 MaterialFactory：URP 下自动选 URP Lit，Built-in 下选 Standard
        var m = MaterialFactory.Create(c, smooth);
        m.name = name;
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
        return m;
    }

    static Transform Box(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go.transform;
    }
}
