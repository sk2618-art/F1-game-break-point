using UnityEngine;

/// <summary>
/// 撞车视觉特效（全部程序化：无贴图、无 Collider、无 Rigidbody，手写积分）。
///  · 轻微碰撞 → 前翼碳纤维碎片飞出
///  · 完全损毁 → 车轮脱落、翻滚、倒地
/// </summary>
public static class CrashFX
{
    static Mesh _debrisMesh;
    static Mesh _wheelMesh;
    static Material _shardMat;
    static Material _tyreMat;
    static Material _rimMat;
    static Material _holeMat;

    static Material HoleMat
    {
        get
        {
            if (_holeMat == null) _holeMat = MaterialFactory.Create(new Color(0.02f, 0.02f, 0.03f), 0.05f);
            return _holeMat;
        }
    }

    static Mesh DebrisMesh
    {
        get
        {
            if (_debrisMesh != null) return _debrisMesh;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _debrisMesh = go.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(go);
            return _debrisMesh;
        }
    }

    static Mesh WheelMesh
    {
        get
        {
            if (_wheelMesh != null) return _wheelMesh;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _wheelMesh = go.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(go);
            return _wheelMesh;
        }
    }

    static void EnsureMats(Color teamColor)
    {
        if (_shardMat == null)
            _shardMat = MaterialFactory.Create(Color.Lerp(teamColor, new Color(0.12f, 0.12f, 0.13f), 0.35f), 0.30f);
        if (_tyreMat == null)
            _tyreMat = MaterialFactory.Create(new Color(0.07f, 0.07f, 0.08f), 0.10f);
        if (_rimMat == null)
            _rimMat = MaterialFactory.Create(new Color(0.62f, 0.63f, 0.66f), 0.55f);
    }

