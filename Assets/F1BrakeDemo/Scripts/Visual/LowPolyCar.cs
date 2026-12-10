using UnityEngine;

/// <summary>
/// 对手车低模：用基础几何体拼出 F1 轮廓（前翼/鼻锥/单体壳/侧箱/引擎盖/尾翼 + 4 轮），
/// 只做远处剪影识别，按车队色，不使用 54MB 的 glb 车模。
/// </summary>
public static class LowPolyCar
{
    public static Transform Build(Transform body, Color color)
    {
        Material paint = MaterialFactory.Create(color, 0.55f);
        Material carbon = MaterialFactory.Create(new Color(0.09f, 0.10f, 0.11f), 0.35f);

        Box(body, "Floor", new Vector3(1.55f, 0.06f, 3.0f), new Vector3(0f, 0.10f, -0.05f), carbon);
        Box(body, "Tub", new Vector3(1.28f, 0.40f, 1.95f), new Vector3(0f, 0.42f, -0.20f), paint);
        Box(body, "NoseMid", new Vector3(0.62f, 0.26f, 1.10f), new Vector3(0f, 0.34f, 1.30f), paint);
        Box(body, "NoseTip", new Vector3(0.34f, 0.16f, 0.50f), new Vector3(0f, 0.26f, 1.95f), paint);

        Box(body, "FWing", new Vector3(2.00f, 0.05f, 0.50f), new Vector3(0f, 0.10f, 2.15f), carbon);
        Box(body, "FWEndL", new Vector3(0.05f, 0.20f, 0.50f), new Vector3(-0.98f, 0.16f, 2.15f), paint);
        Box(body, "FWEndR", new Vector3(0.05f, 0.20f, 0.50f), new Vector3(0.98f, 0.16f, 2.15f), paint);

        Box(body, "PodL", new Vector3(0.44f, 0.34f, 1.55f), new Vector3(-0.62f, 0.40f, -0.35f), paint);
        Box(body, "PodR", new Vector3(0.44f, 0.34f, 1.55f), new Vector3(0.62f, 0.40f, -0.35f), paint);

        Box(body, "Cover", new Vector3(0.56f, 0.40f, 1.45f), new Vector3(0f, 0.52f, -1.05f), paint);
        Box(body, "Airbox", new Vector3(0.34f, 0.28f, 0.42f), new Vector3(0f, 0.78f, -0.55f), carbon);
        Box(body, "RWing", new Vector3(1.45f, 0.06f, 0.42f), new Vector3(0f, 0.95f, -1.82f), carbon);
        Box(body, "RWEndL", new Vector3(0.05f, 0.26f, 0.42f), new Vector3(-0.72f, 0.88f, -1.82f), paint);
        Box(body, "RWEndR", new Vector3(0.05f, 0.26f, 0.42f), new Vector3(0.72f, 0.88f, -1.82f), paint);

        var wing = new GameObject("FrontWingPivot");
        wing.transform.SetParent(body, false);
        wing.transform.localPosition = new Vector3(0f, 0.12f, 2.15f);
        return wing.transform;
    }

    static void Box(Transform parent, string name, Vector3 scale, Vector3 pos, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        Object.Destroy(go.GetComponent<Collider>());
    }
}
