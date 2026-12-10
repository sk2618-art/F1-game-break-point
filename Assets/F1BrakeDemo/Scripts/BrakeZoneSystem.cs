using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 刹车点系统（Demo 的玩法闭环）：
/// 从推荐速度曲线自动找弯心 → 反推刹车点 → 在赛道上立横条与数字牌 →
/// 判定玩家的刹车时机（早了 / 完美 / 晚了 / 弯心超速）并给出距离差。
/// 纯数学 + 运行时生成，不需要美术资源。
/// </summary>
public class BrakeZoneSystem : MonoBehaviour
{
    public class Zone
    {
        public int number;
        public float startMeters;    // 理想刹车点（距起点弧长）
        public float entryMeters;    // 检测窗口起点 = 刹车点前 30m
        public float apexMeters;     // 弯心
        public float targetSpeed;    // 弯心目标速度 m/s

        public GameObject marker;
        public Material bandMaterial;

        // 单圈运行状态
        public bool armed;
        public bool braked;
        public float brakeMeters;
        public float entrySpeed;
    }

    public TrackSpline track;
    public RaceHUD hud;

    readonly List<Zone> _zones = new List<Zone>();
    CarController _player;
    int _hint;

    /// <summary>所有刹车点（供动态刹车线读取 startMeters）。</summary>
    public List<Zone> Zones => _zones;

    public int Perfect { get; private set; }
    public int Early { get; private set; }
    public int Late { get; private set; }
    public int ZoneCount => _zones.Count;

    string _flashText = "";
    Color _flashColor = Color.white;
    float _flashTimer;

    public void Init(TrackSpline t, RaceHUD h)
    {
        track = t;
        hud = h;
        BuildZones();
    }

    public void SetPlayer(CarController c)
    {
        _player = c;
        _hint = 0;
    }

    public void ResetForRace()
    {
        Perfect = Early = Late = 0;
        _flashTimer = 0f;
        _flashText = "";
        ResetLap();
        PushSummary();
    }

    /// <summary>每圈清空判定状态，横条恢复白色。</summary>
    public void ResetLap()
    {
        foreach (Zone z in _zones)
        {
            z.armed = false;
            z.braked = false;
            z.brakeMeters = 0f;
            z.entrySpeed = 0f;
            if (z.bandMaterial != null) MaterialFactory.SetColor(z.bandMaterial, Color.white);
        }
    }

    // ------------------------------------------------------------------ 构建

    void BuildZones()
    {
        _zones.Clear();
        if (track == null || track.Count < 10 || track.recSpeed == null) return;

        float L = track.totalLength;
        int m = track.Count;

        // 1. 找局部速度极小值（弯心）
        var apexes = new List<int>();
        for (int i = 0; i < m; i++)
        {
            int p = (i - 1 + m) % m;
            int n = (i + 1) % m;
            if (track.recSpeed[i] < 46f &&
                track.recSpeed[i] <= track.recSpeed[p] &&
                track.recSpeed[i] <= track.recSpeed[n])
            {
                apexes.Add(i);
            }
        }

        // 2. 越慢的弯越重要，且互相至少隔 90m，最多 5 个
        apexes.Sort((a, b) => track.recSpeed[a].CompareTo(track.recSpeed[b]));
        var chosen = new List<int>();
        foreach (int a in apexes)
        {
            bool tooClose = false;
            foreach (int c in chosen)
            {
                float d = Mathf.Abs(Mathf.Repeat(track.distances[a] - track.distances[c] + L * 0.5f, L) - L * 0.5f);
                if (d < 90f) { tooClose = true; break; }
            }
            if (tooClose) continue;
            chosen.Add(a);
            if (chosen.Count >= 5) break;
        }
        chosen.Sort((a, b) => track.distances[a].CompareTo(track.distances[b]));

        // 3. 反推刹车点：从弯心往回走，直到推荐速度比弯心高 8m/s
        for (int k = 0; k < chosen.Count; k++)
        {
            int apex = chosen[k];
            float apexMeters = track.distances[apex];
            float target = track.recSpeed[apex];

            int startIdx = apex;
            for (int step = 0; step < 120; step++)
            {
                int idx = ((apex - step) % m + m) % m;
                startIdx = idx;
                if (track.recSpeed[idx] > target + 8f) break;
            } 
            float startMeters = track.distances[startIdx];
            float gap = Mathf.Repeat(apexMeters - startMeters, L);   // 刹车点到弯心的距离
            if (gap > 200f) continue;                                // 异常区间跳过
            if (gap < 18f)                                            // 至少留 18m（约 0.6s）反应距离
            {
                gap = 18f;
                startMeters = Mathf.Repeat(apexMeters - gap, L);
            }

            var z = new Zone
            {
                number = k + 1,
                apexMeters = apexMeters,
                startMeters = startMeters,
                entryMeters = Mathf.Repeat(startMeters - 30f, L),
                targetSpeed = target
            };
            CreateMarker(z, L);
            _zones.Add(z);
        }

        Debug.Log("[BrakeZone] 生成 " + _zones.Count + " 个刹车点：" +
                  string.Join(" / ", _zones.ConvertAll(x =>
                      "T" + x.number + " " + Mathf.RoundToInt(x.targetSpeed * 3.6f) + "kph").ToArray()));
    }

