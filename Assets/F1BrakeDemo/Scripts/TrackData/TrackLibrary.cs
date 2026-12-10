using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// 通用赛道加载器：启动时从 StreamingAssets/Tracks/*.json 读取全部赛道配置，之后按 id 取用。
/// 8 条赛道共用同一份读取 / 校验 / 排序逻辑，新增赛道 = 加一份 JSON，不改任何游戏逻辑或 AI 代码。
/// </summary>
public static class TrackLibrary
{
    /// <summary>固定展示顺序（也决定开始面板 ◀▶ 的顺序）。</summary>
    static readonly string[] Order =
    {
        "bahrain", "melbourne", "shanghai", "silverstone",
        "monza", "monaco", "singapore", "baku"
    };

    static List<TrackConfig> _all;
    static int _selected;

    public static List<TrackConfig> All
    {
        get
        {
            if (_all == null) Load();
            return _all;
        }
    }

    public static int Count => All.Count;
    public static bool IsLoaded => _all != null && _all.Count > 0;

    public static TrackConfig Selected
    {
        get
        {
            if (!IsLoaded) return null;
            return All[Mathf.Clamp(_selected, 0, All.Count - 1)];
        }
    }

    public static int SelectedIndex
    {
        get => _selected;
        set
        {
            if (!IsLoaded) return;
            _selected = (value % All.Count + All.Count) % All.Count;
            Debug.Log("[TrackLibrary] 选中 " + All[_selected].shortName + "（" + All[_selected].id + "）");
        }
    }

    public static string SelectedName => IsLoaded ? All[_selected].trackName : "默认程序化赛道";

    public static void Next() => SelectedIndex = _selected + 1;
    public static void Prev() => SelectedIndex = _selected - 1;

    /// <summary>按 id 取赛道（找不到返回 null）。这是唯一的加载入口。</summary>
    public static TrackConfig GetById(string id)
    {
        List<TrackConfig> all = All;
        for (int i = 0; i < all.Count; i++)
            if (all[i].id == id) return all[i];
        return null;
    }

    public static void SelectById(string id)
    {
        List<TrackConfig> all = All;
        for (int i = 0; i < all.Count; i++)
            if (all[i].id == id) { SelectedIndex = i; return; }
        Debug.LogWarning("[TrackLibrary] 没有这条赛道：" + id);
    }

    /// <summary>强制重新读盘（调试 / 热更新赛道数据时用）。</summary>
    public static void Reload()
    {
        _all = null;
        Load();
    }

    public static void Load()
    {
        _all = new List<TrackConfig>();
        string dir = Path.Combine(Application.streamingAssetsPath, "Tracks");
        if (!Directory.Exists(dir))
        {
            Debug.LogWarning("[TrackLibrary] 目录不存在：" + dir);
            return;
        }

        string[] files = Directory.GetFiles(dir, "*.json");
        var map = new Dictionary<string, TrackConfig>();
        foreach (string f in files)
        {
            if (f.EndsWith(".json.meta")) continue;
            TrackConfig c = Parse(f);
            if (c == null) continue;
            map[c.id] = c;
        }

        // 1) 先按固定顺序排，2) 其余（新增的 JSON）按 id 字母序追加
        for (int i = 0; i < Order.Length; i++)
            if (map.TryGetValue(Order[i], out TrackConfig tc)) _all.Add(tc);
        var rest = new List<TrackConfig>();
        foreach (var kv in map)
            if (System.Array.IndexOf(Order, kv.Key) < 0) rest.Add(kv.Value);
        rest.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
        _all.AddRange(rest);

        Debug.Log("[TrackLibrary] 载入赛道 " + _all.Count + " 条：" + string.Join(" / ", _all.ConvertAll(t => t.shortName + "(" + t.totalLength + "km)").ToArray()));
    }

    static TrackConfig Parse(string path)
    {
        try
        {
            TrackConfig c = JsonUtility.FromJson<TrackConfig>(File.ReadAllText(path));
            if (c == null || c.waypoints == null || c.waypoints.Count < 8)
            {
                Debug.LogWarning("[TrackLibrary] 配置无效，跳过：" + path);
                return null;
            }
            if (string.IsNullOrEmpty(c.id)) c.id = Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrEmpty(c.shortName)) c.shortName = c.id;
            if (c.roadWidth <= 1f) c.roadWidth = 14f;
            if (c.roadWidthCorner <= 1f) c.roadWidthCorner = c.roadWidth * 0.8f;
            if (c.aLatAccel <= 1f) c.aLatAccel = 11f;
            if (c.maxSpeedKph <= 10f) c.maxSpeedKph = 330f;
            return c;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[TrackLibrary] 解析失败 " + path + " : " + e.Message);
            return null;
        }
    }
}
