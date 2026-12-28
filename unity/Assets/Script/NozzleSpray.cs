using UnityEngine;

/// <summary>出料粒子：跟随喷嘴尖端、按设定方向发射，并由 SetEmitting 控制开关。</summary>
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
        if (_ps == null) { Debug.LogError("[NozzleSpray] 本物体上没有 ParticleSystem。", this); return; }

        if (forceWorldSpace)
        {
            var main = _ps.main;
            if (main.simulationSpace != ParticleSystemSimulationSpace.World)
                main.simulationSpace = ParticleSystemSimulationSpace.World;
        }

        if (autoPlay && !_ps.isPlaying) _ps.Play();

        if (warnIfScaled)
        {
            Vector3 ls = transform.lossyScale;
            if (!_warnedScale && (Mathf.Abs(ls.x - 1f) > 0.01f || Mathf.Abs(ls.y - 1f) > 0.01f || Mathf.Abs(ls.z - 1f) > 0.01f))
            {
                _warnedScale = true;
                Debug.LogWarning("[NozzleSpray] lossyScale=" + ls + "，粒子尺寸/速度会被同比例缩放。", this);
            }
        }

        if (logOnce)
        {
            var main = _ps.main;
            Debug.Log("[NozzleSpray] nozzle=" + (nozzle != null ? nozzle.name : "未连") +
                      " 世界坐标=" + (nozzle != null ? nozzle.position.ToString("F3") : "-") +
                      " 仿真空间=" + main.simulationSpace + " 播放中=" + _ps.isPlaying + " 最大粒子=" + main.maxParticles, this);
        }
    }

    void LateUpdate()
    {
        if (nozzle == null)
        {
            if (!_warnedNoNozzle) { _warnedNoNozzle = true; Debug.LogError("[NozzleSpray] nozzle 未绑定。", this); }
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

    public void SetEmitting(bool v)
    {
        emitting = v;
        if (_ps != null) { var em = _ps.emission; em.enabled = v; }
    }

    [ContextMenu("切换喷/停")]
    void ToggleEmit() { SetEmitting(!emitting); }
}
