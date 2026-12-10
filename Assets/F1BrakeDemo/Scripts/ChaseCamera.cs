using UnityEngine;

/// <summary>
/// 双视角：T-Cam（车尾后上方）与 Cockpit（车内车手视点），按 C / V 切换。
/// </summary>
public class ChaseCamera : MonoBehaviour
{
    public Transform target;

    [Header("T-Cam 相对车身")]
    public Vector3 offset = new Vector3(0f, 3.4f, -8.6f);
    public float lookHeight = 0.55f;
    public float lookAhead = 24f;
    public float fov = 47f;

    [Header("竖屏自适应（按水平视野换算垂直 FOV）")]
    public float horizontalFov = 62f;
    public float cockpitHorizontalFov = 104f;

    [Header("车内视角（车身局部坐标）")]
    public Vector3 cockpitOffset = new Vector3(0f, 1.30f, -0.06f);   // 车手头部高度，方向盘可见
    public float cockpitLookHeight = 0.52f;
    public float cockpitLookAhead = 14f;
    public float cockpitFov = 82f;

    [Header("平滑")]
    public float yawSmooth = 0.06f;

    public bool InCockpit { get; private set; }

    /// 外部（UI 按钮 / 开局默认）设置视角
    public void SetCockpit(bool value) { InCockpit = value; }

    /// <summary>碰撞抖动（0~1），由碰撞系统调用。</summary>
    public void Shake(float amp) { _shake = Mathf.Max(_shake, Mathf.Clamp01(amp)); }

    float _shake;

    float _yaw;
    CarController _car;
    Camera _cam;
    bool _inited;

    void Start()
    {
        _car = target != null ? target.GetComponentInParent<CarController>() : null;
        _cam = GetComponent<Camera>();
        if (_cam != null) _cam.fieldOfView = fov;
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.C) || Input.GetKeyDown(KeyCode.V))
            InCockpit = !InCockpit;
    }

    void LateUpdate()
    {
        if (target == null) return;
        if (_car == null) _car = target.GetComponentInParent<CarController>();
        if (_cam == null) _cam = GetComponent<Camera>();

        float carYaw = _car != null ? _car.Yaw : target.eulerAngles.y;
        float dt = Mathf.Max(0.001f, Time.deltaTime);

        if (!_inited) { _yaw = carYaw; _inited = true; }
        _yaw = Mathf.LerpAngle(_yaw, carYaw, 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, yawSmooth)));

        Quaternion rot = Quaternion.Euler(0f, _yaw, 0f);
        Vector3 off = InCockpit ? cockpitOffset : offset;
        float lh = InCockpit ? cockpitLookHeight : lookHeight;
        float la = InCockpit ? cockpitLookAhead : lookAhead;
        // 速度感：高速视野外扩一点，低速收回，配合下压力曲线一起给"越快越紧"的观感
        float speedK = _car != null ? Mathf.Clamp01(_car.Speed / 95f) : 0f;
        float targetFov = AspectFov(InCockpit ? cockpitHorizontalFov : horizontalFov)
                          * Mathf.Lerp(1f, 1.075f, speedK * speedK);

        transform.position = target.position + rot * off;
        Vector3 lookAt = target.position + rot * new Vector3(0f, lh, la);
        transform.rotation = Quaternion.LookRotation(lookAt - transform.position, Vector3.up);

        if (_cam != null && Mathf.Abs(_cam.fieldOfView - targetFov) > 0.01f)
            _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, targetFov, dt * 6f);

        // 刹车前冲：踩死时镜头往前压一点点，制造减速的体感
        float brakeK = _car != null ? Mathf.Clamp01(_car.BrakeAmount) : 0f;
        if (brakeK > 0.02f)
            transform.position += transform.forward * (brakeK * 0.14f);

        // 撞击抖动：位移 + 旋转一起抖，手机上看非常明显
        if (_shake > 0.01f)
        {
            float a = _shake * (InCockpit ? 0.16f : 0.42f);
            transform.position += new Vector3(Random.Range(-a, a), Random.Range(-a, a) * 1.6f, Random.Range(-a, a)) * 0.9f;
            transform.rotation *= Quaternion.Euler(Random.Range(-a, a) * 5f, Random.Range(-a, a) * 5f, Random.Range(-a, a) * 4f);
            _shake = Mathf.MoveTowards(_shake, 0f, dt * 2.0f);
        }
    }

    /// <summary>保证竖屏（9:16）下水平视野不塌缩：按当前宽高比把水平 FOV 换算成垂直 FOV。</summary>
    float AspectFov(float horizontal)
    {
        float aspect = (float)Screen.width / Mathf.Max(1f, Screen.height);
        if (aspect <= 0.01f) aspect = 0.5625f;
        float v = 2f * Mathf.Atan(Mathf.Tan(horizontal * Mathf.Deg2Rad * 0.5f) / aspect) * Mathf.Rad2Deg;
        return Mathf.Clamp(v, 35f, 118f);
    }
}