    void CreateMarker(Zone z, float L)
    {
        float prog = z.startMeters / L;
        Vector3 pos = track.PointAt(prog);
        Vector3 tangent = track.TangentAt(prog);
        Vector3 right = Vector3.Cross(Vector3.up, tangent).normalized;
        Quaternion rot = Quaternion.LookRotation(tangent, Vector3.up);

        var go = new GameObject("BrakeZone" + z.number);
        go.transform.SetParent(transform, false);
        go.transform.position = new Vector3(pos.x, 0.03f, pos.z);
        go.transform.rotation = rot;
        z.marker = go;

        // 横跨赛道的白条
        var band = GameObject.CreatePrimitive(PrimitiveType.Cube);
        band.name = "Band";
        band.transform.SetParent(go.transform, false);
        band.transform.localPosition = Vector3.zero;
        band.transform.localScale = new Vector3(track.roadHalfWidth * 2f, 0.02f, 0.4f);
        Object.Destroy(band.GetComponent<Collider>());
        z.bandMaterial = MaterialFactory.Create(Color.white, 0.2f);
        band.GetComponent<Renderer>().sharedMaterial = z.bandMaterial;

        // 两侧数字牌（显示弯号 + 目标速度 km/h）
        for (int side = -1; side <= 1; side += 2)
        {
            var sign = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sign.name = "Sign";
            sign.transform.SetParent(go.transform, false);
            sign.transform.localPosition = new Vector3(side * (track.roadHalfWidth + 1.0f), 1.55f, 0f);
            sign.transform.localScale = new Vector3(0.9f, 0.75f, 0.06f);
            Vector3 look = -tangent;    // 朝向驶来的车
            sign.transform.rotation = Quaternion.LookRotation(look, Vector3.up);
            Object.Destroy(sign.GetComponent<Collider>());
            sign.GetComponent<Renderer>().sharedMaterial = MaterialFactory.Create(new Color(0.06f, 0.07f, 0.09f), 0.1f);

            var txtGo = new GameObject("SignText");
            txtGo.transform.SetParent(sign.transform, false);
            txtGo.transform.localPosition = new Vector3(0f, 0f, 0.05f);
            var tm = txtGo.AddComponent<TextMesh>();
            tm.text = z.number + "\n" + Mathf.RoundToInt(z.targetSpeed * 3.6f);
            tm.fontSize = 48;
            tm.characterSize = 0.075f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = Color.white;
            Font f = GetFont();
            if (f != null)
            {
                tm.font = f;
                var mr = txtGo.GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = f.material;
            }
        }
    }

    static Font _font;

