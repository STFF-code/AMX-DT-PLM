using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 把锚点串成平滑曲线。
///
/// 曲线：Catmull-Rom 插值，严格穿过每个锚点，一阶连续。
///
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
[DefaultExecutionOrder(100)]   // 在机械臂(-100)/传动(-50)之后
public class FiberTubeMesh : MonoBehaviour
{
    public Transform[] knots = new Transform[0];

    [Header("截面（米）")]
    public float halfWidth = 0.00075f;
    public float halfThickness = 0.000075f;
    public int ringSides = 8;
   
    public float rollDeg = 0f;

    [Header("UV")]
   
    public float uvTileLength = 0.02f;

    /// <summary>当前曲线总长（米）。Rebuild 时更新，供流动脚本读取。</summary>
    public float PathLength { get; private set; }

    [Header("采样")]
   
    public float segmentsPerMeter = 300f;
    public int minSegments = 8;
   
    public int maxSegments = 2000;

    public Vector3 upHint = Vector3.up;

    Mesh _mesh;
    Vector3[] _verts;
    Vector2[] _uvs;
    int[] _tris;
    int _lastSeg = -1;
    int _lastSides = -1;

    void Awake()
    {
        _mesh = new Mesh { name = "FiberTube" };
        _mesh.MarkDynamic();
        GetComponent<MeshFilter>().mesh = _mesh;
    }

    void LateUpdate() { Rebuild(); }

    [ContextMenu("现在重建一次")]
    public void Rebuild()
    {
        if (_mesh == null) Awake();

        //收集有效锚点（世界坐标）
        var pts = new List<Vector3>(knots.Length);
        for (int i = 0; i < knots.Length; i++)
            if (knots[i] != null) pts.Add(knots[i].position);
        if (pts.Count < 2) { _mesh.Clear(); _lastSeg = -1; return; }


        int dense = Mathf.Clamp((pts.Count - 1) * 32, 128, 2048);
        var tabT = new float[dense + 1];
        var tabL = new float[dense + 1];
        float acc = 0f;
        Vector3 prevP = CatmullRom(pts, 0f);
        tabT[0] = 0f; tabL[0] = 0f;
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
        if (totalLen < 1e-6f) { _mesh.Clear(); _lastSeg = -1; return; }

        //按弧长决定段数，并按弧长均分取样（长段和短段分辨率一致）
        int seg = Mathf.Clamp(Mathf.RoundToInt(totalLen * Mathf.Max(1f, segmentsPerMeter)), minSegments, maxSegments);
        int sides = Mathf.Max(3, ringSides);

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

        //分配/复用缓冲
        int vCount = (seg + 1) * sides;
        if (_verts == null || _verts.Length != vCount || _lastSides != sides)
        {
            _verts = new Vector3[vCount];
            _uvs = new Vector2[vCount];
            _tris = new int[seg * sides * 6];
        }
        if (_lastSeg != seg || _lastSides != sides) { _mesh.Clear(); _lastSeg = seg; _lastSides = sides; }

        //平行传输坐标系
        Vector3 T = SafeDir(samples[1], samples[0], Vector3.forward);
        Vector3 N = Vector3.ProjectOnPlane(upHint, T);
        if (N.sqrMagnitude < 1e-8f) N = Vector3.ProjectOnPlane(Vector3.forward, T);
        if (N.sqrMagnitude < 1e-8f) N = Vector3.ProjectOnPlane(Vector3.right, T);
        N.Normalize();

        Quaternion roll = Quaternion.AngleAxis(rollDeg, T);
        N = roll * N;

        Vector3 prevT = T;
        float arc = 0f;
        for (int s = 0; s <= seg; s++)
        {
            if (s > 0)
            {
                Vector3 t = (s < seg) ? SafeDir(samples[s + 1], samples[s - 1], prevT) : SafeDir(samples[s], samples[s - 1], prevT);
                //把上一帧的法线随切线一起转过去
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

        _mesh.Clear();
        _mesh.vertices = _verts;
        _mesh.uv = _uvs;
        _mesh.triangles = _tris;
        _mesh.RecalculateNormals();
        _mesh.RecalculateBounds();
        PathLength = totalLen;
    }

    // Catmull-Rom：穿过所有控制点，一阶连续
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

