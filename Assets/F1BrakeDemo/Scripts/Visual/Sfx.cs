using UnityEngine;

/// <summary>
/// 零资源音效库：所有短音（点击/滑动/撞击/风/雨）在运行时用数学合成，
/// 不增加包体与磁盘占用；引擎与刹车声用用户提供的两个 mp3。
/// </summary>
public static class Sfx
{
    const int SR = 44100;

    static AudioSource _ui;
    static AudioClip _click, _tick, _impact, _scrape, _wind, _rain;
    static bool _ready;

    public static AudioClip Wind { get { Ensure(); return _wind; } }
    public static AudioClip Rain { get { Ensure(); return _rain; } }

    public static void Init()
    {
        Ensure();
        if (_ui != null) return;
        var go = new GameObject("SfxUI");
        Object.DontDestroyOnLoad(go);
        _ui = go.AddComponent<AudioSource>();
        _ui.playOnAwake = false;
        _ui.spatialBlend = 0f;
        _ui.volume = 0.55f;
    }

    static void Ensure()
    {
        if (_ready) return;
        _ready = true;
        _click = MakeClick();
        _tick = MakeTick();
        _impact = MakeImpact();
        _scrape = MakeScrape();
        _wind = MakeWind();
        _rain = MakeRain();
    }

    public static void Click()
    {
        Ensure();
        if (_ui != null && _click != null) _ui.PlayOneShot(_click, 0.75f);
    }

    public static void Tick()
    {
        Ensure();
        if (_ui != null && _tick != null) _ui.PlayOneShot(_tick, 0.55f);
    }

    public static void Impact(float strength01)
    {
        Ensure();
        if (_ui != null && _impact != null)
            _ui.PlayOneShot(_impact, Mathf.Clamp01(0.25f + strength01) * 0.9f);
    }

    public static void Scrape(float strength01)
    {
        Ensure();
        if (_ui != null && _scrape != null)
            _ui.PlayOneShot(_scrape, Mathf.Clamp01(strength01) * 0.6f);
    }

    // ---------------------------------------------------------------- 合成

    static AudioClip Build(string name, float[] buf)
    {
        var c = AudioClip.Create(name, buf.Length, 1, SR, false);
        c.SetData(buf, 0);
        return c;
    }

