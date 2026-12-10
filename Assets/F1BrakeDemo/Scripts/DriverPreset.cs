using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 单个车手预设：车辆性能(pace) + 驾驶风格乘数。
/// 数值来源见《F1-2026车手参数与F1-25对标清单》，属于可调设计值，不是车队真实调校。
/// </summary>
[System.Serializable]
public class DriverPreset
{
    public string displayName;   // "Kimi Antonelli"
    public string shortName;     // "ANT"
    public string teamName;      // "Mercedes"
    public int teamId;
    public int number;
    public Color teamColor;
    public bool isReserve;

    public float pace = 1f;          // 车性能（极速/加速系数）
    public float brakeGain = 1f;     // 刹车力度
    public float lookAheadGain = 1f; // 前瞻距离（越小越贴弯）
    public float turnGain = 1f;      // 转向角速度
    public float kerbMul = 1f;       // 路肩敏感度，>1 更怕路肩
    public float aggression = 1f;    // 攻防/贴线
    public float composure = 1f;     // 稳定性（低 = 偶发失误）
    public float startReaction = 1f; // 起步连点效率
}

/// <summary>2026 赛季 25 位出场车手的预设库 + 队友配对。</summary>
public static class DriverDatabase
{
    // 0 Mercedes / 1 Ferrari / 2 McLaren / 3 Red Bull / 4 Racing Bulls / 5 Alpine
    // 6 Haas / 7 Audi / 8 Williams / 9 Aston Martin / 10 Cadillac
    static readonly Color[] TeamColors =
    {
        new Color(0.00f, 0.80f, 0.73f), // Silver Arc 青绿
        new Color(0.86f, 0.02f, 0.02f), // Rossa 红
        new Color(1.00f, 0.50f, 0.00f), // McLaren papaya
        new Color(0.13f, 0.20f, 0.48f), // Corvus 深蓝
        new Color(0.38f, 0.56f, 0.95f), // Skyline 亮蓝
        new Color(0.00f, 0.53f, 1.00f), // Alpine 蓝
        new Color(0.72f, 0.73f, 0.74f), // Haas 灰
        new Color(0.80f, 0.80f, 0.82f), // Audi 钛银
        new Color(0.00f, 0.38f, 1.00f), // Williams 蓝
        new Color(0.00f, 0.42f, 0.36f), // Emerald 英绿
        new Color(0.76f, 0.62f, 0.38f)  // Nova 金
    };

