using UnityEngine;

/// <summary>
/// 
/// 使用 LineRenderer 把 6 个锚点连成丝。
///
/// </summary>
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

    LineRenderer lr;
    int _lastCount = -1;

    void Awake()
    {
        lr = GetComponent<LineRenderer>();
        lr.useWorldSpace = true;              // 关键：坐标按世界空间给，不受父级缩放影响
        lr.widthMultiplier = width;
        lr.numCornerVertices = cornerVertices;
        lr.numCapVertices = 2;
        lr.textureMode = tileTexture ? LineTextureMode.Tile : LineTextureMode.Stretch;
        lr.alignment = LineAlignment.View;
    }

    void LateUpdate() { Rebuild(); }

    /// <summary>按当前锚点重建折线。</summary>
    [ContextMenu("现在刷新一次")]
    public void Rebuild()
    {
        if (lr == null) lr = GetComponent<LineRenderer>();
        if (knots == null) return;

        // 只统计"已填"的锚点：空槽会被跳过。
        int n = 0;
        for (int i = 0; i < knots.Length; i++) if (knots[i] != null) n++;
        if (n < 2) { lr.positionCount = 0; _lastCount = 0; return; }

        if (_lastCount != n) { lr.positionCount = n; _lastCount = n; }
        lr.widthMultiplier = width;

        int w = 0;
        for (int i = 0; i < knots.Length; i++)
        {
            if (knots[i] == null) continue;
            lr.SetPosition(w, knots[i].position);   // 世界坐标
            w++;
        }
    }

    // 在 Scene 视图里把锚点画出来。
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
