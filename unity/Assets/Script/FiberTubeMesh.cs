using UnityEngine;

/// <summary>沿锚点生成纤维丝束的椭圆截面管状网格。</summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
[DefaultExecutionOrder(100)]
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

    /// <summary>当前曲线总长（米），供流动脚本读取。</summary>
    public float PathLength { get; private set; }

    [Header("采样")]
    public float segmentsPerMeter = 300f;
    public int minSegments = 8;
    public int maxSegments = 2000;

    public Vector3 upHint = Vector3.up;

    Mesh _mesh;
    readonly TubeMeshBuilder _builder = new TubeMeshBuilder();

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
        _builder.Build(_mesh, knots, halfWidth, halfThickness, rollDeg, ringSides, uvTileLength,
            segmentsPerMeter, minSegments, maxSegments, upHint);
        PathLength = _builder.PathLength;
    }
}
