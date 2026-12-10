using UnityEngine;

public enum SurfaceType { Road, KerbLow, KerbHigh, Sausage, Grass }

/// <summary>
/// 休闲向赛车控制：方向与油门交给 AIDriver，玩家只控制刹车。
/// 运动模型是「沿样条走 + 纵向速度积分」的街机式实现，不用 WheelCollider 原生驱动，
/// 好处是高速不飞、不翻车、手感参数直观。
///
/// P0/P1 追加：路肩四档、撞墙分档车损、轮胎温度/磨损、脏空气、Overtake、前后刹车比例与差速器。
/// </summary>
public class CarController : MonoBehaviour
{
    public TrackSpline track;

    [Header("视觉")]
    public Transform body;
    public Transform frontWingVisual;
    public Transform[] wheelVisuals = new Transform[0];
    public Transform[] steerWheels = new Transform[0];
    public Transform[] wheelPivots = new Transform[0];   // WheelPivot0..3：断轮动画用

    [Header("特效回调（由 DemoBootstrap 订阅）")]
    public System.Action<DamageState, float> OnDamage;   // 车损等级变化（含撞击速度 m/s）
    public System.Action OnTerminal;                     // 首次进入完全损毁
    public System.Action OnSpinStart;                    // 雨天打滑开始
    bool _terminalFired;

    [Header("纵向速度")]
    public float maxSpeed = 91.67f;   // 330 km/h 硬上限
    public float accelRate = 14f;
    public float brakeRate = 24f;
    public float coastDrag = 5f;
    public float kerbFactor = 0.88f;
    public float grassFactor = 0.42f;

    [Header("手感 v301：下压力 + 侧向自由")]
    public bool downforceFeel = true;          // 玩家：刹车/侧向抓地随速度平方增长
    public float brakeGLow = 17f;              // 低速刹车减速 m/s²（≈1.7g）
    public float brakeGHigh = 53f;             // 高速刹车减速 m/s²（≈5.4g，含下压力）
    public float latGLow = 1.9f;               // 低速侧向抓地 g
    public float latGHigh = 4.6f;              // 高速侧向抓地 g
    public float latVelMaxLow = 2.4f;          // 低速最大横移速度 m/s
    public float latVelMaxHigh = 0.62f;        // 高速最大横移速度 m/s
    [Range(0f, 1f)] public float selfCenter = 0.55f;   // 松手回正力度

    [Header("手感 v304：刹车细节")]
    public bool brakeCurve = true;             // 踏板非线性：前段空行程，后段才咬合
    public float brakeCurvePow = 1.55f;
    public float lockupPressure = 0.95f;       // 超过这个压力且在高速 → 前轮抱死
    public float lockupTime = 0.32f;
    public System.Action OnLockup;             // 抱死瞬间（DemoBootstrap 接胎噪）

    [Header("手感 v305：车身姿态")]
    public float diveAngle = 0.75f;            // 刹车车头下沉角度
    public float squatAngle = 0.45f;           // 加速抬头角度
    [HideInInspector] public float steerInput;         // -1..1，由 PlayerBrakeInput 写入

    [Header("转向")]
    public float lookAheadTime = 0.5f;
    public float turnRateLow = 100f;
    public float turnRateHigh = 30f;

    [Header("车手预设")]
    public DriverPreset preset;

    [Header("调校（玩家可调）")]
    [Range(0.50f, 0.66f)] public float brakeBias = 0.56f;   // 前刹车比例
    [Range(0f, 1f)] public float differential = 0.5f;       // 差速器锁止程度

    [Header("外部状态（由 RaceManager 写入）")]
    public float gripMultiplier = 1f;
    /// <summary>这台车所在位置的局部湿度（0~1，含干湿车线：车线上 0.6、车线外 1.0）。由 RaceManager 每帧写入。</summary>
    public float wetness = 0f;
    public float dirtyAir = 0f;
    public float tyreWearRate = 1f;

    [Header("运行")]
    public bool controlsEnabled = true;
    public float groundY = 0.02f;
    public bool Finished { get; set; }
    public bool TerminalDamage { get; private set; }

    [Header("身份与碰撞")]
    public bool isPlayer;
    public float damageSensitivity = 1f;          // 赛道配置：街道赛更高
    public float Progress { get; private set; }   // 环上进度 0~1
    public float Lateral { get; private set; }    // 实际横向偏移 m
    public float CarLength = 5.2f;
    public float CarWidth = 2.0f;

