using UnityEngine;

/// <summary>
///
///   这是六轴绝对角驱动脚本，用来替换controlL1..controlL6（实验性阶段）的累加角度驱动。这是为接下来接受关节角值序列驱动做准备。
///   
///   设计约束：
///   1) 执行端要求喷嘴竖直向下。
///   2) nodeL*负责坐标系补偿，Link*承载关节角，初态时Link*的本地旋转应为(0,0,0)
///     
///   对外接口：
///   SetJointAnglesDeg(new float[]{Link1,a2,a3,a4,a6,0})   // 一次性写 6 个目标角
///   SetJointAngleDeg(1, -30f)                          // 只写某一轴
///   GetJointAnglesDeg()                                // 读当前 6 个角
///   ResetToZero()                                      // 字面意思
/// 
/// </summary>

[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public class RobotArmController : MonoBehaviour
{
    [System.Serializable]
    public class Joint
    {
        [Tooltip("关节名")]
        public string name = "Link1";

        public Transform target;

        [Tooltip("本地旋转轴")]
        public Vector3 localAxis = Vector3.forward;

        public float sign = 1f;

        [Tooltip("零位偏置")]
        public float zeroOffsetDeg = 0f;

        [Tooltip("零位时的基准旋转")]
        public Quaternion baseRotation = Quaternion.identity;

        [Tooltip("当前关节角")]
        public float currentDeg;
    }

    [Header("六轴")]
    public Joint[] joints = new Joint[6];

    [Header("腕部并联补偿")]
    public bool useWristCompensation = true;

    public int wristIndex = 4;

    public int[] wristFrom = new int[] { 1, 2 };

    public float wristConstDeg = -90f;

    [Header("调试")]

    public bool showDebugGUI = false;
    [Range(1f, 4f)]
    public float guiScale = 1.1f;  

    float[] _deg = new float[6];

    // ---------------- 生命周期 ----------------

    void Awake() { EnsureJoints(); }

    void Start()
    {
        SyncFromScene();
    }

    /// <summary>数据源在 Update 写目标角，在 LateUpdate 统一落地。</summary>
    void LateUpdate()
    {
        if (useWristCompensation && wristIndex >= 0 && wristIndex < 6)
        {
            float sum = 0f;
            for (int k = 0; k < wristFrom.Length; k++)
            {
                int i = wristFrom[k];
                if (i >= 0 && i < 6) sum += _deg[i];
            }
            _deg[wristIndex] = wristConstDeg - sum;
        }
        ApplyAll();
    }

    // ---------------- 对外接口 ----------------

    /// <summary>一次性写入 6 个目标关节角（度）。长度不足的轴忽略。</summary>
    public void SetJointAnglesDeg(float[] deg)
    {
        if (deg == null) return;
        int n = Mathf.Min(6, deg.Length);
        for (int i = 0; i < n; i++) _deg[i] = deg[i];
    }

    /// <summary>只写某一轴（0=Link1 … 5=A6）。</summary>
    public void SetJointAngleDeg(int index, float deg)
    {
        if (index >= 0 && index < 6) _deg[index] = deg;
    }

    /// <summary>读当前 6 个角。</summary>
    public float[] GetJointAnglesDeg() { return (float[])_deg.Clone(); }

    /// <summary>立即按当前关节角刷新一次（含腕部补偿）。Edit 模式调试与外部驱动都调它。</summary>
    public void ApplyNow()
    {
        if (useWristCompensation && wristIndex >= 0 && wristIndex < 6)
        {
            float sum = 0f;
            for (int k = 0; k < wristFrom.Length; k++)
            {
                int i = wristFrom[k];
                if (i >= 0 && i < 6) sum += _deg[i];
            }
            _deg[wristIndex] = wristConstDeg - sum;
        }
        ApplyAll();
    }

    /// <summary>六轴回零。</summary>
    public void ResetToZero()
    {
        for (int i = 0; i < 6; i++) _deg[i] = 0f;
        ApplyAll();
    }

    /// <summary>把场景里"当前实际姿态"读成角度。</summary>
    public void SyncFromScene()
    {
        EnsureJoints();
        for (int i = 0; i < 6; i++)
        {
            Joint j = joints[i];
            if (j == null || j.target == null) continue;
            _deg[i] = ProjectAngle(j);
            j.currentDeg = _deg[i];
        }
    }

    // ---------------- 内部实现 ----------------

    void ApplyAll()
    {
        for (int i = 0; i < 6; i++)
        {
            Joint j = joints[i];
            if (j == null || j.target == null ) continue;
            float applied = j.sign * (_deg[i] + j.zeroOffsetDeg);
            Vector3 axis = j.localAxis.sqrMagnitude > 1e-8f ? j.localAxis.normalized : Vector3.forward;
            // baseRotation * AngleAxis：先摆基准，再绕物体本地轴旋转，等价于 Space.Self
            j.target.localRotation = j.baseRotation * Quaternion.AngleAxis(applied, axis);
            j.currentDeg = _deg[i];
        }
    }

    /// <summary>把一个物体的本地旋转投影到指定本地轴上，得到角度（度，−180..180）。</summary>
    float ProjectAngle(Joint j)
    {
        Quaternion rel = Quaternion.Inverse(j.baseRotation) * j.target.localRotation;
        Vector3 axis = j.localAxis.sqrMagnitude > 1e-8f ? j.localAxis.normalized : Vector3.forward;
        float d = Vector3.Dot(new Vector3(rel.x, rel.y, rel.z), axis);
        float ang = 2f * Mathf.Atan2(d, rel.w) * Mathf.Rad2Deg;
        while (ang > 180f) ang -= 360f;
        while (ang < -180f) ang += 360f;
        // applied = sign * (deg + zero)  →  deg = ang / sign − zero
        float s = Mathf.Approximately(j.sign, 0f) ? 1f : j.sign;
        return ang / s - j.zeroOffsetDeg;
    }

    void EnsureJoints()
    {
        if (joints == null) joints = new Joint[6];
        if (joints.Length != 6) System.Array.Resize(ref joints, 6);
        for (int i = 0; i < 6; i++) if (joints[i] == null) joints[i] = new Joint();
    }

    [ContextMenu("初始化 6 个关节")]
    void EditorInitJoints()
    {
        EnsureJoints();
        joints[0].name = "Link1"; joints[0].localAxis = Vector3.forward;
        joints[1].name = "A2"; joints[1].localAxis = Vector3.right;
        joints[2].name = "A3"; joints[2].localAxis = Vector3.right;
        joints[3].name = "A4"; joints[3].localAxis = Vector3.up; 
        joints[4].name = "A5"; joints[4].localAxis = Vector3.right;
        joints[5].name = "A6"; joints[5].localAxis = Vector3.up;
        Debug.Log("[RobotArmController] 已初始化 6 轴，现需拖拽Link*建立引用。");
    }

    [ContextMenu("从场景读当前姿态")]
    void EditorSync() { SyncFromScene(); Debug.Log("[RobotArmController] 已从场景读取当前关节角。"); }

    // ---------------- 演示滑块 ----------------

    void OnGUI()
    {
        if (!showDebugGUI) return;

        // 想自适应分辨率就保留这一行；不需要的话直接写 float scale = guiScale;
        float scale = guiScale * Mathf.Clamp(Screen.height / 720f, 1f, 3f);

        Matrix4x4 prev = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        GUILayout.BeginArea(new Rect(10f, 10f, 300f, 250f), GUI.skin.box);
        GUILayout.Label("RobotArm 调试（单位：度）");
        for (int i = 0; i < 6; i++)
        {
            string nm = (joints != null && joints[i] != null && !string.IsNullOrEmpty(joints[i].name))
                ? joints[i].name : ("A" + (i + 1));
            GUILayout.BeginHorizontal();
            GUILayout.Label(nm, GUILayout.Width(28f));
            _deg[i] = GUILayout.HorizontalSlider(_deg[i], -180f, 180f);
            GUILayout.Label(_deg[i].ToString("F1"), GUILayout.Width(48f));
            GUILayout.EndHorizontal();
        }
        if (GUILayout.Button("六轴回零")) ResetToZero();
        GUILayout.EndArea();

        GUI.matrix = prev;   // 必须恢复，否则会影响其它脚本的 OnGUI
    }
}
