using UnityEngine;

/// <summary>
/// 首页背景音乐：128 BPM 电子摇滚循环，全部运行时合成（不占存储、不进包体）。
/// 结构：四拍底鼓 + 2/4 拍军鼓 + 八分音符踩镲 + 八度跳进贝斯 + Am-F-C-G 铺底和弦 + 高音琶音。
/// </summary>
public static class Bgm
{
    const int SR = 44100;
    static AudioClip _clip;
    static AudioSource _src;

    public static void Play(Transform parent)
    {
        if (_src == null)
        {
            if (_clip == null) _clip = Build();
            var go = new GameObject("BgmPlayer");
            if (parent != null) go.transform.SetParent(parent, false);
            _src = go.AddComponent<AudioSource>();
            _src.clip = _clip;
            _src.loop = true;
            _src.playOnAwake = false;
            _src.spatialBlend = 0f;
            _src.volume = 0.42f;
        }
        if (!_src.isPlaying) _src.Play();
    }

    public static void Stop()
    {
        if (_src != null && _src.isPlaying) _src.Stop();
    }

    public static void SetVolume(float v)
    {
        if (_src != null) _src.volume = Mathf.Clamp01(v);
    }

    // ------------------------------------------------------------ 合成

    static AudioClip Build()
    {
        float bpm = 128f;
        float beat = 60f / bpm;
        int bars = 8;
        int n = Mathf.RoundToInt(beat * 4 * bars * SR);
        var buf = new float[n];

        // Am - F - C - G，每和弦 2 小节
        int[][] chords =
        {
            new[]{ 57, 60, 64 },   // Am
            new[]{ 53, 57, 60 },   // F
            new[]{ 48, 52, 55 },   // C
            new[]{ 55, 59, 62 },   // G
        };
        int[] bassRoot = { 45, 41, 36, 43 };

        var rnd = new System.Random(2024);
        float lp = 0f, lp2 = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float beatPos = t / beat;
            int beatIdx = Mathf.FloorToInt(beatPos);
            float inBeat = beatPos - beatIdx;
            int barIdx = beatIdx / 4;
            int chordIdx = (barIdx / 2) % 4;
            int beatInBar = beatIdx % 4;

            float s = 0f;

            // 底鼓：每拍
            {
                float e = Mathf.Exp(-inBeat * 14f);
                float f = Mathf.Lerp(140f, 48f, Mathf.Clamp01(inBeat * 5f));
                s += Mathf.Sin(2f * Mathf.PI * f * inBeat) * e * 0.9f;
                // 短促 click
                s += (float)(rnd.NextDouble() * 2 - 1) * Mathf.Exp(-inBeat * 220f) * 0.18f;
            }

            // 军鼓 / 拍手：2、4 拍
            if (beatInBar == 1 || beatInBar == 3)
            {
                float e = Mathf.Exp(-inBeat * 22f);
                float nz = (float)(rnd.NextDouble() * 2 - 1);
                lp += (nz - lp) * 0.55f;
                s += (nz - lp) * e * 0.34f + Mathf.Sin(2f * Mathf.PI * 190f * inBeat) * e * 0.18f;
            }

            // 踩镲：八分音符
            {
                float half = (beatPos * 2f) - Mathf.Floor(beatPos * 2f);
                float e = Mathf.Exp(-half * 60f);
                float nz = (float)(rnd.NextDouble() * 2 - 1);
                lp2 += (nz - lp2) * 0.85f;
                s += (nz - lp2) * e * 0.10f;
            }

            // 贝斯：八度跳进，八分音符
            {
                float half = (beatPos * 2f) - Mathf.Floor(beatPos * 2f);
                int step = Mathf.FloorToInt(beatPos * 2f) % 8;
                int root = bassRoot[chordIdx] + (step % 4 == 3 ? 12 : (step % 2 == 1 ? 0 : 0));
                float freq = MidiToHz(root + (step % 4 == 2 ? 12 : 0));
                float e = Mathf.Exp(-half * 3.2f) * (step % 2 == 0 ? 1f : 0.6f);
                float saw = Saw(freq * t);
                s += saw * e * 0.22f;
            }

            // 铺底和弦
            {
                float barT = t - barIdx * beat * 4f;
                float env = Mathf.Clamp01(barT / (beat * 0.8f)) * Mathf.Clamp01((beat * 4f - barT) / (beat * 0.6f));
                var ch = chords[chordIdx];
                float pad = 0f;
                for (int c = 0; c < ch.Length; c++)
                {
                    float f = MidiToHz(ch[c] + 12);
                    pad += Mathf.Sin(2f * Mathf.PI * f * t) * 0.5f;
                    pad += Mathf.Sin(2f * Mathf.PI * f * 1.005f * t) * 0.3f;
                }
                s += pad * env * 0.055f;
            }

            // 高音琶音：后半段进入
            if (barIdx >= 4)
            {
                int step = Mathf.FloorToInt(beatPos * 4f) % 8;
                float sub = (beatPos * 4f) - Mathf.Floor(beatPos * 4f);
                var ch = chords[chordIdx];
                int note = ch[step % ch.Length] + 24 + (step >= 4 ? 12 : 0);
                float e = Mathf.Exp(-sub * 7f) * Mathf.Clamp01((barIdx - 3) / 2f);
                s += Mathf.Sin(2f * Mathf.PI * MidiToHz(note) * t) * e * 0.075f;
            }

            // 轻微软削波 + 首尾淡入淡出，循环无缝
            s = (float)System.Math.Tanh(s * 1.15f) * 0.85f;
            float total = n / (float)SR;
            float fade = 0.02f;
            if (t < fade) s *= t / fade;
            if (t > total - fade) s *= (total - t) / fade;
            buf[i] = s;
        }

        var clip = AudioClip.Create("bgm_home", n, 1, SR, false);
        clip.SetData(buf, 0);
        return clip;
    }

    static float Saw(float phase)
    {
        float p = phase - Mathf.Floor(phase);
        return p * 2f - 1f;
    }

    static float MidiToHz(int midi)
    {
        return 440f * Mathf.Pow(2f, (midi - 69) / 12f);
    }
}
