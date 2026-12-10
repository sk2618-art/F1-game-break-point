using UnityEngine;

/// <summary>
/// 玩家输入：左侧虚拟踏板 = 刹车，右侧 = 油门，均为线性行程（0~1 连续量）。
/// 方向仍由 AIDriver 自动控；开局 2.5s 连点窗口保留（点击 = 起步助推）。
/// 键盘 W/↑ 油门、S/↓ 刹车，方便桌面调试。
/// </summary>
public class PlayerBrakeInput : MonoBehaviour
{
    public CarController car;

    [Header("起步连点")]
    public float launchWindow = 2.5f;
    public float boostPerTap = 1.6f;
    public float boostMaxSpeed = 44f;

    [Header("车手预设")]
    public float tapGain = 1f;

    [Header("转向 v304：陀螺仪 + 自动转向")]
    public bool gyroSteer = true;         // 有重力感应就用倾斜转向
    public bool gyroInvert;               // 打舵方向反了就勾上
    public float gyroFullTilt = 0.26f;    // 倾斜 0.26g 算满舵（约 15°）
    public float gyroDeadzone = 0.035f;   // 中间死区，防止手抖
    public bool autoSteer;                // 自动转向开关（交给 AI 走线）

    [Header("转向（v301 触摸兜底）")]
    public float steerPad = 0.16f;        // 触屏：相对起手点横向拖过 1/6 屏宽 = 满舵
    public float steerBandLo = 0.42f;     // 可拖转向的屏幕纵向区间（避开顶部 HUD 与底部踏板）
    public float steerBandHi = 0.74f;
    public float keySteerRate = 6f;       // 键盘方向键响应

    /// <summary>-1 左 .. +1 右，写入 CarController.steerInput</summary>
    public float Steer { get; private set; }

    [HideInInspector] public float debugThrottle;   // -auto 调试用
    [HideInInspector] public float debugSteer;      // -steer 调试用（-1..1 常驻打舵）
    public float Throttle { get; private set; }
    public float Brake { get; private set; }

    bool _windowOpen;
    float _windowEnd;

    public bool LaunchWindowOpen => _windowOpen;
    public int TapCount { get; private set; }

    public void BeginLaunchWindow()
    {
        _windowOpen = true;
        _windowEnd = Time.time + launchWindow;
        TapCount = 0;
    }

    void Update()
    {
        if (_windowOpen && Time.time > _windowEnd) _windowOpen = false;
        if (car == null) return;

        var pedals = PedalUI.Instance;
        Throttle = pedals != null ? pedals.throttle : 0f;
        if (debugThrottle > 0f) Throttle = debugThrottle;
        Brake = pedals != null ? pedals.brake : 0f;

        // 线性映射：踏板行程 → 油门/刹车量，不再做开关式赋值
        car.throttleInput = Throttle;
        car.playerBrake = Brake;

        Steer = ReadSteer();
        if (Mathf.Abs(debugSteer) > 0.01f) Steer = Mathf.Clamp(debugSteer, -1f, 1f);
        car.steerInput = Steer;

        if (Input.GetKeyDown(KeyCode.Space)) Tap();
    }

    /// <summary>触屏：屏幕中段横向拖动 = 转向（相对起手点）；键盘：A/D 或 ←/→。</summary>
    /// <summary>重新取一次陀螺仪零点（切换自动转向、重新上车时调用）。</summary>
    public void RecalibrateGyro() { _gyroInit = false; _gyro = 0f; }

    float ReadSteer()
    {
        if (autoSteer)
        {
            _gyro = Mathf.MoveTowards(_gyro, 0f, 6f * Time.deltaTime);
            _keySteer = Mathf.MoveTowards(_keySteer, 0f, 8f * Time.deltaTime);
            _touchSteer = 0f;
            _touchId = -1;
            return 0f;
        }

        // 陀螺仪 / 重力倾斜优先（手机）
        if (gyroSteer && SystemInfo.supportsAccelerometer)
        {
            float gx = Input.acceleration.x * (gyroInvert ? -1f : 1f);
            if (!_gyroInit) { _gyroZero = gx; _gyroInit = true; }
            float d = gx - _gyroZero;
            float ad = Mathf.Abs(d);
            float target = 0f;
            if (ad > gyroDeadzone)
            {
                float n = Mathf.Clamp01((ad - gyroDeadzone) / Mathf.Max(0.03f, gyroFullTilt - gyroDeadzone));
                target = Mathf.Sign(d) * Mathf.Pow(n, 1.18f);
            }
            _gyro = Mathf.Lerp(_gyro, target, 1f - Mathf.Exp(-14f * Time.deltaTime));
            // 手自然微偏时缓慢跟随零点，避免长时间跑偏
            if (Mathf.Abs(_gyro) < 0.10f)
                _gyroZero = Mathf.Lerp(_gyroZero, gx, Time.deltaTime * 0.25f);

            // 键盘仍可叠加，方便桌面调试
            float k2 = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) k2 -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) k2 += 1f;
            _keySteer = Mathf.MoveTowards(_keySteer, k2, keySteerRate * Time.deltaTime);
            return Mathf.Clamp(_gyro + _keySteer, -1f, 1f);
        }

        // 键盘
        float k = 0f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) k -= 1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) k += 1f;
        if (Mathf.Abs(k) > 0.01f)
        {
            _keySteer = Mathf.MoveTowards(_keySteer, k, keySteerRate * Time.deltaTime);
            _touchSteer = 0f;
            _touchId = -1;
            return _keySteer;
        }
        _keySteer = Mathf.MoveTowards(_keySteer, 0f, keySteerRate * 1.6f * Time.deltaTime);

        // 触屏 / 鼠标拖动
        for (int i = 0; i < Input.touchCount; i++)
        {
            var t = Input.GetTouch(i);
            float y = t.position.y / Mathf.Max(1f, Screen.height);
            bool inBand = y > steerBandLo && y < steerBandHi;
            if (t.phase == TouchPhase.Began && inBand && _touchId < 0)
            {
                _touchId = t.fingerId;
                _touchStartX = t.position.x;
            }
            if (_touchId == t.fingerId)
            {
                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                {
                    _touchId = -1;
                    _touchSteer = 0f;
                }
                else
                {
                    float dx = (t.position.x - _touchStartX) / (Screen.width * steerPad);
                    _touchSteer = Mathf.Clamp(dx, -1f, 1f);
                }
            }
        }
        if (_touchId < 0) _touchSteer = Mathf.MoveTowards(_touchSteer, 0f, 4f * Time.deltaTime);
        return Mathf.Clamp(_touchSteer + _keySteer, -1f, 1f);
    }

    int _touchId = -1;
    float _touchStartX;
    float _touchSteer;
    float _keySteer;
    float _gyro;
    float _gyroZero;
    bool _gyroInit;

    void Tap()
    {
        if (!_windowOpen || car == null) return;
        TapCount++;
        if (car.Speed < boostMaxSpeed)
            car.AddSpeed(boostPerTap * tapGain);
    }
}