    public static readonly List<DriverPreset> All = new List<DriverPreset>
    {
        // ------------------------- Silver Arc
        P("Kai Merrow", "MER", "Silver Arc", 0, 11, 0, 1.000f, 1.13f, 0.93f, 1.02f, 0.92f, 0.95f, 0.95f, 1.05f),
        P("Leo Varga", "VAR", "Silver Arc", 0, 12, 1, 1.000f, 1.08f, 0.97f, 1.00f, 0.88f, 0.90f, 0.92f, 1.00f),
        // ------------------------- Rossa
        P("Enzo Barile", "BAR", "Rossa", 1, 7, 2, 0.992f, 1.10f, 0.95f, 1.00f, 0.88f, 0.92f, 0.98f, 1.00f),
        P("Matteo Rinaldi", "RIN", "Rossa", 1, 8, 3, 0.992f, 1.12f, 0.92f, 1.06f, 0.90f, 0.95f, 0.88f, 1.00f),
        // ------------------------- Solaris
        P("Dario Kent", "KEN", "Solaris", 2, 3, 4, 0.988f, 1.02f, 1.06f, 0.98f, 0.85f, 0.90f, 0.95f, 0.95f),
        P("Milo Reyes", "REY", "Solaris", 2, 4, 5, 0.988f, 1.00f, 1.08f, 0.97f, 0.85f, 0.88f, 1.05f, 0.95f),
        // ------------------------- Corvus
        P("Viktor Hale", "HAL", "Corvus", 3, 1, 6, 0.987f, 1.15f, 0.90f, 1.05f, 0.90f, 1.00f, 1.00f, 1.00f),
        P("Soren Dahl", "DAH", "Corvus", 3, 2, 7, 0.987f, 1.05f, 0.98f, 1.02f, 0.95f, 0.95f, 0.88f, 0.95f),
        // ------------------------- Skyline
        P("Lyam Foster", "FOS", "Skyline", 4, 31, 8, 0.968f, 1.02f, 1.03f, 1.00f, 0.90f, 0.95f, 0.95f, 0.95f),
        P("Ari Kondo", "KON", "Skyline", 4, 32, 9, 0.968f, 1.06f, 0.95f, 1.05f, 1.10f, 0.95f, 0.82f, 0.90f),
        P("Ion Petrov", "PET", "Skyline", 4, 33, 10, 0.968f, 1.05f, 0.98f, 1.04f, 1.04f, 0.95f, 0.88f, 0.95f, true),
        // ------------------------- Glacier
        P("Pierre Vasseur", "VAS", "Glacier", 5, 21, 11, 0.962f, 1.03f, 1.02f, 1.00f, 0.90f, 0.90f, 0.95f, 1.00f),
        P("Nico Marchal", "NMC", "Glacier", 5, 22, 12, 0.962f, 1.08f, 0.94f, 1.03f, 1.05f, 1.00f, 0.85f, 0.95f),
        // ------------------------- Northwind
        P("Erik Sand", "SAN", "Northwind", 6, 77, 13, 0.956f, 1.04f, 1.00f, 1.01f, 0.95f, 0.98f, 0.90f, 0.95f),
        P("Owen Pike", "PIK", "Northwind", 6, 78, 14, 0.956f, 1.00f, 1.04f, 0.99f, 0.90f, 0.90f, 0.95f, 0.95f),
        P("Rui Matos", "MAT", "Northwind", 6, 79, 15, 0.956f, 0.98f, 1.06f, 0.98f, 0.90f, 0.85f, 0.95f, 0.95f, true),
        P("Taro Ishii", "ISH", "Northwind", 6, 80, 16, 0.956f, 1.00f, 1.00f, 1.02f, 1.10f, 0.90f, 0.85f, 0.90f, true),
        // ------------------------- Titan
        P("Johan Kruger", "KRU", "Titan", 7, 27, 17, 0.955f, 0.96f, 1.12f, 0.97f, 0.85f, 0.85f, 1.00f, 0.95f),
        P("Felix Braun", "BRA", "Titan", 7, 28, 18, 0.955f, 1.00f, 1.06f, 0.98f, 0.85f, 0.88f, 0.95f, 0.95f),
        // ------------------------- Azure
        P("Callum Reid", "REI", "Azure", 8, 23, 19, 0.951f, 0.98f, 1.08f, 0.98f, 0.85f, 0.85f, 1.00f, 0.95f),
        P("Tomas Vega", "VEG", "Azure", 8, 24, 20, 0.951f, 0.98f, 1.10f, 0.97f, 0.82f, 0.88f, 1.02f, 0.95f),
        // ------------------------- Emerald
        P("Rafael Costa", "COS", "Emerald", 9, 14, 21, 0.946f, 0.95f, 1.15f, 0.96f, 0.80f, 0.85f, 1.08f, 1.00f),
        P("Dean Whitlock", "WHI", "Emerald", 9, 15, 22, 0.946f, 1.02f, 1.00f, 1.02f, 1.10f, 0.90f, 0.78f, 0.90f),
        // ------------------------- Nova
        P("Bruno Salvatore", "SAL", "Nova", 10, 9, 23, 0.942f, 1.02f, 1.03f, 0.99f, 0.88f, 0.85f, 0.95f, 1.00f),
        P("Marco Ferreira", "FER", "Nova", 10, 10, 24, 0.942f, 0.98f, 1.08f, 0.98f, 0.85f, 0.90f, 0.95f, 0.95f),
    };

    static DriverPreset P(string name, string shortCode, string team, int teamId, int number, int colorIndex,
                          float pace, float brake, float look, float turn, float kerb, float agg, float comp, float start,
                          bool reserve = false)
    {
        return new DriverPreset
        {
            displayName = name,
            shortName = shortCode,
            teamName = team,
            teamId = teamId,
            number = number,
            teamColor = TeamColors[teamId],
            isReserve = reserve,
            pace = pace,
            brakeGain = brake,
            lookAheadGain = look,
            turnGain = turn,
            kerbMul = kerb,
            aggression = agg,
            composure = comp,
            startReaction = start
        };
    }

    /// <summary>找同队队友（替补则取队内正式车手），用作 AI 对手。</summary>
    public static DriverPreset TeammateOf(DriverPreset driver)
    {
        if (driver == null) return null;
        DriverPreset fallback = null;
        foreach (DriverPreset p in All)
        {
            if (p.teamId != driver.teamId || p.number == driver.number) continue;
            if (!p.isReserve) return p;
            if (fallback == null) fallback = p;
        }
        return fallback;
    }

    public static DriverPreset DefaultPlayer()
    {
        return All[0]; // Kimi Antonelli
    }
}
