using UnityEngine;

/// <summary>
/// 玩家车声音（AI 车完全静音）：
/// - 引擎底噪层：accel 音源低音高循环，始终在（怠速/巡航的“引擎在转”的感觉）
/// - 油门层：同一音源，音高与转速走，音量被压低，只做“加速质感”
/// - 降档/刹车：brake_down 音源，刹车踩下与档位下降时点播
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class EngineAudio : MonoBehaviour
{
    public CarController car;

    [Header("音量")]
    public float bedVolume = 0.22f;        // 引擎底噪层
    public float throttleVolume = 0.30f;   // 油门层（压低）
    public float shiftVolume = 0.9f;       // 变速箱机械声（降档“咔”）
    public float blipVolume = 0.42f;       // 降档补油 blip

    [Header("变速箱（虚拟 8 速，仅用于推算音高）")]
    public int gearCount = 8;
    public float shiftUpRpmRatio = 0.86f;
    public float shiftDownRpmRatio = 0.42f;
    public float bedPitchLow = 0.48f;
    public float bedPitchHigh = 0.95f;
    public float thrPitchLow = 0.75f;
    public float thrPitchHigh = 1.55f;

    AudioSource _bed;
    AudioSource _thr;
    AudioSource _shift;
    AudioSource _blip;
    float _blipT;
    AudioClip _accelClip;
    AudioClip _brakeClip;

    int _gear = 1;
    float _shiftCooldown;
    float _brakeCooldown;
    float _prevBrake;
    float _lastPlayShift = -99f;
    float _bedPitchSm = 0.6f;
    float _thrPitchSm = 0.8f;

    void Awake()
    {
        _accelClip = Resources.Load<AudioClip>("Audio/accel");
        _brakeClip = Resources.Load<AudioClip>("Audio/brake_down");
        if (_accelClip == null) Debug.LogWarning("[Audio] 缺少 Resources/Audio/accel");
        if (_brakeClip == null) Debug.LogWarning("[Audio] 缺少 Resources/Audio/brake_down");

        _bed = GetComponent<AudioSource>();
        _bed.playOnAwake = false;
        _bed.loop = true;
        _bed.spatialBlend = 0f;
        _bed.volume = 0f;

        var thrGo = new GameObject("ThrottleSrc");
        thrGo.transform.SetParent(transform, false);
        _thr = thrGo.AddComponent<AudioSource>();
        _thr.playOnAwake = false;
        _thr.loop = true;
        _thr.spatialBlend = 0f;
        _thr.volume = 0f;

        var shiftGo = new GameObject("ShiftSrc");
        shiftGo.transform.SetParent(transform, false);
        _shift = shiftGo.AddComponent<AudioSource>();
        _shift.playOnAwake = false;
        _shift.loop = false;
        _shift.spatialBlend = 0f;
        _shift.volume = shiftVolume;
        var blipGo = new GameObject("BlipSrc");
        blipGo.transform.SetParent(transform, false);
        _blip = blipGo.AddComponent<AudioSource>();
        _blip.playOnAwake = false;
        _blip.loop = false;
        _blip.spatialBlend = 0f;
        _blip.volume = 0f;

        if (_accelClip != null)
        {
            _bed.clip = _accelClip;
            _thr.clip = _accelClip;
            _blip.clip = _accelClip;
            _bed.Play();
            _thr.Play();
        }
    }

    void Update()
    {
        if (car == null) { if (_bed != null) _bed.volume = 0f; if (_thr != null) _thr.volume = 0f; return; }

        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) dt = 0.016f;

        float spd = car.Speed;
        float s01 = Mathf.Clamp01(spd / Mathf.Max(1f, car.maxSpeed));
        float thr = Mathf.Clamp01(car.controlsEnabled ? car.throttleInput : 0f);
        float brk = Mathf.Clamp01(Mathf.Max(car.playerBrake, car.autoBrake));
        bool dead = car.TerminalDamage || car.Finished;
        if (dead) { thr = 0f; brk = 0f; }

        // ---- 虚拟换挡：目标档位由速度决定，刹车减速时一档一档往下掉（F1 的连降）
        _shiftCooldown -= dt;
        int targetGear = Mathf.Clamp(1 + Mathf.FloorToInt(s01 * gearCount * 0.995f), 1, gearCount);
        if (_shiftCooldown <= 0f && targetGear != _gear)
        {
            bool down = targetGear < _gear;
            _gear += down ? -1 : 1;
            _gear = Mathf.Clamp(_gear, 1, gearCount);
            _shiftCooldown = down ? 0.105f : 0.16f;
            if (down) PlayDownshift();
        }

        float gLow = (_gear - 1) / (float)gearCount;
        float gHigh = _gear / (float)gearCount;
        float inGear = Mathf.InverseLerp(gLow, gHigh, s01);

        // 引擎底噪层：换挡有起伏，但始终在转
        float bedPitch = Mathf.Lerp(bedPitchLow, bedPitchHigh, Mathf.Clamp01(inGear * 0.7f + s01 * 0.3f));
        if (spd < 1.5f) bedPitch = bedPitchLow * 0.95f;
        _bedPitchSm = Mathf.Lerp(_bedPitchSm, bedPitch, dt * 6f);

        // 油门层：音高明显，但音量压低
        float thrPitch = Mathf.Lerp(thrPitchLow, thrPitchHigh, Mathf.Clamp01(inGear * 0.8f + thr * 0.2f));
        if (spd < 1.5f) thrPitch = thrPitchLow * 0.95f;
        _thrPitchSm = Mathf.Lerp(_thrPitchSm, thrPitch, dt * 8f);

        if (_bed != null)
        {
            _bed.pitch = _bedPitchSm;
            float t = dead ? 0f : bedVolume * (0.55f + 0.55f * s01);
            _bed.volume = Mathf.Lerp(_bed.volume, t, dt * 5f);
        }
        if (_thr != null)
        {
            _thr.pitch = _thrPitchSm;
            float t = dead ? 0f : throttleVolume * (0.15f + 0.85f * thr);
            _thr.volume = Mathf.Lerp(_thr.volume, t, dt * 8f);
        }

        // ---- 补油 blip 的收尾（0.13s 后掐掉，做成短促的“嗡”）
        if (_blipT > 0f && _blip != null)
        {
            _blipT -= dt;
            _blip.volume = Mathf.Clamp01(blipVolume * Mathf.Clamp01(_blipT / 0.13f));
            if (_blipT <= 0f) { _blip.Stop(); _blip.volume = 0f; }
        }
        _prevBrake = brk;
    }

    /// 一次降档：变速箱“咔” + 引擎补油 blip，低档位音高更亮（跟真车一致）
    void PlayDownshift()
    {
        float k = (_gear - 1) / Mathf.Max(1f, gearCount - 1f);   // 0 = 一档
        PlayShift(Mathf.Lerp(1.18f, 0.94f, k), 0.88f);

        if (_blip != null && _accelClip != null)
        {
            _blip.pitch = Mathf.Lerp(1.42f, 1.10f, k);
            _blip.time = Mathf.Min(0.30f, Mathf.Max(0f, _accelClip.length - 0.2f));
            _blip.volume = blipVolume;
            _blip.Play();
            _blipT = 0.13f;
        }
    }

    void PlayShift(float pitch, float vol)
    {
        if (_shift == null || _brakeClip == null) return;
        if (Time.unscaledTime - _lastPlayShift < 0.085f) return;
        _lastPlayShift = Time.unscaledTime;
        _shift.pitch = pitch;
        _shift.volume = Mathf.Clamp01(shiftVolume * vol);
        _shift.PlayOneShot(_brakeClip, 1f);
    }
}
