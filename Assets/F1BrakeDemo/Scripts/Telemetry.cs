using System.IO;
using UnityEngine;

/// <summary>
/// 手感标定遥测（对应"2-手感标定"）：
/// 记录每圈路肩进出速度、各类路肩耗时、撞墙冲击速度、轮胎磨损与刹车点判定，
/// 追加写入 persistentDataPath/f1_brake_telemetry.csv，同时在 Console 打一行摘要。
/// 跑 20 圈后把这个 CSV 发回来，就能按真实数据反推 0.97 / 0.88 / 0.86 / 0.74 这些系数。
/// </summary>
public class Telemetry : MonoBehaviour
{
    public CarController player;
    public BrakeZoneSystem zones;

    public int KerbEntries { get; private set; }
    public int WallHits { get; private set; }
    public float MaxImpact { get; private set; }
    public string LastLapLine { get; private set; } = "";
    public string CsvPath { get; private set; } = "";

    SurfaceType _lastSurface = SurfaceType.Road;
    float _kerbEnterTime;
    float _kerbEnterSpeed;
    SurfaceType _kerbTier = SurfaceType.Road;
    int _lastDamage;
    int _hint;
    int _lap = 1;
    bool _ready;

    public void Init(CarController p, BrakeZoneSystem bz)
    {
        player = p;
        zones = bz;
        CsvPath = Path.Combine(Application.persistentDataPath, "f1_brake_telemetry.csv");
        _lastSurface = p != null ? p.Surface : SurfaceType.Road;
        _lastDamage = p != null ? p.DamageLevel : 0;
        _ready = true;
        if (!File.Exists(CsvPath))
            WriteRaw("lap,type,tier,speed_in_ms,speed_out_ms,seconds,impact_ms,note");
        Debug.Log("[Telemetry] CSV → " + CsvPath);
    }

    public void ResetRun()
    {
        KerbEntries = WallHits = 0;
        MaxImpact = 0f;
        LastLapLine = "";
    }

    public void Tick(float dt)
    {
        if (!_ready || player == null) return;

        // ---------- 路肩：Road/Grass → Kerb 记进入；Kerb → 非 Kerb 记结果
        SurfaceType s = player.Surface;
        bool wasKerb = _lastSurface == SurfaceType.KerbLow || _lastSurface == SurfaceType.KerbHigh || _lastSurface == SurfaceType.Sausage;
        bool isKerb = s == SurfaceType.KerbLow || s == SurfaceType.KerbHigh || s == SurfaceType.Sausage;

        if (!wasKerb && isKerb)
        {
            _kerbEnterTime = Time.time;
            _kerbEnterSpeed = player.Speed;
            _kerbTier = s;
            KerbEntries++;
        }
        else if (wasKerb && isKerb)
        {
            _kerbTier = s;      // 档位之间切换，保留进入速度与时间
        }
        else if (wasKerb && !isKerb)
        {
            float dur = Time.time - _kerbEnterTime;
            float drop = _kerbEnterSpeed - player.Speed;
            if (dur > 0.12f && (drop > 0.8f || _kerbTier == SurfaceType.Sausage))
            {
                WriteRow("kerb", TierName(_kerbTier), _kerbEnterSpeed, player.Speed, dur, 0f,
                         "drop=" + drop.ToString("0.0"));
            }
        }
        _lastSurface = s;

        // ---------- 车损增加 = 一次撞击（撞墙 / 香肠路肩顶底盘）
        int dmg = player.DamageLevel;
        if (dmg > _lastDamage)
        {
            float impact = player.LastImpactSpeed;
            WallHits++;
            if (impact > MaxImpact) MaxImpact = impact;
            string kind = s == SurfaceType.Sausage ? "sausage" : s == SurfaceType.Grass ? "offtrack" : "wall";
            WriteRow("impact", kind, player.Speed, player.Speed, 0f, impact, "dmg=" + dmg);
        }
        _lastDamage = dmg;
    }

    public void OnLap(int lap, float lapTime)
    {
        _lap = lap;
        float wear = player != null ? player.TyreWear : 0f;
        float temp = player != null ? player.TyreTemp : 0f;
        int dmg = player != null ? player.DamageLevel : 0;
        string z = zones != null ? ("P" + zones.Perfect + "/E" + zones.Early + "/L" + zones.Late) : "-";
        LastLapLine = "LAP " + lap + "  " + RaceHUD.Format(lapTime) +
                      " | 路肩 " + KerbEntries + " 次 | 撞击 " + WallHits +
                      " | 胎温 " + Mathf.RoundToInt(temp) + "°C 磨损 " + Mathf.RoundToInt(wear) + "%" +
                      " | 车损 " + dmg + " | 刹车点 " + z;
        WriteRow("lap", "lap" + lap, 0f, 0f, lapTime, 0f,
                 "wear=" + Mathf.RoundToInt(wear) + ";temp=" + Mathf.RoundToInt(temp) +
                 ";dmg=" + dmg + ";zones=" + z);
        Debug.Log("[Telemetry] " + LastLapLine);
        _lap = lap + 1;
    }

    public void OnFinish()
    {
        Debug.Log("[Telemetry] 全场：路肩 " + KerbEntries + " 次，撞击 " + WallHits +
                  " 次，最大冲击 " + MaxImpact.ToString("0.0") + " m/s，CSV: " + CsvPath);
    }

    static string TierName(SurfaceType t)
    {
        switch (t)
        {
            case SurfaceType.KerbLow: return "L";
            case SurfaceType.KerbHigh: return "H";
            case SurfaceType.Sausage: return "S";
            default: return "?";
        }
    }

    void WriteRow(string type, string tier, float vin, float vout, float seconds, float impact, string note)
    {
        string line = string.Format("{0},{1},{2},{3},{4},{5},{6},{7}",
            _lap, type, tier, vin.ToString("0.0"), vout.ToString("0.0"), seconds.ToString("0.000"),
            impact.ToString("0.0"), note);
        WriteRaw(line);
    }

    void WriteRaw(string line)
    {
        try
        {
            File.AppendAllText(CsvPath, line + "\n");
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[Telemetry] 写 CSV 失败：" + e.Message);
        }
    }
}
