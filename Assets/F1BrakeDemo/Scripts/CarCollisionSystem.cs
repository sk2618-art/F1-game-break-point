using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 车-车碰撞：本 Demo 是样条驱动（车辆无 Collider、Rigidbody 为 kinematic），
/// 所以碰撞在 (progress, lateral) 空间做接触判定：纵向按车长、横向按车宽，
/// 重叠则横向互推 + 后车减速 + 双方按接近速度结算车损，保证"不能穿模"。
/// </summary>
public class CarCollisionSystem : MonoBehaviour
{
    public List<CarController> cars = new List<CarController>();
    public TrackSpline track;
    public bool logCollisions = true;

    /// <summary>碰撞回调（a, b, impact, closing）：HUD 提示 / 相机抖动 / 音效都从这里接。b 可能为 null（撞墙）。</summary>
    public static System.Action<CarController, CarController, float, float> Impact;

    readonly Dictionary<long, float> _cd = new Dictionary<long, float>();

    long Key(int i, int j) => i < j ? ((long)i << 32) | (uint)j : ((long)j << 32) | (uint)i;

    void FixedUpdate()
    {
        if (track == null || cars.Count < 2) return;
        float len = Mathf.Max(1f, track.totalLength);
        float dt = Time.fixedDeltaTime;

        if (_cd.Count > 0)
        {
            var keys = new List<long>(_cd.Keys);
            foreach (var k in keys)
            {
                float v = _cd[k] - dt;
                if (v <= 0f) _cd.Remove(k);
                else _cd[k] = v;
            }
        }

        for (int i = 0; i < cars.Count; i++)
        {
            CarController a = cars[i];
            if (a == null) continue;
            for (int j = i + 1; j < cars.Count; j++)
            {
                CarController b = cars[j];
                if (b == null) continue;
                if (a.Finished && b.Finished) continue;

                // 纵向间距（沿环，取最短方向）与横向间距
                float dpSigned = Mathf.DeltaAngle(a.Progress * 360f, b.Progress * 360f) / 360f * len;
                float dp = Mathf.Abs(dpSigned);
                float dl = a.Lateral - b.Lateral;

                float touchP = (a.CarLength + b.CarLength) * 0.5f * 0.55f;
                float touchL = (a.CarWidth + b.CarWidth) * 0.5f * 0.92f;
                if (dp > touchP || Mathf.Abs(dl) > touchL) continue;

                long key = Key(i, j);
                if (_cd.ContainsKey(key)) continue;
                _cd[key] = 0.25f;

                // 1) 横向互推 + 车头偏摆（刚体碰撞的可感知反馈：车身弹开、明显侧倾）
                float overlap = touchL - Mathf.Abs(dl);
                float sign = dl >= 0f ? 1f : -1f;
                float half = Mathf.Clamp(overlap * 0.5f + 0.25f, 0.15f, 2.0f);
                a.lateralOffset = Mathf.Clamp(a.lateralOffset + sign * half, -track.roadHalfWidth + 0.9f, track.roadHalfWidth - 0.9f);
                b.lateralOffset = Mathf.Clamp(b.lateralOffset - sign * half, -track.roadHalfWidth + 0.9f, track.roadHalfWidth - 0.9f);

                float yawKick = Mathf.Clamp(overlap * 3.5f, 0.5f, 9f);
                a.Kick(sign * 0.25f, -sign * yawKick);
                b.Kick(-sign * 0.25f, sign * yawKick);

                // 2) 后车减速（dpSigned>0 表示 b 在 a 前面）
                CarController rear = dpSigned > 0f ? a : b;
                CarController front = dpSigned > 0f ? b : a;
                float closing = Mathf.Max(0f, Mathf.Abs(rear.Speed - front.Speed));
                rear.ScaleSpeed(dp < touchP * 0.45f ? 0.45f : 0.72f);

                // 3) 双方车损：按接近速度 + 基础碰撞分档
                float impact = Mathf.Clamp(2.5f + closing * 0.55f, 2.5f, 45f);
                a.ApplyDamage(impact * 0.6f);
                b.ApplyDamage(impact * 0.6f);

                if (logCollisions)
                    Debug.Log(string.Format("[Crash] {0} × {1} dp={2:0.0}m dl={3:0.00}m closing={4:0.0}m/s → {5}",
                        a.name, b.name, dp, dl, closing, a.DamageText));

                if (Impact != null) Impact(a, b, impact, closing);
            }
        }

        // 4) 车-墙：配置里的护栏灵敏度参与判定
        for (int i = 0; i < cars.Count; i++)
        {
            CarController c = cars[i];
            if (c == null) continue;
            float limit = track.BarrierLimit - 0.35f;
            if (Mathf.Abs(c.Lateral) > limit && c.Speed > 12f)
            {
                float excess = Mathf.Abs(c.Lateral) - limit;
                c.ApplyDamage(excess * 6f + 1f);
                c.lateralOffset = Mathf.Clamp(c.lateralOffset, -track.roadHalfWidth, track.roadHalfWidth);
                c.Kick(-Mathf.Sign(c.Lateral) * 0.3f, -Mathf.Sign(c.Lateral) * 4f);
                if (Impact != null) Impact(c, null, excess * 6f + 1f, c.Speed);
            }
        }
    }
}