    static AudioClip MakeClick()
    {
        int n = (int)(SR * 0.055f);
        var b = new float[n];
        var rnd = new System.Random(7);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float env = Mathf.Exp(-t * 60f);
            float f = Mathf.Lerp(1250f, 520f, t / 0.055f);
            float s = Mathf.Sin(2f * Mathf.PI * f * t) * 0.55f;
            float nz = (float)(rnd.NextDouble() * 2.0 - 1.0) * 0.35f * Mathf.Exp(-t * 120f);
            b[i] = (s + nz) * env;
        }
        return Build("sfx_click", b);
    }

    static AudioClip MakeTick()
    {
        int n = (int)(SR * 0.028f);
        var b = new float[n];
        var rnd = new System.Random(11);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float env = Mathf.Exp(-t * 180f);
            float nz = (float)(rnd.NextDouble() * 2.0 - 1.0);
            b[i] = (Mathf.Sin(2f * Mathf.PI * 2100f * t) * 0.35f + nz * 0.3f) * env;
        }
        return Build("sfx_tick", b);
    }

    static AudioClip MakeImpact()
    {
        int n = (int)(SR * 0.42f);
        var b = new float[n];
        var rnd = new System.Random(23);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float env = Mathf.Exp(-t * 9f);
            // 低频闷响（车壳/防撞结构）
            float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(110f, 62f, t / 0.42f) * t) * 0.9f;
            // 高频碎片噪声
            float nz = (float)(rnd.NextDouble() * 2.0 - 1.0);
            lp += (nz - lp) * 0.25f;
            float crack = (nz - lp) * 0.7f * Mathf.Exp(-t * 28f);
            b[i] = (thud + crack) * env;
        }
        return Build("sfx_impact", b);
    }

    static AudioClip MakeScrape()
    {
        int n = (int)(SR * 0.30f);
        var b = new float[n];
        var rnd = new System.Random(31);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float env = Mathf.Sin(Mathf.Clamp01(t / 0.30f) * Mathf.PI);
            float nz = (float)(rnd.NextDouble() * 2.0 - 1.0);
            lp += (nz - lp) * 0.08f;
            b[i] = (nz - lp) * env * 0.6f;
        }
        return Build("sfx_scrape", b);
    }

    static AudioClip MakeWind()
    {
        int n = SR * 2;
        var b = new float[n];
        var rnd = new System.Random(41);
        float lp = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float nz = (float)(rnd.NextDouble() * 2.0 - 1.0);
            lp += (nz - lp) * 0.035f;
            lp2 += (lp - lp2) * 0.25f;
            b[i] = lp2 * 4.2f;
        }
        FadeLoop(b, SR / 20);
        return Build("sfx_wind", b);
    }

    static AudioClip MakeRain()
    {
        int n = SR * 3;
        var b = new float[n];
        var rnd = new System.Random(53);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float nz = (float)(rnd.NextDouble() * 2.0 - 1.0);
            lp += (nz - lp) * 0.45f;
            b[i] = (nz - lp) * 0.55f;
            // 随机雨滴
            if (rnd.NextDouble() < 0.0012)
            {
                int len = SR / 40;
                for (int j = 0; j < len && i + j < n; j++)
                    b[i + j] += Mathf.Sin(2f * Mathf.PI * 1800f * j / (float)SR) * Mathf.Exp(-j / (float)(len * 0.35f)) * 0.25f;
            }
        }
        FadeLoop(b, SR / 12);
        return Build("sfx_rain", b);
    }

    /// <summary>首尾各淡入淡出，循环播放时不会“咔”一声。</summary>
    static void FadeLoop(float[] b, int fade)
    {
        for (int i = 0; i < fade && i < b.Length; i++)
        {
            float k = i / (float)fade;
            b[i] *= k;
            b[b.Length - 1 - i] *= k;
        }
    }
}

/// <summary>比赛中的环境音：风噪随车速，雨声随天气。挂在相机上。</summary>
[RequireComponent(typeof(AudioSource))]
public class AmbientAudio : MonoBehaviour
{
    public CarController player;

    AudioSource _wind, _rain;
    float _rainTarget;

    void Awake()
    {
        _wind = gameObject.AddComponent<AudioSource>();
        _wind.clip = Sfx.Wind;
        _wind.loop = true;
        _wind.playOnAwake = false;
        _wind.spatialBlend = 0f;
        _wind.volume = 0f;

        _rain = gameObject.AddComponent<AudioSource>();
        _rain.clip = Sfx.Rain;
        _rain.loop = true;
        _rain.playOnAwake = false;
        _rain.spatialBlend = 0f;
        _rain.volume = 0f;

        _wind.Play();
        _rain.Play();
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        // 首页/停车时完全静音：之前 0.06 的底噪就是用户听到的“背景噪声”
        bool racing = player != null && !player.Finished;
        float sp = racing ? player.Speed : 0f;
        float s01 = Mathf.Clamp01(sp / 90f);
        float windTarget = sp < 8f ? 0f : (0.10f * s01 + 0.28f * s01 * s01) * Mathf.Clamp01((sp - 8f) / 18f);

        bool rainOn = racing && RaceConfig.Weather == Weather.Rain;
        _rainTarget = Mathf.MoveTowards(_rainTarget, rainOn ? 0.30f : 0f, dt * 0.8f);

        _wind.volume = Mathf.Lerp(_wind.volume, windTarget, dt * 3f);
        _rain.volume = Mathf.Lerp(_rain.volume, _rainTarget, dt * 3f);
    }
}
