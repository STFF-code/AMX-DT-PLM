using UnityEngine;

[RequireComponent(typeof(ParticleSystem))]
[DefaultExecutionOrder(120)]
public class NozzleSpray : MonoBehaviour
{
    [Header("跟随目标")]
    public Transform nozzle;
    [Header("发射方向")]
    public Vector3 emitDirection = Vector3.down;
    public Vector3 localEmitAxis = Vector3.up;

    public bool controlRotation = true;
   
    public bool useNozzleRotation = false;
    [Header("开关")]
    public bool emitting = true;
    public bool autoPlay = true;
    [Header("保护")]
   
    public bool forceWorldSpace = true;
     public bool warnIfScaled = true;
    [Header("调试")]
    public bool logOnce = true;
    ParticleSystem _ps;
    bool _warnedNoNozzle;
    bool _warnedScale;
    void Awake() { _ps = GetComponent<ParticleSystem>(); }
    void Start()
    {
        if (_ps == null) { Debug.LogError("[Spray] 本物体上没有 ParticleSystem。", this); return; }
        //强制世界空间
        if (forceWorldSpace)
        {
            var main = _ps.main;
            if (main.simulationSpace != ParticleSystemSimulationSpace.World)
            {
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                Debug.Log("[Spray] 已把 Simulation Space 强制改为 World。", this);
            }
        }
        //自动播放
        if (autoPlay && !_ps.isPlaying) _ps.Play();
        //缩放保护
        if (warnIfScaled)
        {
            Vector3 ls = transform.lossyScale;
            if (!_warnedScale && (Mathf.Abs(ls.x - 1f) > 0.01f || Mathf.Abs(ls.y - 1f) > 0.01f || Mathf.Abs(ls.z - 1f) > 0.01f))
            {
                _warnedScale = true;
                Debug.LogWarning(string.Format("[Spray] 本物体 lossyScale={0}，不是 1 —— 粒子尺寸/速度会被同比例缩放。", ls), this);
            }
        }
        // 4) 一次性诊断
        if (logOnce)
        {
            var main = _ps.main;
            Debug.Log(string.Format("[Spray] nozzle={0} 世界坐标={1} 仿真空间={2} 播放中={3} 最大粒子={4}",
                nozzle != null ? nozzle.name : "未连",
                nozzle != null ? nozzle.position.ToString("F3") : "-",
                main.simulationSpace, _ps.isPlaying, main.maxParticles), this);
        }
    }
    void LateUpdate()
    {
        if (nozzle == null)
        {
            if (!_warnedNoNozzle) { _warnedNoNozzle = true; Debug.LogError("[Spray] 还没把 Anchor_Resin_07_TubeOut 拖到 Nozzle 槽。", this); }
            return;
        }
        if (_ps == null) return;
        transform.position = nozzle.position;
        if (controlRotation)
        {
            if (useNozzleRotation)
            {
                transform.rotation = nozzle.rotation;
            }
            else
            {
                Vector3 dir = emitDirection.sqrMagnitude > 1e-8f ? emitDirection.normalized : Vector3.down;
                Vector3 from = localEmitAxis.sqrMagnitude > 1e-8f ? localEmitAxis.normalized : Vector3.up;
                transform.rotation = Quaternion.FromToRotation(from, dir);
            }
        }
        var em = _ps.emission;
        if (em.enabled != emitting) em.enabled = emitting;
    }
    // ---------------- 对外接口 ----------------
    public void SetEmitting(bool v)
    {
        emitting = v;
        if (_ps != null) { var em = _ps.emission; em.enabled = v; }
    }
    [ContextMenu("切换喷/停")]
    void ToggleEmit() { SetEmitting(!emitting); }
    [ContextMenu("打印诊断")]
    void DumpDiag()
    {
        if (_ps == null) { Debug.Log("[Spray] 没有 ParticleSystem"); return; }
        var main = _ps.main; var em = _ps.emission; var col = _ps.collision; var shp = _ps.shape;
        Debug.Log(string.Format(
            "[Spray] 诊断：位置={0} 仿真={1} 播放={2} 发射开关={3} 每秒={4} Shape={5} 碰撞={6} 碰撞质量={7} 最大粒子={8}",
            transform.position.ToString("F3"), main.simulationSpace, _ps.isPlaying, em.enabled,
            em.rateOverTime.constant, shp.shapeType, col.enabled, col.quality, main.maxParticles), this);
    }
}