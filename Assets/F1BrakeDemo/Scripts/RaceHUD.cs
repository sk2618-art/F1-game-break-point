using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// P0-2 HUD：位置塔（左）、分段计时（右上）、档位/速度/ERS/DRS（右下）、轮胎四宫格（左下）、
/// 提示与结算面板。节点由 DemoBootstrap 按 1920×1080 参考分辨率生成，这里只负责刷新数据。
/// </summary>
public class RaceHUD : MonoBehaviour
{
    [Header("顶部")]
    public Text modeText;
    public Text messageText;

    [Header("左侧")]
    public Text posTowerText;
    public Text lapText;
    public Text brakeSummaryText;

    [Header("分段计时（右上）")]
    public Text sectorS1Text;
    public Text sectorS2Text;
    public Text sectorS3Text;
    public Text currentTimeText;
    public Text bestTimeText;
    public Text fastestTimeText;
    public Text deltaTimeText;

    [Header("右下")]
    public Text gearText;
    public Text speedText;
    public Image ersBar;
    public Text ersText;
    public Image drsLight;
    public Text drsText;
    public Image overtakeLight;
    public Text overtakeText;
    public Text overtakeBtnText;

    [Header("轮胎四宫格（左下）")]
    public Image[] tyreBlocks = new Image[4];
    public Text[] tyreLabels = new Text[4];
    public Text tyreInfoText;

    [Header("刹车点 / 标定")]
    public Text brakeText;
    public Text debugText;
    public bool debugOn;

    [Header("起跑灯（F1 五灯柱）")]
    public GameObject startLightRoot;
    public Image[] startLamps = new Image[10];

    [Header("结算")]
    public GameObject resultPanel;
    public Text resultText;

    public static string Format(float seconds)
    {
        if (seconds < 0f) seconds = 0f;
        int minutes = Mathf.FloorToInt(seconds / 60f);
        float rest = seconds - minutes * 60f;
        return string.Format("{0:00}:{1:00.000}", minutes, rest);
    }

    public void SetMode(string mode)
    {
        if (modeText != null) modeText.text = mode ?? "";
    }

    public void SetMessage(string msg)
    {
        if (messageText == null) return;
        messageText.text = msg ?? "";
        messageText.enabled = !string.IsNullOrEmpty(msg);
    }

    public void SetPositionTower(string text)
    {
        if (posTowerText != null) posTowerText.text = text ?? "";
    }

    public void SetLap(int currentLap, int total)
    {
        if (lapText == null) return;
        lapText.text = "LAP " + Mathf.Clamp(currentLap, 1, total) + " / " + total;
    }

    public void SetSectors(float[] sectorTimes, int curSector, float lapTime,
                           float bestLap, float fastestLap, float delta, float[] bestSectors = null)
    {
        ApplySector(sectorS1Text, sectorTimes, bestSectors, 0, curSector);
        ApplySector(sectorS2Text, sectorTimes, bestSectors, 1, curSector);
        ApplySector(sectorS3Text, sectorTimes, bestSectors, 2, curSector);
        if (currentTimeText != null) currentTimeText.text = Format(lapTime);
        if (bestTimeText != null) bestTimeText.text = bestLap > 0f ? Format(bestLap) : "--:--.---";
        if (fastestTimeText != null) fastestTimeText.text = fastestLap > 0f ? Format(fastestLap) : "--:--.---";
        if (deltaTimeText != null)
        {
            if (System.Math.Abs(delta) < 0.0005f || bestLap <= 0f)
            {
                deltaTimeText.text = "--.---";
                deltaTimeText.color = new Color(0.6f, 0.65f, 0.72f);
            }
            else
            {
                deltaTimeText.text = (delta > 0f ? "+" : "-") + Mathf.Abs(delta).ToString("0.000");
                deltaTimeText.color = delta > 0f ? new Color(0.95f, 0.35f, 0.35f) : new Color(0.35f, 0.9f, 0.45f);
            }
        }
    }

