using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 车模 LOD：对 glb 车模做顶点聚类（vertex clustering）抽面，
/// 生成 LOD1（约 4 万面）/ LOD2（约 8 千面）两档，用 LODGroup 按屏幕占比切换。
/// 原模型保留为 LOD0，座舱近景仍是满精度。
/// </summary>
public static class CarLod
{
    // 目标三角面（整台车），按各 mesh 面数占比分配
    const int Lod1Tris = 40000;
    const int Lod2Tris = 8000;

    static readonly Dictionary<string, Mesh> _cache = new Dictionary<string, Mesh>();

    public static void Apply(Transform modelRoot)
    {
        if (modelRoot == null) return;
        var renderers = modelRoot.GetComponentsInChildren<MeshRenderer>();
        if (renderers.Length == 0) return;

        int total = 0;
        foreach (var r in renderers)
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) total += mf.sharedMesh.triangles.Length / 3;
        }
        if (total < Lod1Tris * 2) return;   // 面数本来就不多，不折腾

        var lod1 = BuildLevel(modelRoot, renderers, total, Lod1Tris, "LOD1");
        var lod2 = BuildLevel(modelRoot, renderers, total, Lod2Tris, "LOD2");
        if (lod1.Count == 0 || lod2.Count == 0) return;

        var group = modelRoot.GetComponent<LODGroup>();
        if (group == null) group = modelRoot.gameObject.AddComponent<LODGroup>();
        group.SetLODs(new[]
        {
            new LOD(0.32f, renderers),   // 近景：原模型
            new LOD(0.11f, lod1.ToArray()),
            new LOD(0.028f, lod2.ToArray()),
            new LOD(0.004f, new Renderer[0])   // 极远直接剔除
        });
        group.RecalculateBounds();

        int t1 = CountTris(lod1), t2 = CountTris(lod2);
        Debug.Log("[CarLod] LOD 就绪：LOD0=" + total + " tris, LOD1=" + t1 + " tris, LOD2=" + t2 + " tris");
    }

    static int CountTris(List<Renderer> rs)
    {
        int t = 0;
        foreach (var r in rs)
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) t += mf.sharedMesh.triangles.Length / 3;
        }
        return t;
    }

    static List<Renderer> BuildLevel(Transform root, MeshRenderer[] src, int totalTris, int targetTris, string tag)
    {
        var container = new GameObject(tag);
        container.transform.SetParent(root, false);

        var outList = new List<Renderer>();
        Matrix4x4 toRoot = root.worldToLocalMatrix;

        foreach (var mr in src)
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;

            var mesh = mf.sharedMesh;
            int meshTris = mesh.triangles.Length / 3;
            if (meshTris <= 0) continue;

            int meshTarget = Mathf.Max(120, Mathf.RoundToInt(targetTris * (float)meshTris / Mathf.Max(1, totalTris)));
            Mesh simplified = SimplifyCached(mesh, meshTarget, tag);
            if (simplified == null) continue;

            var go = new GameObject(mr.name + "_" + tag);
            go.transform.SetParent(container.transform, false);

            Matrix4x4 m = toRoot * mr.transform.localToWorldMatrix;
            go.transform.localPosition = m.GetColumn(3);
            go.transform.localRotation = m.rotation;
            go.transform.localScale = m.lossyScale;

            var nmf = go.AddComponent<MeshFilter>();
            nmf.sharedMesh = simplified;
            var nmr = go.AddComponent<MeshRenderer>();
            nmr.sharedMaterials = mr.sharedMaterials;
            nmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            nmr.receiveShadows = false;
            nmr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            outList.Add(nmr);
        }
        return outList;
    }

    static Mesh SimplifyCached(Mesh src, int targetTris, string tag)
    {
        string key = tag + "|" + src.name + "|" + src.vertexCount + "|" + src.triangles.Length + "|" + targetTris;
        if (_cache.TryGetValue(key, out Mesh cached) && cached != null) return cached;

        int origTris = src.triangles.Length / 3;
        if (origTris <= targetTris) return src;

        // 二分搜索格子大小，命中目标面数 ±30%
        Mesh best = null;
        int bestErr = int.MaxValue;
        float lo = 0.002f, hi = 0.6f;
        for (int i = 0; i < 9; i++)
        {
            float cell = (i == 0) ? 0.02f : Mathf.Sqrt(lo * hi);
            var m = Cluster(src, cell);
            if (m == null) { lo = cell * 1.5f; continue; }
            int t = m.triangles.Length / 3;
            int err = Mathf.Abs(t - targetTris);
            if (err < bestErr) { bestErr = err; best = m; }
            if (t > targetTris) lo = cell; else hi = cell;
            if (err < targetTris * 0.25f) break;
        }
        if (best != null) _cache[key] = best;
        return best;
    }

    /// <summary>顶点聚类抽面：按格子合并顶点，丢弃退化三角形，保留 submesh 划分。</summary>
    static Mesh Cluster(Mesh src, float cell)
    {
        Vector3[] v = src.vertices;
        if (v.Length == 0) return null;
        Vector2[] uv = src.uv;
        int[] tris = src.triangles;
        int subCount = Mathf.Max(1, src.subMeshCount);

        var cellIndex = new Dictionary<Vector3Int, int>(v.Length / 2);
        var sumPos = new List<Vector3>(v.Length / 2);
        var sumUv = new List<Vector2>(v.Length / 2);
        var count = new List<int>(v.Length / 2);
        var remap = new int[v.Length];

        float inv = 1f / Mathf.Max(0.0001f, cell);
        for (int i = 0; i < v.Length; i++)
        {
            var key = new Vector3Int(
                Mathf.RoundToInt(v[i].x * inv),
                Mathf.RoundToInt(v[i].y * inv),
                Mathf.RoundToInt(v[i].z * inv));
            if (!cellIndex.TryGetValue(key, out int idx))
            {
                idx = sumPos.Count;
                cellIndex.Add(key, idx);
                sumPos.Add(v[i]);
                sumUv.Add(uv != null && i < uv.Length ? uv[i] : Vector2.zero);
                count.Add(1);
            }
            else
            {
                sumPos[idx] += v[i];
                if (uv != null && i < uv.Length) sumUv[idx] += uv[i];
                count[idx]++;
            }
            remap[i] = idx;
        }

        int newCount = sumPos.Count;
        if (newCount < 16 || newCount >= v.Length) return null;

        var nv = new Vector3[newCount];
        var nuv = new Vector2[newCount];
        for (int i = 0; i < newCount; i++)
        {
            nv[i] = sumPos[i] / count[i];
            nuv[i] = sumUv[i] / count[i];
        }

        var subLists = new List<int>[subCount];
        for (int s = 0; s < subCount; s++) subLists[s] = new List<int>();

        int cursor = 0;
        for (int s = 0; s < subCount; s++)
        {
            int len = (int)src.GetIndexCount(s);
            var dst = subLists[s];
            for (int k = 0; k + 2 < len; k += 3)
            {
                int a = remap[tris[cursor + k]];
                int b = remap[tris[cursor + k + 1]];
                int c = remap[tris[cursor + k + 2]];
                if (a == b || b == c || a == c) continue;   // 退化
                dst.Add(a); dst.Add(b); dst.Add(c);
            }
            cursor += len;
        }

        var mesh = new Mesh();
        mesh.name = src.name + "_lod";
        if (newCount > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.vertices = nv;
        mesh.uv = nuv;
        mesh.subMeshCount = subCount;
        for (int s = 0; s < subCount; s++)
            mesh.SetTriangles(subLists[s], s, false);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
