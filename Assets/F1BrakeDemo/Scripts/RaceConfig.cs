using UnityEngine;

public enum Weather { Sunny, Cloudy, Rain }
public enum TyreCompound { Soft, Medium, Hard, Inter, Wet }
public enum RaceMode { Race, TimeTrial }
public enum TimeOfDay { Noon, Dusk, Night }
public enum DrivingMode { Rookie, Pro }

public struct TyreSpec
{
    public string name;
    public string shortName;
    public Color color;
    public float grip;      // 干地基准抓地
    public float wearRate;  // 磨损速度
}

/// <summary>一场比赛的全局设置（天气/轮胎/模式/时段/圈数），由开始面板写入，HUD 与物理读取。</summary>
public static class RaceConfig
{
    public static Weather Weather = Weather.Sunny;
    public static bool WeatherManual = false;              // 首页手动选过天气后，开跑不再随机
    public static Weather ManualWeather = Weather.Sunny;
    public static TyreCompound Compound = TyreCompound.Medium;
    public static RaceMode Mode = RaceMode.Race;
    public static TimeOfDay TimeOfDay = TimeOfDay.Noon;
    public static int Laps = 5;

    // ---- 调校（阶段 4）：差速锁 / 前后刹车比 / 驾驶模式
    public static float DiffLock = 50f;        // 0~100 %
    public static float BrakeBias = 0.56f;     // 前刹车比例 0.50~0.66
    public static DrivingMode Driving = DrivingMode.Pro;

    public static bool Rookie => Driving == DrivingMode.Rookie;
    public static string DrivingName => Rookie ? "新手模式" : "专业模式";

    /// <summary>换胎完成（1.3s）：这里只做记账，抓地由 GripFor 实时读取当前配方。</summary>
    public static void OnPitStopComplete()
    {
        Debug.Log("[Pit] 换胎完成 · 当前配方 " + Tyre.name);
    }

    public static readonly TyreSpec[] TyreSpecs =
    {
        new TyreSpec { name = "软胎", shortName = "S", color = new Color(0.90f, 0.13f, 0.14f), grip = 1.06f, wearRate = 1.7f },
        new TyreSpec { name = "中性胎", shortName = "M", color = new Color(0.94f, 0.80f, 0.18f), grip = 1.00f, wearRate = 1.0f },
        new TyreSpec { name = "硬胎", shortName = "H", color = new Color(0.88f, 0.89f, 0.9f), grip = 0.95f, wearRate = 0.6f },
        new TyreSpec { name = "半雨胎", shortName = "I", color = new Color(0.25f, 0.85f, 0.35f), grip = 0.95f, wearRate = 1.2f },
        new TyreSpec { name = "全雨胎", shortName = "W", color = new Color(0.25f, 0.55f, 0.95f), grip = 0.92f, wearRate = 1.0f }
    };

    public static TyreSpec Tyre => TyreSpecs[(int)Compound];

    /// <summary>天气 × 轮胎的抓地系数。</summary>
    public static float GripFor(TyreCompound c, Weather w)
    {
        float g = TyreSpecs[(int)c].grip;
        bool slick = c == TyreCompound.Soft || c == TyreCompound.Medium || c == TyreCompound.Hard;
        if (w == Weather.Rain)
        {
            if (slick) return g * 0.62f;
            if (c == TyreCompound.Inter) return g * 0.98f;
            return g;
        }
        if (c == TyreCompound.Inter) return g * 0.78f;
        if (c == TyreCompound.Wet) return g * 0.70f;
        return g;
    }

    public static Weather RollWeather()
    {
        // 晴天 60% / 阴天 20% / 雨天 20%（雨天＝赛道全湿，但天上不下雨）
        int r = Random.Range(0, 10);
        if (r < 6) return Weather.Sunny;
        if (r < 8) return Weather.Cloudy;
        return Weather.Rain;
    }

    public static TimeOfDay RollTimeOfDay()
    {
        int r = Random.Range(0, 10);
        if (r < 5) return TimeOfDay.Noon;
        if (r < 8) return TimeOfDay.Dusk;
        return TimeOfDay.Night;
    }

    public static TyreCompound AutoTyre()
    {
        return Weather == Weather.Rain ? TyreCompound.Wet : TyreCompound.Medium;
    }

    public static string WeatherName
    {
        get
        {
            if (Weather == Weather.Sunny) return "天气：晴天";
            if (Weather == Weather.Cloudy) return "天气：阴天";
            return "天气：雨天";
        }
    }

    public static string TimeName
    {
        get
        {
            if (TimeOfDay == TimeOfDay.Noon) return "正午";
            if (TimeOfDay == TimeOfDay.Dusk) return "黄昏";
            return "夜战";
        }
    }
}