    static Font GetFont()
    {
        if (_font != null) return _font;
        string[] cjk = { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Hiragino Sans GB",
                         "Noto Sans CJK SC", "Source Han Sans SC", "Noto Sans SC", "Arial" };
        try { _font = Font.CreateDynamicFontFromOSFont(cjk, 24); } catch { }
        if (_font == null) { try { _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { } }
        if (_font == null) { try { _font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { } }
        return _font;
    }

    // ------------------------------------------------------------------ 判定

    public void Tick(float dt)
    {
        if (track == null || _player == null || hud == null) return;
        float L = track.totalLength;
        float pMeters = track.GetProgress(_player.transform.position, ref _hint) * L;

        foreach (Zone z in _zones)
        {
            float winLen = Mathf.Repeat(z.apexMeters - z.entryMeters, L);
            float rel = Mathf.Repeat(pMeters - z.entryMeters, L);
            bool inside = rel <= winLen;

            // 提前刹车（还没进检测窗口）也要记，否则会被误判成“漏刹”
            if (!z.braked && _player.playerBrake > 0.25f)
            {
                float d = SignedDelta(pMeters, z.startMeters, L);
                if (d < 0f && d > -70f)
                {
                    z.braked = true;
                    z.brakeMeters = pMeters;
                }
            }

            if (inside && !z.armed)
            {
                z.armed = true;
                z.entrySpeed = _player.Speed;
            }

            if (inside && z.armed && !z.braked && _player.playerBrake > 0.25f)
            {
                z.braked = true;
                z.brakeMeters = pMeters;
            }

            if (!inside && z.armed)
            {
                z.armed = false;
                Judge(z, pMeters);
            }
        }

        if (_flashTimer > 0f)
        {
            _flashTimer -= dt;
            hud.SetBrake(_flashText, _flashColor);
        }
        else
        {
            // 没判定时显示最近的前方刹车点
            Zone next = null;
            float best = float.MaxValue;
            foreach (Zone z in _zones)
            {
                float d = Mathf.Repeat(z.startMeters - pMeters, L);
                if (d < 220f && d < best) { best = d; next = z; }
            }
            if (next != null)
                hud.SetBrake("T" + next.number + "  刹车点 " + Mathf.RoundToInt(best) + " m   目标 " +
                             Mathf.RoundToInt(next.targetSpeed * 3.6f) + " kph",
                             new Color(0.82f, 0.86f, 0.92f, 0.9f));
            else
                hud.SetBrake("", Color.white);
        }

        PushSummary();
    }

    void Judge(Zone z, float pMeters)
    {
        Color green = new Color(0.30f, 0.92f, 0.45f);
        Color amber = new Color(0.95f, 0.82f, 0.30f);
        Color red = new Color(0.95f, 0.32f, 0.30f);

        // 弯心超速优先级最高：先看入弯速度是否带太多
        if (_player.Speed > z.targetSpeed + 3.5f)
        {
            Late++;
            MaterialFactory.SetColor(z.bandMaterial, red);
            Flash("T" + z.number + "  弯心超速 " +
                  Mathf.RoundToInt((_player.Speed - z.targetSpeed) * 3.6f) + " kph", red);
            return;
        }

        // 全程没踩刹车：入弯速度本来就够低才算完美，否则算漏刹
        if (!z.braked)
        {
            if (z.entrySpeed <= z.targetSpeed + 2f)
            {
                Perfect++;
                MaterialFactory.SetColor(z.bandMaterial, green);
                Flash("T" + z.number + "  完美（无需刹车）", green);
            }
            else
            {
                Late++;
                MaterialFactory.SetColor(z.bandMaterial, red);
                Flash("T" + z.number + "  漏刹 · 入弯 " + Mathf.RoundToInt(z.entrySpeed * 3.6f) + " kph", red);
            }
            return;
        }

        float off = SignedDelta(z.brakeMeters, z.startMeters, track.totalLength); // 正 = 晚，负 = 早
        if (off < -8f)
        {
            Early++;
            MaterialFactory.SetColor(z.bandMaterial, amber);
            Flash("T" + z.number + "  早了 " + Mathf.RoundToInt(-off) + " m", amber);
        }
        else if (off > 10f)
        {
            Late++;
            MaterialFactory.SetColor(z.bandMaterial, red);
            Flash("T" + z.number + "  晚了 " + Mathf.RoundToInt(off) + " m", red);
        }
        else
        {
            Perfect++;
            MaterialFactory.SetColor(z.bandMaterial, green);
            Flash("T" + z.number + "  完美 · 距理想 " + Mathf.RoundToInt(Mathf.Abs(off)) + " m", green);
        }
    }

    void Flash(string text, Color color)
    {
        _flashText = text;
        _flashColor = color;
        _flashTimer = 2.2f;
    }

    void PushSummary()
    {
        hud.SetBrakeSummary(ZoneCount > 0
            ? "刹车点  完美 " + Perfect + " · 早 " + Early + " · 晚 " + Late + " / 共 " + ZoneCount
            : "刹车点  未生成");
    }

    /// <summary>把 b - a 归一到 [-L/2, L/2)，正数表示 b 在 a 之后（沿赛道方向）。</summary>
    static float SignedDelta(float b, float a, float L)
    {
        float d = Mathf.Repeat(b - a + L * 0.5f, L) - L * 0.5f;
        return d;
    }
}
