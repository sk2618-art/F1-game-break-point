using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// iPhone 竖屏虚拟踏板：左侧刹车、右侧油门，均为不锈钢银色镂空半透明踏板。
/// 线性行程：按住时 0→1 按 pressTime 匀速增长，松开 1→0 按 releaseTime 回落，
/// 值直接写进油门/刹车（不做上限突变），有键盘 W/S 兜底便于桌面调试。
/// </summary>
public class PedalUI : MonoBehaviour
{
    public static PedalUI Instance { get; private set; }

    public float throttle;
    public float brake;

    PedalButton _throttleBtn;
    PedalButton _brakeBtn;
    static Sprite _pedalSprite;

    public static PedalUI Build(Transform canvas, float pressTime = 0.42f, float releaseTime = 0.28f)
    {
        var go = new GameObject("Pedals", typeof(RectTransform));
        go.transform.SetParent(canvas, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var ui = go.AddComponent<PedalUI>();
        Instance = ui;
        ui._brakeBtn = ui.CreatePedal(rt, "BrakePedal", false, pressTime, releaseTime);
        ui._throttleBtn = ui.CreatePedal(rt, "ThrottlePedal", true, pressTime, releaseTime);
        return ui;
    }

    PedalButton CreatePedal(RectTransform parent, string name, bool isRight, float pressTime, float releaseTime)
    {
        var root = new GameObject(name, typeof(RectTransform));
        root.transform.SetParent(parent, false);
        var rrt = (RectTransform)root.transform;
        rrt.anchorMin = isRight ? new Vector2(1f, 0f) : new Vector2(0f, 0f);
        rrt.anchorMax = isRight ? new Vector2(1f, 0f) : new Vector2(0f, 0f);
        rrt.pivot = isRight ? new Vector2(1f, 0f) : new Vector2(0f, 0f);
        rrt.sizeDelta = new Vector2(312f, 418f);
        rrt.anchoredPosition = new Vector2(isRight ? -22f : 22f, 28f);

        // 踏板本体（会随按压下移）
        var body = new GameObject("Body", typeof(RectTransform));
        body.transform.SetParent(root.transform, false);
        var brt = (RectTransform)body.transform;
        brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
        brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;

        var img = body.AddComponent<Image>();
        img.sprite = PedalSprite();
        img.type = Image.Type.Simple;
        img.color = new Color(0.93f, 0.96f, 1f, 0.62f);
        img.raycastTarget = true;

        // 行程填充（从底部升起，线性可视化）
        var fillGo = new GameObject("Fill", typeof(RectTransform));
        fillGo.transform.SetParent(body.transform, false);
        var frt = (RectTransform)fillGo.transform;
        frt.anchorMin = new Vector2(0.5f, 0f);
        frt.anchorMax = new Vector2(0.5f, 0f);
        frt.pivot = new Vector2(0.5f, 0f);
        frt.sizeDelta = new Vector2(226f, 340f);
        frt.anchoredPosition = new Vector2(0f, 34f);
        var fillImg = fillGo.AddComponent<Image>();
        fillImg.sprite = White();
        fillImg.color = isRight ? new Color(0.18f, 0.98f, 0.48f, 0.26f)
                                : new Color(1f, 0.24f, 0.18f, 0.30f);
        fillImg.type = Image.Type.Filled;
        fillImg.fillMethod = Image.FillMethod.Vertical;
        fillImg.fillOrigin = (int)Image.OriginVertical.Bottom;
        fillImg.fillAmount = 0f;
        fillImg.raycastTarget = false;

        // 标签
        var label = MakeText(body.transform, "Label", isRight ? "油门  THROTTLE" : "刹车  BRAKE", 22,
            new Color(1f, 1f, 1f, 0.95f));
        var lrt = label.rectTransform;
        lrt.anchorMin = new Vector2(0.5f, 1f); lrt.anchorMax = new Vector2(0.5f, 1f);
        lrt.pivot = new Vector2(0.5f, 1f);
        lrt.sizeDelta = new Vector2(300f, 32f);
        lrt.anchoredPosition = new Vector2(0f, -22f);

        var val = MakeText(body.transform, "Value", "0%", 22, new Color(0.9f, 0.93f, 0.97f, 0.95f));
        var vrt = val.rectTransform;
        vrt.anchorMin = new Vector2(0.5f, 0f); vrt.anchorMax = new Vector2(0.5f, 0f);
        vrt.pivot = new Vector2(0.5f, 0f);
        vrt.sizeDelta = new Vector2(200f, 30f);
        vrt.anchoredPosition = new Vector2(0f, 44f);

        var btn = root.AddComponent<PedalButton>();
        btn.pressTime = pressTime;
        btn.releaseTime = releaseTime;
        btn.body = brt;
        btn.fill = fillImg;
        btn.valueText = val;
        btn.tint = body.GetComponent<Image>();
        btn.isRight = isRight;
        return btn;
    }

    void Update()
    {
        bool keyW = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow);
        bool keyS = Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow);
        float kt = keyW ? 1f : 0f;
        float kb = keyS ? 1f : 0f;