    /// <summary>前翼被打掉一块：count 片碳纤维碎块向前上方飞散。</summary>
    public static void SpawnFrontWingDebris(CarController car, Color teamColor, int count = 5)
    {
        if (car == null) return;
        EnsureMats(teamColor);

        Vector3 fwd = car.transform.forward;
        Vector3 basePos = car.frontWingVisual != null
            ? car.frontWingVisual.position
            : car.transform.position + fwd * 2.1f + Vector3.up * 0.15f;

        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("WingShard" + i);
            go.transform.SetParent(null, true);
            go.transform.position = basePos + car.transform.right * Random.Range(-0.55f, 0.55f)
                                            + Vector3.up * Random.Range(-0.05f, 0.18f);
            go.transform.rotation = Random.rotation;
            float s = Random.Range(0.18f, 0.34f);
            go.transform.localScale = new Vector3(s * Random.Range(1f, 1.8f), s * 0.22f, s * Random.Range(0.8f, 1.4f));

            go.AddComponent<MeshFilter>().sharedMesh = DebrisMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = _shardMat;

            var d = go.AddComponent<DebrisPiece>();
            d.baseScale = go.transform.localScale;
            d.vel = fwd * (car.Speed * 0.18f + Random.Range(0.8f, 2.5f))
                    + Vector3.up * Random.Range(2.2f, 4.5f)
                    + car.transform.right * Random.Range(-2.2f, 2.2f);
            d.angVel = new Vector3(Random.Range(-540f, 540f), Random.Range(-540f, 540f), Random.Range(-540f, 540f));
            d.maxLife = Random.Range(1.2f, 1.8f);
            d.groundY = car.groundY;
        }
    }

    /// <summary>完全损毁：把一个前轮从车上甩出去，车身对应角同时塌一下。</summary>
    public static void DetachWheel(CarController car, bool frontLeft = true)
    {
        Debug.Log("[FX] 断轮调用 pivots=" + (car != null && car.wheelPivots != null ? car.wheelPivots.Length : 0));
        if (car == null || car.wheelPivots == null || car.wheelPivots.Length < 4) return;
        EnsureMats(car.body != null && car.body.GetComponent<Renderer>() != null
            ? car.body.GetComponent<Renderer>().sharedMaterial.color
            : Color.gray);

        int idx = frontLeft ? 0 : 1;
        Transform pivot = car.wheelPivots[idx];
        if (pivot == null) return;

        Vector3 worldPos = pivot.position;
        Vector3 localPos = pivot.localPosition;

        // 1) 把车模上这一角的轮胎藏掉（glb 轮胎可能是 MeshRenderer 也可能是 SkinnedMeshRenderer）
        int hidden = 0;
        var rends = car.body != null ? car.body.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
        for (int i = 0; i < rends.Length; i++)
        {
            var r = rends[i];
            if (r == null || !r.enabled) continue;
            if ((r.bounds.center - worldPos).sqrMagnitude < 0.85f * 0.85f) { r.enabled = false; hidden++; }
        }
        // 车模是一整块烘焙网格（6 个按材质分组的 Object，没有独立轮子节点），
        // 单个轮子无法按节点隐藏 → 用一个略大的哑光黑"空轮辋"罩住原来的轮胎。
        var cover = new GameObject("WheelCover");
        cover.transform.SetParent(car.body, false);
        cover.transform.localPosition = localPos;
        cover.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        cover.transform.localScale = new Vector3(0.94f, 0.27f, 0.94f);
        cover.AddComponent<MeshFilter>().sharedMesh = WheelMesh;
        cover.AddComponent<MeshRenderer>().sharedMaterial = HoleMat;

        Debug.Log("[FX] 断轮：藏掉 " + hidden + " 个渲染器，pivot=" + (pivot != null));

        // 2) 换成会翻滚的脱轮胎
        var go = new GameObject("DetachedWheel");
        Vector3 sideDir = car.transform.right * (localPos.x > 0f ? 1f : -1f);
        go.transform.position = worldPos + sideDir * 0.35f;
        go.transform.rotation = Quaternion.Euler(0f, car.transform.eulerAngles.y, 0f);
        go.AddComponent<MeshFilter>().sharedMesh = WheelMesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = _tyreMat;
        go.transform.localScale = new Vector3(0.74f, 0.15f, 0.74f);
        go.transform.Rotate(0f, 0f, 90f, Space.Self);

        var rim = new GameObject("Rim");
        rim.transform.SetParent(go.transform, false);
        rim.transform.localPosition = new Vector3(0f, 0.16f, 0f);
        rim.transform.localScale = new Vector3(0.58f, 0.012f, 0.58f);
        rim.AddComponent<MeshFilter>().sharedMesh = WheelMesh;
        rim.AddComponent<MeshRenderer>().sharedMaterial = _rimMat;

        Vector3 outDir = sideDir;
        var w = go.AddComponent<DebrisPiece>();
        w.baseScale = go.transform.localScale;
        w.vel = outDir * Random.Range(3.5f, 6f) + car.transform.forward * (car.Speed * 0.55f) + Vector3.up * Random.Range(2.5f, 5f);
        w.angVel = new Vector3(Random.Range(-260f, 260f), Random.Range(-160f, 160f), Random.Range(320f, 520f));
        w.maxLife = 4.5f;
        w.groundY = car.groundY;
        w.restTilt = true;

        // 3) 该轮停转 + 车身这一角塌陷（断轴感）
        pivot.gameObject.SetActive(false);
        var list = new System.Collections.Generic.List<Transform>(car.wheelVisuals);
        for (int i = list.Count - 1; i >= 0; i--)
            if (list[i] == null || list[i].IsChildOf(pivot) || list[i] == pivot) list.RemoveAt(i);
        car.wheelVisuals = list.ToArray();

        car.DamageSagY = 0.12f;      // 车身这一角塌下去（ApplyVisual 里实际应用）
    }
}

/// <summary>单片碎块 / 脱轮胎：抛物 + 落地衰减 + 结尾缩小销毁。</summary>
public class DebrisPiece : MonoBehaviour
{
    public Vector3 vel, angVel, baseScale;
    public float maxLife = 1.5f, groundY = 0.02f, life;
    public bool restTilt;          // 轮胎：落地后侧倒
    bool _landed;

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        life += dt;

        vel.y -= 9.8f * dt;
        Vector3 p = transform.position + vel * dt;
        float floor = groundY + 0.12f;
        if (p.y < floor)
        {
            p.y = floor;
            vel.y = Mathf.Abs(vel.y) * 0.26f;
            vel.x *= 0.55f; vel.z *= 0.55f;
            angVel *= 0.55f;
            if (!_landed && restTilt) { _landed = true; angVel = new Vector3(0f, 60f, 0f); }
        }
        transform.position = p;
        transform.Rotate(angVel * dt, Space.Self);

        if (restTilt && _landed)
        {
            // 侧倒：绕自身 Z 轴慢慢躺平
            Vector3 e = transform.eulerAngles;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(90f, e.y, e.z), dt * 3f);
        }

        float fadeFrom = maxLife * 0.65f;
        float k = life < fadeFrom ? 1f : Mathf.Clamp01(1f - (life - fadeFrom) / Mathf.Max(0.01f, maxLife - fadeFrom));
        transform.localScale = baseScale * Mathf.Max(0.05f, k);

        if (life >= maxLife) Destroy(gameObject);
    }
}