    // ---- 进站换胎（手动触发：点“换胎”→ 开到起点线停稳 1.3s 完成）
    public bool InPitLane { get; private set; }
    public float PitTimer { get; private set; }
    public bool PitServicing => PitTimer > 0f;
    public bool PitRequested { get; private set; }
    public float PitHold { get; private set; }          // 已停稳累计时间
    public float PitDistance { get; private set; }      // 到起点线的最短距离（m）
    public TyreCompound PendingTyre { get; private set; }
    public int PitStops { get; private set; }
    public const float PitNeedTime = 1.3f;
    public float PitZoneLength = 30f;
    public System.Action<TyreCompound> OnTyreFitted;
    float _pitDone;
    float _yawSmooth;
    float _wobbleSuppress;

    /// <summary>车损四级：无 / 警告 / 轻微 / 中等 / 完全损坏。</summary>
    public DamageState DamageState
    {
        get
        {
            if (TerminalDamage) return DamageState.Terminal;
            int d = FrontWingDamage + RearWingDamage + FloorDamage + SuspensionDamage;
            if (d <= 0) return DamageState.None;
            if (d <= 2) return DamageState.Warning;
            if (d <= 5) return DamageState.Minor;
            return DamageState.Major;
        }
    }

    public string DamageText
    {
        get
        {
            switch (DamageState)
            {
                case DamageState.Warning: return "车损 · 警告";
                case DamageState.Minor: return "车损 · 轻微";
                case DamageState.Major: return "车损 · 中等";
                case DamageState.Terminal: return "完全损坏 · 退赛";
                default: return "";
            }
        }
    }

    [HideInInspector] public float throttleInput;
    [HideInInspector] public float autoBrake;
    [HideInInspector] public float playerBrake;
    [HideInInspector] public float lateralOffset;

    public float Speed { get; private set; }
    public float SpeedKmh => Speed * 3.6f;
    public SurfaceType Surface { get; private set; }
    public bool IsKerb => Surface == SurfaceType.KerbLow || Surface == SurfaceType.KerbHigh || Surface == SurfaceType.Sausage;
    public float Yaw => _yaw;
    public float VisualSteer => _visualSteer;

    public float TyreTemp { get; private set; } = 72f;
    public float TyreWear { get; private set; } = 0f;

    public int FrontWingDamage { get; private set; }
    public int RearWingDamage { get; private set; }
    public int FloorDamage { get; private set; }
    public int SuspensionDamage { get; private set; }
    public float LastImpactSpeed { get; private set; }
    public int DamageLevel => FrontWingDamage + RearWingDamage + FloorDamage + SuspensionDamage;

    public bool OvertakeReady => _overtakeCooldown <= 0f;
    public bool OvertakeActive => _overtakeTimer > 0f;

    Rigidbody _rb;
    float _pace = 1f;
    float _brakeMul = 1f;
    float _lookMul = 1f;
    float _turnMul = 1f;
    float _kerbMul = 1f;
    float _yaw;
    int _hint;
    float _visualSteer;
    float _bobOffset;
    float _scrapeTimer;
    float _sausageCd;
    float _wallCd;
    float _steeringPull;
    float _pullSign = 1f;
    float _overtakeTimer;
    float _overtakeCooldown;
    float _damageSpeedMul = 1f;
    float _steerSmoothed;      // 平滑后的横向输入
    float _latVel;             // 当前横移速度 m/s
    public float LatVel => _latVel;
    public float LatGripNow { get; private set; }
    public float BrakeAmount => _brakePrev;
    public bool Locked => _lockTimer > 0f;
    float _brakePrev;
    float _tyreGrip = 1f;
    float _lockTimer;
    float _pitchSmoothed;
    public bool FeelDebug;
    float _feelLogT;
    float _damageBrakeMul = 1f;

    void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        if (_rb == null) _rb = gameObject.AddComponent<Rigidbody>();
        _rb.isKinematic = true;
        _rb.useGravity = false;
        _rb.interpolation = RigidbodyInterpolation.None;
        _rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

