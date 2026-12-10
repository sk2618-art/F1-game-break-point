using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>「赛道即数据」——一条赛道的完整配置（StreamingAssets/Tracks/*.json）。</summary>
[Serializable]
public class Vec2
{
    public float x;
    public float z;
    public Vector3 ToVector3() => new Vector3(x, 0f, z);
}

[Serializable]
public class KerbConfig
{
    public float width = 1.2f;       // 路肩宽度 m
    public float height = 0.05f;     // 路肩高度 m
    public float friction = 1.15f;   // 路肩摩擦系数
    public bool collision = true;    // 是否参与碰撞（冲出赛道判定）
}

[Serializable]
public class RunoffConfig
{
    public string level = "mid";     // high / midhigh / mid / low / verylow
    public float width = 12f;        // 缓冲区宽度 m
    public string type = "gravel";   // gravel / grass / none
}

[Serializable]
public class BarrierConfig
{
    public string style = "segmented";        // continuous / segmented
    public float damageSensitivity = 1f;      // 车损灵敏度（街道赛更高）
    public float extraDistance = 0.8f;        // 护栏相对路肩外沿距离
}

[Serializable]
public class PitNode
{
    public float progress = 0.95f;   // 0~1 环上进度
    public float range = 30f;        // 触发范围 m
}

[Serializable]
public class SpeedZone
{
    public float from;
    public float to;
    public float limitKph = 80f;
}

[Serializable]
public class PitLaneLayout
{
    public float offset = 22f;        // 维修通道相对中心线的横向偏移 m
    public int stations = 10;         // 换胎工位数量
    public float stationLength = 12f; // 单个工位长度 m
}

[Serializable]
public class RacingLineRule
{
    public float cornerOffset = 2.4f;  // 弯心内切偏移 m
    public float brakingBias = 0.9f;   // 刹车点保守系数（越小越早刹）
    public string note = "";
}

[Serializable]
public class TrackConfig
{
    public string id;
    public string trackName;       // 分站全名
    public string shortName;       // HUD 用简称
    public string country;         // 国家/地区

    // ---- 真实赛道数据（与 F1 官方口径一致，仅展示与 AI 调参用）----
    public int laps;               // 正赛圈数
    public float raceDistance;     // 正赛里程 km
    public int cornerCount;        // 弯道数
    public string cornerDirection; // 例：9右6左
    public int drsZones;           // DRS 区数量
    public string lapRecord;       // 正赛最快圈字符串
    public string lapRecordHolder;
    public int lapRecordYear;
    public string difficulty;      // 游戏内难度标签
    public string note;            // 赛道特点

    public float totalLength;      // km
    public float roadWidth = 14f;          // 标准路面宽度 m
    public float roadWidthCorner = 11f;    // 弯道局部宽度 m
    public float minWidth = 11f;           // 全赛道最窄处 m
    public float aLatAccel = 11f;          // AI 推荐速度用的允许侧向加速度 m/s²
    public float maxSpeedKph = 330f;       // 该赛道参考极速

    public KerbConfig kerb = new KerbConfig();
    public RunoffConfig runoff = new RunoffConfig();
    public BarrierConfig barrier = new BarrierConfig();

    public List<Vec2> waypoints = new List<Vec2>();     // 中心线控制点（闭环）
    public List<Vec2> gridPositions = new List<Vec2>(); // 20 个发车格坐标

    public PitNode pitEntryNode = new PitNode();
    public PitNode pitExitNode = new PitNode();
    public List<SpeedZone> speedLimitZones = new List<SpeedZone>();
    public PitLaneLayout pitLaneLayout = new PitLaneLayout();

    public List<float> cornerSpeedSuggest = new List<float>();  // 各弯参考速度 km/h
    public RacingLineRule aiRacingLine = new RacingLineRule();

    public float RoadHalfWidth => roadWidth * 0.5f;
    public float CornerHalfWidth => roadWidthCorner * 0.5f;

    /// <summary>按进度查该处限速（km/h），无强制限速返回 0。</summary>
    public float SpeedLimitAt(float progress)
    {
        for (int i = 0; i < speedLimitZones.Count; i++)
        {
            SpeedZone z = speedLimitZones[i];
            if (z.from <= z.to)
            {
                if (progress >= z.from && progress <= z.to) return z.limitKph;
            }
            else
            {
                if (progress >= z.from || progress <= z.to) return z.limitKph;
            }
        }
        return 0f;
    }
}