        throttle = Mathf.Max(_throttleBtn != null ? _throttleBtn.Value : 0f, kt);
        brake = Mathf.Max(_brakeBtn != null ? _brakeBtn.Value : 0f, kb);
    }

    // ---------------------------------------------------------------- 工具

    static Text MakeText(Transform parent, string name, string content, int size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.text = content;
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    static Sprite _white;
    static Sprite White()
    {
        if (_white != null) return _white;
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        var px = new Color[16];
        for (int i = 0; i < 16; i++) px[i] = Color.white;
        tex.SetPixels(px); tex.Apply();
        _white = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
        return _white;
    }

    /// <summary>不锈钢银色镂空半透明踏板贴图（圆角矩形 + 网格圆孔 + 金属斜向高光）。</summary>
    public static Sprite PedalSprite()
    {
        if (_pedalSprite != null) return _pedalSprite;

        const int W = 384, H = 512;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        var px = new Color32[W * H];

        float halfW = W * 0.5f, halfH = H * 0.5f;
        float bx = halfW - 14f, by = halfH - 14f, r = 70f;
        float holeR = 16f, gap = 52f;
        float holeR2 = holeR * holeR;

        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                float px0 = x - halfW, py0 = y - halfH;
                float d = SdRoundRect(px0, py0, bx, by, r);

                if (d > 0f) { px[y * W + x] = new Color32(0, 0, 0, 0); continue; }

                // 圆孔
                float lx = Mathf.Repeat(x, gap) - gap * 0.5f;
                float ly = Mathf.Repeat(y, gap) - gap * 0.5f;
                bool inHole = (lx * lx + ly * ly) < holeR2 && Mathf.Abs(px0) < bx - 46f && Mathf.Abs(py0) < by - 52f;
                if (inHole) { px[y * W + x] = new Color32(0, 0, 0, 0); continue; }

                // 斜向金属高光：左上亮、右下暗，边缘再提亮
                float t = (px0 / W + py0 / H) * 0.5f + 0.5f;
                float metal = Mathf.Lerp(0.40f, 0.97f, Mathf.Clamp01(t));
                float edge = Mathf.Clamp01(1f + d / 26f);                 // 靠近边缘 1 → 内部 0
                float rim = Mathf.Lerp(0f, 0.22f, edge);
                float v = Mathf.Clamp01(metal + rim);

                // 细横向拉丝
                float brush = 0.03f * Mathf.Sin(y * 1.7f);
                v = Mathf.Clamp01(v + brush);

                var c = new Color(v * 0.98f, v * 0.99f, v, 0.56f);
                if (edge > 0.86f) { c = new Color(Mathf.Min(1f, v * 1.12f), Mathf.Min(1f, v * 1.13f), Mathf.Min(1f, v * 1.15f), 0.86f); }  // 边框更亮更实
                px[y * W + x] = c;
            }
        }

        tex.SetPixels32(px);
        tex.Apply();
        _pedalSprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        return _pedalSprite;
    }

    static float SdRoundRect(float x, float y, float bx, float by, float r)
    {
        float qx = Mathf.Abs(x) - bx + r;
        float qy = Mathf.Abs(y) - by + r;
        float ax = Mathf.Max(qx, 0f), ay = Mathf.Max(qy, 0f);
        return Mathf.Min(Mathf.Max(qx, qy), 0f) + Mathf.Sqrt(ax * ax + ay * ay) - r;
    }
}

/// <summary>单个踏板：按下 0→1 线性增长，松开回落；视觉上下压 + 填充条。</summary>
public class PedalButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    public float pressTime = 0.42f;
    public float releaseTime = 0.28f;
    public RectTransform body;
    public Image fill;
    public Image tint;
    public Text valueText;
    public bool isRight;

    public float Value { get; private set; }
    public bool Pressed { get; private set; }

    Vector2 _home;
    bool _homeCached;

    void Start() { Cache(); }

    void Cache()
    {
        if (_homeCached || body == null) return;
        _home = body.offsetMin;   // 用 offset 平移更稳（body 是拉伸的）
        _homeCached = true;
        _home = Vector2.zero;
    }

    void Update()
    {
        if (!_homeCached) Cache();
        float rate = Pressed ? 1f / Mathf.Max(0.05f, pressTime) : -1f / Mathf.Max(0.05f, releaseTime);
        Value = Mathf.Clamp01(Value + rate * Time.deltaTime);

        if (fill != null) fill.fillAmount = Value;
        if (body != null)
        {
            body.offsetMin = new Vector2(0f, -Value * 16f);
            body.offsetMax = new Vector2(0f, -Value * 16f);
        }
        if (tint != null)
            tint.color = Color.Lerp(new Color(0.93f, 0.96f, 1f, 0.62f), new Color(1f, 1f, 1f, 0.82f), Value);
        if (valueText != null) valueText.text = Mathf.RoundToInt(Value * 100f) + "%";
    }

    public void OnPointerDown(PointerEventData e) { Pressed = true; }
    public void OnPointerUp(PointerEventData e) { Pressed = false; }
    public void OnPointerExit(PointerEventData e) { Pressed = false; }
}
