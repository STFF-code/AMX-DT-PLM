using UnityEngine;

/// <summary>用 LineRenderer 把锚点按顺序连成丝束；空锚点跳过。</summary>
[RequireComponent(typeof(LineRenderer))]
[DefaultExecutionOrder(100)]
public class FiberPathRenderer : MonoBehaviour
{
    [Header("路径锚点")]
    public Transform[] knots = new Transform[6];

    [Header("样式")]
    [Tooltip("丝束宽度（米）")]
    public float width = 0.0015f;
    public int cornerVertices = 4;
    public bool tileTexture = true;

    LineRenderer _lr;
    int _lastCount = -1;

    void Awake()
    {
        _lr = GetComponent<LineRenderer>();
        _lr.useWorldSpace = true;
        _lr.widthMultiplier = width;
        _lr.numCornerVertices = cornerVertices;
        _lr.numCapVertices = 2;
        _lr.textureMode = tileTexture ? LineTextureMode.Tile : LineTextureMode.Stretch;
        _lr.alignment = LineAlignment.View;
    }

    void LateUpdate() { Rebuild(); }

    [ContextMenu("现在刷新一次")]
    public void Rebuild()
    {
        if (_lr == null) _lr = GetComponent<LineRenderer>();
        if (knots == null) return;

        int n = 0;
        for (int i = 0; i < knots.Length; i++) if (knots[i] != null) n++;
        if (n < 2) { _lr.positionCount = 0; _lastCount = 0; return; }

        if (_lastCount != n) { _lr.positionCount = n; _lastCount = n; }
        _lr.widthMultiplier = width;
        int w = 0;
        for (int i = 0; i < knots.Length; i++)
        {
            if (knots[i] == null) continue;
            _lr.SetPosition(w++, knots[i].position);
        }
    }

    void OnDrawGizmos()
    {
        if (knots == null) return;
        Gizmos.color = new Color(1f, 0.55f, 0f, 1f);
        Vector3 prev = Vector3.zero;
        bool hasPrev = false;
        for (int i = 0; i < knots.Length; i++)
        {
            if (knots[i] == null) continue;
            Gizmos.DrawSphere(knots[i].position, 0.004f);
            if (hasPrev) Gizmos.DrawLine(prev, knots[i].position);
            prev = knots[i].position;
            hasPrev = true;
        }
    }
}
