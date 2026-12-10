using UnityEngine;

/// <summary>
/// 雨天唯一状态源：一个 0~1 的 wetness 串起整条链路。
///   抓地力 / 刹车效率 / AI 限速 / 路面 roughness+metallic / 天空亮度 / 雾浓度 / 水花 / 屏幕水珠
/// 另外提供「干湿车线」查表：车线上 wetness×0.6，车线外 ×1.0，边界 1.2m 平滑过渡。
/// 全是标量插值，没有贴图、没有额外 draw call。
/// </summary>
public static class WetnessSystem
{
    /// <summary>当前湿度 0（全干）~ 1（全湿）。物理与视觉都只读这一个值。</summary>
    public static float Value { get; private set; }

    /// <summary>目标湿度（由天气写入）。</summary>
    public static float Target { get; private set; }

    /// <summary>降水强度 0~1：雨停就掉到 0，但赛道会继续湿着慢慢变干。</summary>
    public static float RainIntensity { get; private set; }

    // ---- 干湿车线
    public const float LineWetness = 0.6f;     // 车线上的湿度系数
    public const float LineHalfWidth = 1.8f;   // 车线半宽（m）
    public const float LineBlend = 1.0f;       // 到车线外的过渡带（m）

    // ---- 变湿 / 变干速率：变湿快、变干慢（对应 2026 车排水量更小、赛道干得更久）
    const float WetRate = 0.085f;
    const float DryRate = 0.032f;

    public static float AiSpeedLimit => Mathf.Lerp(1f, 0.84f, Value);
    public static float BrakeEfficiency => Mathf.Lerp(1f, 0.66f, Value);

    static float _lastApplied = -1f;

    public static void Reset()
    {
        Value = 0f; Target = 0f; RainIntensity = 0f;
        Apply(true);
    }

    /// <summary>天气切换：instant=true 直接到位（开赛/重开），否则按 WetRate/DryRate 渐变。</summary>
    public static void SetWeather(Weather w, bool instant = false)
    {
        Target = w == Weather.Rain ? 1f : (w == Weather.Cloudy ? 0.20f : 0f);
        if (instant)
        {
            Value = Target;
            RainIntensity = 0f;      // 雨天不再有"从天上落下来的雨"，只有湿赛道
            Apply(true);
        }
    }

    public static void Tick(float dt)
    {
        if (dt <= 0f) return;
        float rate = Target > Value ? WetRate : DryRate;
        Value = Mathf.MoveTowards(Value, Target, rate * dt);

        // 细雨：只在"雨天且赛道已经开始湿"时出现，随 Value 渐渐下起来（不是一开场就泼）
        RainIntensity = Target >= 0.9f ? Mathf.Clamp01((Value - 0.42f) / 0.45f) : 0f;

        Apply(false);
        RoosterTail.TickAll(dt);
    }

    static void Apply(bool force)
    {
        if (!force && Mathf.Abs(Value - _lastApplied) < 0.002f) return;
        _lastApplied = Value;
        TrackBuilder.SetWet(Value);
        GameEnvironment.ApplyWetness(Value);
    }

    // ------------------------------------------------------------------ 查表

    /// <summary>某个横向位置（m，右为正）的局部湿度：车线上 0.6，车线外 1.0。</summary>
    public static float TrackWetAt(float lateral)
    {
        if (Value <= 0.001f) return 0f;
        float d = Mathf.Abs(lateral);
        float onLine = 1f - Mathf.Clamp01((d - LineHalfWidth) / LineBlend);
        float mul = Mathf.Lerp(1f, LineWetness, onLine);
        return Mathf.Clamp01(Value * mul);
    }

    /// <summary>轮胎 × 湿度 → 抓地系数（干地基准与全湿基准之间线性插值）。</summary>
    public static float GripFor(TyreCompound c, float wet)
    {
        TyreSpec spec = RaceConfig.TyreSpecs[(int)c];
        bool slick = c == TyreCompound.Soft || c == TyreCompound.Medium || c == TyreCompound.Hard;
        float dryMul = slick ? 1.00f : (c == TyreCompound.Inter ? 0.78f : 0.70f);
        float wetMul = slick ? 0.62f : (c == TyreCompound.Inter ? 0.98f : 1.00f);
        return spec.grip * Mathf.Lerp(dryMul, wetMul, Mathf.Clamp01(wet));
    }
}
