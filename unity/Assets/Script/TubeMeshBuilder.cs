using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 沿 Catmull-Rom 曲线（严格穿过锚点）扫掠椭圆截面的管状网格。
/// 按弧长等距采样，平行传输取截面朝向；FiberTubeMesh 与 ResinTubeMesh 共用。
/// </summary>
class TubeMeshBuilder
{
    Vector3[] _verts;
    Vector2[] _uvs;
    int[] _tris;
    int _lastSeg = -1;
    int _lastSides = -1;

    /// <summary>最近一次生成的曲线总长（米）。</summary>
    public float PathLength { get; private set; }

    public void Build(Mesh mesh, Transform[] knots, float halfWidth, float halfThickness, float rollDeg,
        int ringSides, float uvTileLength, float segmentsPerMeter, int minSegments, int maxSegments, Vector3 upHint)
    {
        var pts = new List<Vector3>(knots != null ? knots.Length : 0);
        if (knots != null)
        {
            for (int i = 0; i < knots.Length; i++)
                if (knots[i] != null) pts.Add(knots[i].position);
        }
        if (pts.Count < 2) { mesh.Clear(); _lastSeg = -1; return; }

        // 先密集采样曲线并累积弧长，得到 (参数 t, 弧长) 查找表。
        int dense = Mathf.Clamp((pts.Count - 1) * 32, 128, 2048);
        var tabT = new float[dense + 1];
        var tabL = new float[dense + 1];
        float acc = 0f;
        Vector3 prevP = CatmullRom(pts, 0f);
        for (int i = 1; i <= dense; i++)
        {
            float t = (float)i / dense * (pts.Count - 1);
            Vector3 p = CatmullRom(pts, t);
            acc += Vector3.Distance(prevP, p);
            prevP = p;
            tabT[i] = t;
            tabL[i] = acc;
        }
        float totalLen = acc;
        if (totalLen < 1e-6f) { mesh.Clear(); _lastSeg = -1; return; }

        int seg = Mathf.Clamp(Mathf.RoundToInt(totalLen * Mathf.Max(1f, segmentsPerMeter)), minSegments, maxSegments);
        int sides = Mathf.Max(3, ringSides);

        // 按弧长等分取样，长短段分辨率一致。
        var samples = new Vector3[seg + 1];
        int cursor = 0;
        for (int s = 0; s <= seg; s++)
        {
            float target = totalLen * s / seg;
            while (cursor < dense && tabL[cursor + 1] < target) cursor++;
            float segLen = tabL[cursor + 1] - tabL[cursor];
            float f = segLen > 1e-9f ? (target - tabL[cursor]) / segLen : 0f;
            float t = Mathf.Lerp(tabT[cursor], tabT[cursor + 1], Mathf.Clamp01(f));
            samples[s] = CatmullRom(pts, t);
        }

        int vCount = (seg + 1) * sides;
        if (_verts == null || _verts.Length != vCount || _lastSides != sides)
        {
            _verts = new Vector3[vCount];
            _uvs = new Vector2[vCount];
            _tris = new int[seg * sides * 6];
        }
        if (_lastSeg != seg || _lastSides != sides) { mesh.Clear(); _lastSeg = seg; _lastSides = sides; }

        // 平行传输：初始法线取 upHint 在法平面上的投影，之后随切线旋转。
        Vector3 T = SafeDir(samples[1], samples[0], Vector3.forward);
        Vector3 N = Vector3.ProjectOnPlane(upHint, T);
        if (N.sqrMagnitude < 1e-8f) N = Vector3.ProjectOnPlane(Vector3.forward, T);
        if (N.sqrMagnitude < 1e-8f) N = Vector3.ProjectOnPlane(Vector3.right, T);
        N.Normalize();
        N = Quaternion.AngleAxis(rollDeg, T) * N;

        Vector3 prevT = T;
        float arc = 0f;
        for (int s = 0; s <= seg; s++)
        {
            if (s > 0)
            {
                Vector3 t = (s < seg) ? SafeDir(samples[s + 1], samples[s - 1], prevT) : SafeDir(samples[s], samples[s - 1], prevT);
                N = Quaternion.FromToRotation(prevT, t) * N;
                N = Vector3.ProjectOnPlane(N, t).normalized;
                prevT = t;
                arc += Vector3.Distance(samples[s - 1], samples[s]);
            }
            T = prevT;
            Vector3 B = Vector3.Cross(T, N).normalized;

            float u = arc / Mathf.Max(1e-4f, uvTileLength);
            for (int k = 0; k < sides; k++)
            {
                float a = 2f * Mathf.PI * k / sides;
                Vector3 off = N * (halfWidth * Mathf.Cos(a)) + B * (halfThickness * Mathf.Sin(a));
                int idx = s * sides + k;
                _verts[idx] = samples[s] + off;
                _uvs[idx] = new Vector2(u, (float)k / sides);
            }
        }

        int t2 = 0;
        for (int s = 0; s < seg; s++)
        {
            for (int k = 0; k < sides; k++)
            {
                int k2 = (k + 1) % sides;
                int a = s * sides + k;
                int b = s * sides + k2;
                int c = (s + 1) * sides + k;
                int d = (s + 1) * sides + k2;
                _tris[t2++] = a; _tris[t2++] = b; _tris[t2++] = c;
                _tris[t2++] = b; _tris[t2++] = d; _tris[t2++] = c;
            }
        }

        mesh.Clear();
        mesh.vertices = _verts;
        mesh.uv = _uvs;
        mesh.triangles = _tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        PathLength = totalLen;
    }

    static Vector3 CatmullRom(List<Vector3> p, float t)
    {
        int n = p.Count;
        int i = Mathf.FloorToInt(t);
        if (i >= n - 1) i = n - 2;
        if (i < 0) i = 0;
        float u = t - i;

        Vector3 p0 = p[Mathf.Max(0, i - 1)];
        Vector3 p1 = p[i];
        Vector3 p2 = p[i + 1];
        Vector3 p3 = p[Mathf.Min(n - 1, i + 2)];

        float u2 = u * u, u3 = u2 * u;
        return 0.5f * ((2f * p1) + (-p0 + p2) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 + (-p0 + 3f * p1 - 3f * p2 + p3) * u3);
    }

    static Vector3 SafeDir(Vector3 b, Vector3 a, Vector3 fallback)
    {
        Vector3 d = b - a;
        return d.sqrMagnitude > 1e-12f ? d.normalized : (fallback.sqrMagnitude > 1e-12f ? fallback.normalized : Vector3.forward);
    }
}