        // 刚体碰撞体：玩家和 AI 都有，供 NavMesh/射线与外部物理查询使用（运动仍由样条驱动）
        var bc = GetComponent<BoxCollider>();
        if (bc == null) bc = gameObject.AddComponent<BoxCollider>();
        bc.center = new Vector3(0f, 0.55f, 0f);
        bc.size = new Vector3(1.95f, 1.05f, 5.05f);
        bc.isTrigger = false;
        _yaw = transform.eulerAngles.y;
    }

    public void ApplyPreset(DriverPreset p)
    {
        preset = p;
        if (p == null)
        {
            _pace = 1f; _brakeMul = 1f; _lookMul = 1f; _turnMul = 1f; _kerbMul = 1f;
            return;
        }
        _pace = p.pace;
        _brakeMul = p.brakeGain;
        _lookMul = p.lookAheadGain;
        _turnMul = p.turnGain;
        _kerbMul = p.kerbMul;
    }

    /// <summary>碰撞/推挤专用的减速入口（Speed 为只读属性）。</summary>
    public void ScaleSpeed(float factor)
    {
        Speed = Mathf.Clamp(Speed * factor, 0f, maxSpeed);
    }

    public void AddSpeed(float delta)
    {
        Speed = Mathf.Clamp(Speed + delta, 0f, maxSpeed * 0.8f);
    }

    public void Teleport(Vector3 pos, float yaw)
    {
        Speed = 0f;
        _yaw = yaw;
        _yawSmooth = yaw;
        _hint = 0;
        Vector3 p = pos;
        p.y = groundY;
        transform.position = p;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    public void ResetTyreState()
    {
        TyreWear = 0f;
        TyreTemp = 72f;
    }

    /// <summary>请求进站换胎：之后必须开到起点线停稳 1.3s 才完成。</summary>
    public void RequestPitStop(TyreCompound compound)
    {
        if (TerminalDamage) return;
        PendingTyre = compound;
        PitRequested = true;
        PitHold = 0f;
        Debug.Log("[Pit] 请求换胎 → " + RaceConfig.TyreSpecs[(int)compound].name + "，请前往起点线停稳 1.3s");
    }

    public void CancelPitStop()
    {
        PitRequested = false;
        PitHold = 0f;
    }

    void CompletePitStop()
    {
        PitRequested = false;
        PitHold = 0f;
        PitStops++;
        RaceConfig.Compound = PendingTyre;
        ResetTyreState();
        RaceConfig.OnPitStopComplete();
        if (OnTyreFitted != null) OnTyreFitted(PendingTyre);
        Debug.Log("[Pit] " + name + " 换胎完成 → " + RaceConfig.Tyre.name + "（第 " + PitStops + " 次进站）");
    }

    /// <summary>被撞时的可见反馈：横向弹开 + 车头偏摆 + 车身抖动。</summary>
    public void Kick(float lateralImpulse, float yawKick)
    {
        lateralOffset += lateralImpulse;
        _yaw += yawKick;
        _kickAmp = Mathf.Max(_kickAmp, Mathf.Clamp01(Mathf.Abs(lateralImpulse) * 0.6f + Mathf.Abs(yawKick) * 0.1f));
    }

    float _kickAmp;

    public void ActivateOvertake()
    {
        if (_overtakeCooldown > 0f || TerminalDamage) return;
        _overtakeTimer = 4f;
        _overtakeCooldown = 18f;
    }

    /// <summary>撞击伤害（impactSpeed 单位 m/s，对应清单 4.12 的速度分档）。</summary>
    public void ApplyDamage(float impactSpeed)
    {
        if (TerminalDamage) return;      // 已经报废就不再累加
        float rawImpact = impactSpeed;
        impactSpeed *= Mathf.Clamp(damageSensitivity, 0.5f, 2f);
        LastImpactSpeed = impactSpeed;
        if (impactSpeed < 4f) return;

        // 专业模式：任何有效撞击 → 整车完全损坏，直接退赛，无法继续行驶
        if (isPlayer && RaceConfig.Driving == DrivingMode.Pro && rawImpact >= 5f && Speed > 12f)
        {
            FrontWingDamage = 3;
            RearWingDamage = 3;
            FloorDamage = 3;
            SuspensionDamage = 3;
            TyreWear = 100f;
            RecalcDamage();
            Debug.Log("[Crash] 专业模式：撞击 " + rawImpact.ToString("0.0") + " m/s → 完全损坏，退赛");
            FireDamageEvents(rawImpact);
            return;
        }

        if (impactSpeed < 16f)
        {
            FrontWingDamage = Mathf.Min(3, FrontWingDamage + 1);
        }
        else if (impactSpeed < 30f)
        {
            FrontWingDamage = Mathf.Min(3, FrontWingDamage + 1);
            FloorDamage = Mathf.Min(3, FloorDamage + 1);
        }
        else
        {
            FrontWingDamage = Mathf.Min(3, FrontWingDamage + 2);
            SuspensionDamage = Mathf.Min(3, SuspensionDamage + 1);
            if (Random.value > 0.5f) RearWingDamage = Mathf.Min(3, RearWingDamage + 1);
            TyreWear = Mathf.Min(100f, TyreWear + 25f);
        }

        if (Random.value > 0.5f) _pullSign = -_pullSign;
        RecalcDamage();
        FireDamageEvents(rawImpact);
    }

    /// <summary>调试/演示用：直接打成完全损毁（走同一套事件，断轮动画照常触发）。</summary>
    public void ForceTerminal(float rawImpact = 45f)
    {
        if (TerminalDamage) return;
        FrontWingDamage = 3;
        RearWingDamage = 3;
        FloorDamage = 3;
        SuspensionDamage = 3;
        TyreWear = 100f;
        RecalcDamage();
        FireDamageEvents(rawImpact);
    }

    void FireDamageEvents(float rawImpact)
    {
        if (TerminalDamage && !_terminalFired)
        {
            _terminalFired = true;
            if (OnTerminal != null) OnTerminal();
        }
        if (OnDamage != null) OnDamage(DamageState, rawImpact);
    }

    void RecalcDamage()
    {
        _damageSpeedMul = 1f - FrontWingDamage * 0.03f - RearWingDamage * 0.02f
                          - FloorDamage * 0.025f - SuspensionDamage * 0.03f;
        _damageSpeedMul = Mathf.Clamp(_damageSpeedMul, 0.6f, 1f);
        _damageBrakeMul = Mathf.Clamp(1f - SuspensionDamage * 0.06f - FrontWingDamage * 0.015f, 0.65f, 1f);
        _steeringPull = SuspensionDamage >= 2 ? 3f * _pullSign : 0f;

        if (frontWingVisual != null) frontWingVisual.gameObject.SetActive(FrontWingDamage < 3);

        if (DamageLevel >= 9)
        {
            TerminalDamage = true;
            Finished = true;
            controlsEnabled = false;
        }
    }

    void FixedUpdate()
    {
        if (track == null || track.Count < 4) return;
        float dt = Time.fixedDeltaTime;

        if (_overtakeTimer > 0f) _overtakeTimer -= dt;
        if (_overtakeCooldown > 0f) _overtakeCooldown -= dt;
        if (_sausageCd > 0f) _sausageCd -= dt;
        if (_wallCd > 0f) _wallCd -= dt;
        if (_scrapeTimer > 0f) _scrapeTimer -= dt;

        if (Spinning)
        {
            UpdateSpin(dt);
            return;
        }

        Vector3 pos = transform.position;
        float lateral = track.GetLateral(pos, ref _hint, out Vector3 closest, out int index);
        float absLat = Mathf.Abs(lateral);
        Lateral = lateral;
        Progress = track.GetProgress(pos, ref _hint);

        // ---------- 路肩四档
        float roadW = track.roadHalfWidth;
        float lowEdge = roadW + 0.6f;
        float highEdge = roadW + 1.25f;
        bool sharp = track.recSpeed != null && index >= 0 && index < track.recSpeed.Length && track.recSpeed[index] < 26f;

        if (absLat <= roadW) Surface = SurfaceType.Road;
        else if (absLat <= lowEdge) Surface = SurfaceType.KerbLow;
        else if (absLat <= highEdge) Surface = SurfaceType.KerbHigh;
        else if (absLat <= track.KerbHalfWidth) Surface = sharp ? SurfaceType.Sausage : SurfaceType.KerbHigh;
        else Surface = SurfaceType.Grass;

        if ((Surface == SurfaceType.KerbHigh || Surface == SurfaceType.Sausage) && Speed > 18f)
            _scrapeTimer = 0.8f;

        if (Surface == SurfaceType.Sausage && Speed > 22f && _sausageCd <= 0f && !TerminalDamage)
        {
            _sausageCd = 1.2f;
            Speed *= 0.80f;
            ApplyDamage(9f);
        }

        float kerbCap = 1f - (1f - kerbFactor) * _kerbMul;
        float surfaceCap;
        switch (Surface)
        {
            case SurfaceType.KerbLow: surfaceCap = Mathf.Min(1f, kerbCap + 0.09f); break;
            case SurfaceType.KerbHigh: surfaceCap = 0.86f; break;
            case SurfaceType.Sausage: surfaceCap = 0.74f; break;
            case SurfaceType.Grass: surfaceCap = grassFactor; break;
            default: surfaceCap = 1f; break;
        }

        float vRef = Mathf.Clamp01(Speed / 82f);                             // 82 m/s ≈ 295 km/h
        float latCap = Mathf.Lerp(latGLow, latGHigh, vRef) * 9.81f * gripMultiplier
                       * Mathf.Lerp(1f, 0.70f, Mathf.Clamp01(wetness)) * surfaceCap * _tyreGrip;
        LatGripNow = latCap / 9.81f;

        // ---------- 玩家侧向自由：方向往左/右推理想线，横移速度受侧向抓地上限约束
        if (isPlayer && downforceFeel && controlsEnabled && !Spinning && !TerminalDamage)
        {
            _steerSmoothed = Mathf.MoveTowards(_steerSmoothed, Mathf.Clamp(steerInput, -1f, 1f), 5f * dt);
            // trail braking：踩着刹车入弯，后轴更松一点，车更愿意转
            float latVelMax = Mathf.Lerp(latVelMaxLow, latVelMaxHigh, vRef) * surfaceCap
                              * Mathf.Lerp(1f, 0.72f, Mathf.Clamp01(wetness))
                              * (1f - 0.10f * _brakePrev) * _tyreGrip;
            float wantVel = _steerSmoothed * latVelMax;
            _latVel = Mathf.MoveTowards(_latVel, wantVel, 3.5f * Mathf.Max(0.4f, latVelMax) * dt);

            float maxOff = Mathf.Max(0.5f, track.roadHalfWidth - 0.9f);
            lateralOffset = Mathf.Clamp(lateralOffset + _latVel * dt, -maxOff, maxOff);
            if (Mathf.Abs(_steerSmoothed) < 0.06f)
                lateralOffset = Mathf.MoveTowards(lateralOffset, 0f, selfCenter * 0.9f * dt);
            if (Mathf.Abs(lateralOffset) >= maxOff - 0.01f) _latVel = 0f;

            if (FeelDebug && Time.time - _feelLogT > 0.5f)
            {
                _feelLogT = Time.time;
                Debug.Log(string.Format("[Feel] v={0:0.0}km/h steer={1:0.00} latVel={2:0.00} off={3:0.00} latG={4:0.00}",
                    SpeedKmh, _steerSmoothed, _latVel, lateralOffset, LatGripNow));
            }
        }
        else
        {
            _latVel = Mathf.MoveTowards(_latVel, 0f, 6f * dt);
        }

        float rookieGrip = (isPlayer && RaceConfig.Rookie) ? 1.10f : 1f;   // 新手模式：不打滑
        float paceMul = isPlayer ? 1f : _pace;      // 玩家极速锁定 330 km/h（不再被车队 pace 削）
        float top = maxSpeed * paceMul * _damageSpeedMul * gripMultiplier * rookieGrip
                    * (OvertakeActive ? 1.08f : 1f) * (1f - 0.04f * Mathf.Clamp01(dirtyAir));

        if (!controlsEnabled)
        {
            Speed = Mathf.MoveTowards(Speed, 0f, brakeRate * _brakeMul * 0.5f * dt * (Finished ? 1.6f : 1f));
            ApplyVisual(dt, 0f);
            return;
        }

        // ---------- 纵向
        float pedal = (isPlayer && brakeCurve)
            ? Mathf.Pow(Mathf.Clamp01(playerBrake), brakeCurvePow)
            : Mathf.Clamp01(playerBrake);
        float brake = Mathf.Clamp01(Mathf.Max(autoBrake, pedal));
        float throttle = brake > 0.05f ? 0f : Mathf.Clamp01(throttleInput);

        // ---------- 雨天打滑：湿地 + 重刹 → 甩尾转圈（只对玩家生效，AI 保持节奏）
        if (_spinCd > 0f) _spinCd -= dt;
        if (SpinDebug && Speed > 45f) { SpinDebug = false; TryStartSpin(); }
        if (!Spinning && isPlayer && !TerminalDamage && !RaceConfig.Rookie
            && wetness > 0.45f && _spinCd <= 0f
            && Speed > 24f && brake > 0.85f)
        {
            float gripNow = WetnessSystem.GripFor(RaceConfig.Compound, wetness) * gripMultiplier;
            if (gripNow < 0.80f && Random.value < 0.55f)
            {
                _spinCd = 5f;
                TryStartSpin();
            }
        }

        float bias = isPlayer ? RaceConfig.BrakeBias : brakeBias;
        float biasEff = 1f - Mathf.Clamp01(Mathf.Abs(bias - 0.56f) / 0.09f) * 0.35f;
        float brakeAssist = (isPlayer && RaceConfig.Rookie) ? 1.15f : 1f;   // 新手：刹车辅助
        // 湿地刹车距离：wetness 越高刹车效率越低（F1 25 里干湿刹车点差别最直观的部分）
        float wetBrake = Mathf.Lerp(1f, 0.66f, Mathf.Clamp01(wetness));
        // 下压力：高速刹车 5g+、低速只剩 1.7g，刹车点才有 F1 的味道（AI 维持原样保证平衡）
        float brakeBase = (isPlayer && downforceFeel)
            ? Mathf.Lerp(brakeGLow, brakeGHigh, vRef)
            : brakeRate;
        float brakePower = brakeBase * _brakeMul * _damageBrakeMul * biasEff * brakeAssist * wetBrake * _tyreGrip;

        // 前轮抱死：干地踩死 + 高速，刹车效率掉 22%，方向暂时变木
        if (_lockTimer > 0f) _lockTimer -= dt;
        else if (isPlayer && !RaceConfig.Rookie && wetness < 0.35f
                 && brake >= lockupPressure && Speed > 25f && Random.value < dt * 0.9f)
        {
            _lockTimer = lockupTime;
            if (OnLockup != null) OnLockup();
        }
        if (_lockTimer > 0f) brakePower *= 0.78f;

        if (brake > 0.02f)
            Speed = Mathf.MoveTowards(Speed, 0f, brakePower * brake * dt);
        else if (throttle > 0.02f)
            Speed = Mathf.MoveTowards(Speed, top * surfaceCap, accelRate * throttle * (_scrapeTimer > 0f ? 0.7f : 1f) * dt);
        else
            Speed = Mathf.MoveTowards(Speed, 0f, coastDrag * dt);

        if (Speed > top * surfaceCap) Speed = Mathf.MoveTowards(Speed, top * surfaceCap, 20f * dt);
        Speed = Mathf.Clamp(Speed, 0f, top);

        // ---------- 进站换胎：无强制限速，必须自己开到起点线停稳 1.3s
        InPitLane = false;
        if (PitRequested && !TerminalDamage)
        {
            float p = Mathf.Clamp01(Progress);
            float toLine = Mathf.Min(p, 1f - p) * Mathf.Max(1f, track.totalLength);
            PitDistance = toLine;

            bool stoppedAtLine = toLine <= PitZoneLength && Speed < 2.5f;
            if (stoppedAtLine)
            {
                PitHold += dt;
                PitTimer = PitHold;
                if (PitHold >= PitNeedTime) CompletePitStop();
            }
            else
            {
                PitHold = Mathf.Max(0f, PitHold - dt * 1.5f);
                PitTimer = PitHold;
            }
        }
        else
        {
            PitHold = 0f;
            PitTimer = 0f;
            PitDistance = 0f;
            _pitDone = 0f;
        }

        // ---------- 轮胎温度 / 磨损
        float targetTemp = 62f + Mathf.Clamp(SpeedKmh / 5f, 0f, 38f) + (brake > 0.1f ? 8f : 0f);
        _tyreGrip = Mathf.Lerp(0.90f, 1f, Mathf.Clamp01((TyreTemp - 45f) / 45f)) * (1f - TyreWear * 0.0006f);
        _brakePrev = brake;
        TyreTemp = Mathf.Lerp(TyreTemp, targetTemp, dt * 0.5f);
        TyreWear = Mathf.Clamp(TyreWear + Speed * dt * 0.003f * tyreWearRate, 0f, 100f);

        // ---------- 转向
        float look = Mathf.Clamp((Speed * lookAheadTime + 10f) * _lookMul, 8f, 52f);
        Vector3 aim = track.PointAhead(pos, look, lateralOffset, ref _hint);
        aim.y = 0f;
        Vector3 dir = aim - new Vector3(pos.x, 0f, pos.z);
        float steerDelta = 0f;
        if (dir.sqrMagnitude > 0.01f)
        {
            float targetYaw = Quaternion.LookRotation(dir, Vector3.up).eulerAngles.y + _steeringPull;

            // 直行防摆：目标朝向先过低通，且小角度修正降低角速度，避免来回修正产生蛇形
            _yawSmooth = Mathf.LerpAngle(_yawSmooth, targetYaw, 1f - Mathf.Exp(-7f * dt));
            steerDelta = Mathf.DeltaAngle(_yaw, _yawSmooth);
            if (Speed > 0.6f)
            {
                float diffLock = isPlayer ? RaceConfig.DiffLock * 0.01f : differential;
                float diffMul = 1f - (diffLock - 0.5f) * 0.25f;
                float rate = Mathf.Lerp(turnRateLow, turnRateHigh, Mathf.Clamp01(Speed / Mathf.Max(1f, top)))
                             * _turnMul * diffMul * (1f - 0.04f * Mathf.Clamp01(dirtyAir));
                rate *= Mathf.Clamp01(0.45f + Mathf.Abs(steerDelta) * 0.06f);
                rate *= (1f + 0.12f * _brakePrev) * (_lockTimer > 0f ? 0.35f : 1f);
                _yaw = Mathf.MoveTowardsAngle(_yaw, _yawSmooth, rate * dt);
            }
        }
        Quaternion rot = Quaternion.Euler(0f, _yaw, 0f);

        // ---------- 位移 + 撞墙
        Vector3 next = pos + rot * Vector3.forward * (Speed * dt);
        float newLat = track.GetLateral(next, ref _hint, out Vector3 newClosest, out int newIndex);

        if (Mathf.Abs(newLat) > track.BarrierLimit)
        {
            Vector3 right = track.rights[Mathf.Clamp(newIndex, 0, track.Count - 1)];
            next = newClosest + right * (Mathf.Sign(newLat) * track.BarrierLimit);

            if (_wallCd <= 0f)
            {
                _wallCd = 0.35f;
                float impact = Speed;
                Speed *= 0.35f;
                ApplyDamage(impact);
                _yaw -= Mathf.Sign(newLat) * 7f;
                _pullSign = Mathf.Sign(newLat);
            }

            Vector3 ahead = track.PointAhead(next, 18f, lateralOffset, ref _hint);
            Vector3 d2 = ahead - next;
            d2.y = 0f;
            if (d2.sqrMagnitude > 0.01f)
                _yaw = Quaternion.LookRotation(d2, Vector3.up).eulerAngles.y;
        }
        next.y = groundY;

        if (_rb != null && _rb.isKinematic) _rb.MovePosition(next);
        else transform.position = next;
        if (_rb != null) _rb.MoveRotation(rot);
        else transform.rotation = rot;

        ApplyVisual(dt, steerDelta);
    }

    // ------------------------------------------------------------------ 雨天打滑转圈

    public bool Spinning { get; private set; }
    public bool SpinDebug;              // 调试：置 true 强制打滑一次（-spin）
    public float DamageSagY;            // 断轴后车身塌陷量（由 CrashFX 写入）

    float _spinTimer, _spinDur = 1.25f, _spinYaw, _spinRoll, _spinSign = 1f, _spinStartSpeed, _spinCd;

    public bool TryStartSpin()
    {
        if (Spinning || TerminalDamage || Finished) return false;
        Spinning = true;
        _spinTimer = 0f;
        _spinDur = Random.Range(1.05f, 1.45f);
        _spinSign = Random.value > 0.5f ? 1f : -1f;
        _spinYaw = 0f;
        _spinStartSpeed = Mathf.Max(Speed, 20f);
        controlsEnabled = false;
        throttleInput = 0f;
        autoBrake = 0f;
        playerBrake = 0f;
        if (OnSpinStart != null) OnSpinStart();
        Debug.Log("[Spin] 甩尾 dur=" + _spinDur.ToString("0.00") + " speed=" + Speed.ToString("0.0"));
        return true;
    }

    void UpdateSpin(float dt)
    {
        _spinTimer += dt;
        float k = Mathf.Clamp01(_spinTimer / _spinDur);

        // 甩尾：车头先被甩向一侧（0~28% 行程到最大角），后半段慢慢回正；
        // 只做横向滑移 + 偏航，不再整圈翻滚。
        float swing = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k / 0.28f));
        float back = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((k - 0.52f) / 0.48f));
        const float slipPeak = 58f;
        _spinYaw = _spinSign * slipPeak * swing * (1f - 0.88f * back);
        // 车身只剩轻微侧倾（<2°）+ 一点抖动，绝不翻车
        _spinRoll = Mathf.Sin(k * Mathf.PI) * 1.8f * _spinSign
                  + Mathf.Sin(_spinTimer * 22f) * 0.5f;
        Speed = Mathf.MoveTowards(Speed, _spinStartSpeed * 0.22f, 24f * dt);

        Vector3 pos = transform.position;
        Vector3 aim = track.PointAhead(pos, Mathf.Clamp(Speed * 0.18f, 6f, 24f), lateralOffset, ref _hint);
        Vector3 dir = aim - pos;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f)
        {
            dir.Normalize();
            _yaw = Quaternion.LookRotation(dir, Vector3.up).eulerAngles.y;
        }
        else dir = transform.forward;

        // 甩向一侧：横向滑移速度比原来大，看得出“车尾甩出去”
        lateralOffset = Mathf.MoveTowards(lateralOffset,
            (lateralOffset >= 0f ? 1f : -1f) * (track.roadHalfWidth + 1.1f), 5.4f * dt);

        Vector3 next = pos + dir * (Speed * dt);
        float newLat = track.GetLateral(next, ref _hint, out Vector3 nc, out int ni);
        if (Mathf.Abs(newLat) > track.BarrierLimit)
        {
            Vector3 right = track.rights[Mathf.Clamp(ni, 0, track.Count - 1)];
            next = nc + right * (Mathf.Sign(newLat) * track.BarrierLimit);
            Speed *= 0.6f;
        }
        next.y = groundY;
        if (_rb != null && _rb.isKinematic) _rb.MovePosition(next); else transform.position = next;

        Quaternion rot = Quaternion.Euler(0f, _yaw, 0f);
        if (_rb != null) _rb.MoveRotation(rot); else transform.rotation = rot;

        ApplyVisual(dt, 0f);

        if (k >= 1f)
        {
            Spinning = false;
            _spinYaw = 0f;
            _spinRoll = 0f;
            controlsEnabled = true;
            Speed = Mathf.Max(Speed, 9f);
            _spinCd = 4f;
        }
    }

    void ApplyVisual(float dt, float steerDelta)
    {
        float amp;
        switch (Surface)
        {
            case SurfaceType.KerbLow: amp = 0.010f; break;
            case SurfaceType.KerbHigh: amp = 0.022f; break;
            case SurfaceType.Sausage: amp = 0.035f; break;
            case SurfaceType.Grass: amp = 0.022f; break;
            default: amp = 0.004f; break;
        }
        amp *= Mathf.Clamp01(Speed / 25f);

        _bobOffset = Mathf.Lerp(_bobOffset, amp, dt * 8f);
        float pitchTarget = Mathf.Clamp(-_brakePrev * diveAngle + Mathf.Clamp01(throttleInput) * squatAngle, -1.2f, 1.2f);
        _pitchSmoothed = Mathf.Lerp(_pitchSmoothed, pitchTarget, Mathf.Clamp01(dt * 7f));
        float rollTarget = Mathf.Clamp(-steerDelta * 0.08f, -5f, 5f) * Mathf.Clamp01(Speed / Mathf.Max(1f, maxSpeed));
        _visualSteer = Mathf.Lerp(_visualSteer, Mathf.Clamp(steerDelta, -12f, 12f), dt * 10f);

        float kick = 0f;
        if (_kickAmp > 0.001f)
        {
            kick = _kickAmp * Mathf.Sin(Time.time * 46f) * 0.09f;
            _kickAmp = Mathf.MoveTowards(_kickAmp, 0f, dt * 1.6f);
            rollTarget += _kickAmp * 9f;      // 撞击瞬间车身明显侧倾
        }

        if (body != null)
        {
            // 路肩：3~5Hz 随机粗糙感，比单一正弦更像压过减速带
            float jitter = (Mathf.PerlinNoise(Time.time * 4.6f, 2.3f) - 0.5f) * 2f;
            float bump = jitter * _bobOffset;
            body.localPosition = new Vector3(0f, bump + kick - DamageSagY, 0f);
            var want = Quaternion.Euler(Mathf.Abs(kick) * 40f + _pitchSmoothed, _spinYaw, rollTarget + _spinRoll);
            // 转圈时要跟得紧，不然 yaw 被 Slerp 拖住看不出来
            body.localRotation = Spinning ? want : Quaternion.Slerp(body.localRotation, want, dt * 12f);
        }

        float spin = Speed / 0.36f * Mathf.Rad2Deg * dt;
        if (wheelVisuals != null)
        {
            for (int i = 0; i < wheelVisuals.Length; i++)
            {
                if (wheelVisuals[i] == null) continue;
                wheelVisuals[i].Rotate(Vector3.up, -spin, Space.Self);
            }
        }
        if (steerWheels != null)
        {
            for (int i = 0; i < steerWheels.Length; i++)
            {
                if (steerWheels[i] == null) continue;
                steerWheels[i].localRotation = Quaternion.Euler(0f, _visualSteer, 0f);
            }
        }
    }
}