    /// 单个分段：无数据灰色，个人最快紫，其余白；当前所在分段略亮
    static void ApplySector(Text txt, float[] times, float[] best, int i, int cur)
    {
        if (txt == null) return;
        bool has = times != null && i < times.Length && times[i] > 0f;
        if (!has)
        {
            txt.text = "--.---";
            txt.color = cur == i ? new Color(0.78f, 0.82f, 0.88f) : new Color(0.48f, 0.52f, 0.58f);
            return;
        }
        txt.text = times[i].ToString("0.000");
        bool personalBest = best != null && i < best.Length && best[i] > 0f && times[i] <= best[i] + 0.0006f;
        txt.color = personalBest ? new Color(0.70f, 0.40f, 0.98f) : Color.white;
    }

    static string SectorText(float[] times, int i)
    {
        if (times == null || i >= times.Length || times[i] <= 0f) return "--.---";
        return times[i].ToString("0.000");
    }

    public void SetSpeed(float kmh, int gear)
    {
        if (speedText != null) speedText.text = Mathf.RoundToInt(kmh).ToString();
        if (gearText != null) gearText.text = gear <= 0 ? "N" : gear.ToString();
    }

    public void SetERS(float charge, bool overtakeReady, bool overtakeActive)
    {
        if (ersBar != null) ersBar.fillAmount = Mathf.Clamp01(charge);
        if (ersText != null) ersText.text = Mathf.RoundToInt(charge * 100f) + "%";
        if (overtakeLight != null)
            overtakeLight.color = overtakeActive ? new Color(0.2f, 0.9f, 1f)
                : overtakeReady ? new Color(0.3f, 0.85f, 0.4f) : new Color(0.35f, 0.35f, 0.4f);
        if (overtakeText != null)
            overtakeText.text = overtakeActive ? "OVERTAKE" : overtakeReady ? "OT READY" : "OT CD";
    }

    public void SetDRS(bool active)
    {
        if (drsLight != null) drsLight.color = active ? new Color(0.2f, 0.55f, 1f) : new Color(0.3f, 0.32f, 0.36f);
        if (drsText != null) drsText.text = active ? "DRS" : "DRS";
    }

    public void SetTyres(float temp, float wear)
    {
        Color c = temp < 78f ? new Color(0.30f, 0.60f, 1.0f)
            : temp < 106f ? new Color(0.30f, 0.85f, 0.40f)
            : new Color(0.92f, 0.30f, 0.28f);
        if (tyreBlocks != null)
        {
            for (int i = 0; i < tyreBlocks.Length; i++)
            {
                if (tyreBlocks[i] == null) continue;
                tyreBlocks[i].color = c;
            }
        }
        if (tyreLabels != null)
        {
            for (int i = 0; i < tyreLabels.Length; i++)
                if (tyreLabels[i] != null) tyreLabels[i].text = Mathf.RoundToInt(temp) + "°";
        }
        if (tyreInfoText != null)
            tyreInfoText.text = RaceConfig.Tyre.shortName + "  " + Mathf.RoundToInt(wear) + "%";
    }

    public void SetBrake(string text, Color color)
    {
        if (brakeText == null) return;
        brakeText.text = text ?? "";
        brakeText.color = color;
    }

    public void SetBrakeSummary(string text)
    {
        if (brakeSummaryText != null) brakeSummaryText.text = text ?? "";
    }

    public void SetDebug(string text)
    {
        if (debugText == null) return;
        bool show = debugOn && !string.IsNullOrEmpty(text);
        debugText.text = show ? text : "";
        debugText.enabled = show;
    }

    public void ToggleDebug()
    {
        debugOn = !debugOn;
        if (!debugOn && debugText != null) debugText.enabled = false;
    }

    /// <summary>起跑灯：lit = 已点亮灯柱数（0~5）</summary>
    public void SetStartLights(int lit)
    {
        if (startLightRoot != null) startLightRoot.SetActive(lit > 0);
        if (startLamps == null) return;
        for (int i = 0; i < startLamps.Length; i++)
        {
            if (startLamps[i] == null) continue;
            bool on = (i / 2) < lit;
            startLamps[i].color = on ? new Color(1f, 0.14f, 0.10f, 1f) : new Color(0.16f, 0.05f, 0.05f, 0.85f);
        }
    }

    public void SetDamage(int level)
    {
        if (messageText == null) return;
        // 车损通过瞬时消息提示，避免再占一块 HUD
    }

    public void ShowResult(string text)
    {
        if (resultPanel != null) resultPanel.SetActive(true);
        if (resultText != null) resultText.text = text;
    }

    public void HideResult()
    {
        if (resultPanel != null) resultPanel.SetActive(false);
    }
}
