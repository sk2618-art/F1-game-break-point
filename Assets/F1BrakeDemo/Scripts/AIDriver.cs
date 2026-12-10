using UnityEngine;

/// <summary>
/// AI 走线：沿预采样推荐速度表给油 / 收油，方向盘完全交给 CarController 的样条跟随。
/// 玩家车也挂这个脚本（AI 控方向 + 油门，玩家只刹车），只是玩家车不自动刹车。
/// P1 追加：aggression 驱动抽头超车（向内侧切线 + 短暂提速）。
/// </summary>
public class AIDriver : MonoBehaviour
{
    public CarController car;
    [Range(0.7f, 1.2f)] public float speedMultiplier = 1f;
    public float laneOffset = 0f;
    public float aggression = 1f;

    [Tooltip("AI 是否自己刹车。对手车开，玩家车关——刹车是玩家的操作。")]
    public bool autoBrakeEnabled = true;

    [Tooltip("AI 是否自己控制油门。玩家车关，油门由虚拟踏板线性给出。")]
    public bool controlThrottle = true;

    int _hint;
    float _attackTimer;
    float _attackCooldown;
    float _attackDir = 1f;

    public float AttackTimer => _attackTimer;
    public bool Attacking => _attackTimer > 0f;

    /// <summary>抽头：向赛道内侧切入，短时提速。</summary>
    public void TryAttack(float directionSign)
    {
        if (_attackCooldown > 0f) return;
        _attackDir = directionSign == 0f ? 1f : Mathf.Sign(directionSign);
        _attackTimer = 2.2f;
        _attackCooldown = 12f;
    }

    void FixedUpdate()
    {
        if (car == null || car.track == null) return;

        float dt = Time.fixedDeltaTime;
        if (_attackTimer > 0f) _attackTimer -= dt;
        if (_attackCooldown > 0f) _attackCooldown -= dt;

        float attackShift = Attacking ? -Mathf.Sign(laneOffset == 0f ? 1f : laneOffset) * 1.6f : 0f;
        // 横向偏移上限跟随赛道宽度（摩纳哥 9m 宽不能按 5.4m 切，会直接进墙）
        float laneLimit = Mathf.Max(0.6f, car.track.roadHalfWidth - 1.3f);
        // 玩家开了下压力手感时，横向偏移归 CarController 的玩家转向管，AI 不再抢写
        if (!(car.isPlayer && car.downforceFeel))
            car.lateralOffset = Mathf.Clamp(laneOffset + attackShift, -laneLimit, laneLimit);

        float progress = car.track.GetProgress(car.transform.position, ref _hint);
        float target = car.track.SpeedAt(progress) * speedMultiplier * (Attacking ? 1.04f : 1f);

        // 湿地限速：同一个 wetness 也管 AI —— AI 会主动按湿度收油（车线上更敢跑）
        if (car.wetness > 0.01f)
            target *= Mathf.Lerp(1f, 0.84f, Mathf.Clamp01(car.wetness));

        if (controlThrottle)
            car.throttleInput = Mathf.Clamp01((target - car.Speed) / 6f);
        car.autoBrake = autoBrakeEnabled && car.Speed > target + 1.2f
            ? Mathf.Clamp01((car.Speed - target) * 0.18f)
            : 0f;
    }
}
