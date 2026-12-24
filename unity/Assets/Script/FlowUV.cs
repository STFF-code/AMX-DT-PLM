using System.Reflection;
using UnityEngine;

[RequireComponent(typeof(MeshRenderer))]
[DefaultExecutionOrder(110)]   // 在 FiberTubeMesh(+100) 之后
public class FlowUV : MonoBehaviour
{
    [Header("速度来源")]
   
    public MonoBehaviour speedSource;
 
    public float gearSpeed = 10f;

   
    public float feedRatio = 85f / 22f;
   
    public float unitToMeter = 0.001f;

    [Header("渲染目标")]
  
    public Renderer target;
   
    public float uvTileLength = 0.02f;
   
    public float flowSign = -1f;
   
    public string textureProperty = "_BaseMap";
    
    public bool useMPB = true;

    [Header("程序化条纹")]
    public bool generateStripeTexture = true;
    public int stripeCount = 1;
    [Range(0f, 1f)] public float stripeContrast = 0.45f;
    [Range(0f, 1f)] public float stripeBrightness = 0.95f;

    [Header("调试")]
    public bool logSpeed = false;

    Renderer _r;
    MaterialPropertyBlock _mpb;
    Material _matInstance;
    Texture2D _tex;
    Vector4 _st = new Vector4(1f, 1f, 0f, 0f);
    float _offsetX;
    FieldInfo _gearField;
    bool _gearFieldSearched;
    int _logFrame;

    void Awake()
    {
        _r = target != null ? target : GetComponent<Renderer>();
        if (generateStripeTexture) _tex = BuildStripeTexture(Mathf.Max(0, stripeCount));
        _mpb = new MaterialPropertyBlock();
    }

    void Start()
    {
        Debug.Log(string.Format("[Flow] Start 目标={0} 贴图={1} MPB={2} 送丝系数={3:F3} 单位换算={4}",
            _r != null ? _r.name : "无", generateStripeTexture ? "程序化条纹" : "用材质自带", useMPB, feedRatio, unitToMeter), this);
    }

    void LateUpdate()
    {
        float gs = ReadGearSpeed();
        float metersPerSec = gs * feedRatio * unitToMeter;     
        _offsetX += flowSign * (metersPerSec * Time.deltaTime) / Mathf.Max(1e-4f, uvTileLength);

        Apply();

        if (logSpeed && Time.frameCount - _logFrame > 60)
        {
            _logFrame = Time.frameCount;
            Debug.Log(string.Format("[Flow] GearSpeed={0:F2} → 送丝={1:F2} mm/s，UV偏移={2:F2}", gs, gs * feedRatio, _offsetX), this);
        }
    }

    void Apply()
    {
        if (_r == null) return;
        _st = new Vector4(1f, 1f, _offsetX, 0f);

        if (useMPB)
        {
            _r.GetPropertyBlock(_mpb);
            _mpb.SetVector(textureProperty + "_ST", _st);
            if (_tex != null) _mpb.SetTexture(textureProperty, _tex);
            _r.SetPropertyBlock(_mpb);
        }
        else
        {
            // 注意：这条路径会创建材质实例
            if (_matInstance == null) _matInstance = _r.material;
            if (_tex != null) _matInstance.SetTexture(textureProperty, _tex);
            _matInstance.SetVector(textureProperty + "_ST", _st);
        }
    }

    float ReadGearSpeed()
    {
        if (speedSource != null)
        {
            if (!_gearFieldSearched)
            {
                _gearFieldSearched = true;
                _gearField = speedSource.GetType().GetField("GearSpeed", BindingFlags.Public | BindingFlags.Instance);
                if (_gearField == null)
                    Debug.LogWarning("[Flow] speedSource 上找不到 public float GearSpeed，改用脚本里的 gearSpeed。", this);
            }
            if (_gearField != null && _gearField.FieldType == typeof(float))
                return (float)_gearField.GetValue(speedSource);
        }
        return gearSpeed;
    }

    /// <summary>外部（数据源 / 手动）直接设转速。</summary>
    public void SetGearSpeed(float v) { gearSpeed = v; speedSource = null; }

    /// <summary>重置 UV 偏移。</summary>
    public void ResetOffset() { _offsetX = 0f; Apply(); }

    Texture2D BuildStripeTexture(int stripes)
    {
        const int w = 256, h = 4;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true, false);
        t.name = "FiberStripe_Procedural";
        t.wrapMode = TextureWrapMode.Repeat;
        t.filterMode = FilterMode.Bilinear;
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float v = stripeBrightness;
                if (stripes > 0)
                {
                    float u = (float)x / w;
                    float s = Mathf.Abs(Mathf.Sin(u * Mathf.PI * stripes));   // 0..1 的明暗带
                    v = Mathf.Lerp(stripeBrightness * (1f - stripeContrast), stripeBrightness, Mathf.Pow(s, 1.5f));
                }
                byte b = (byte)(Mathf.Clamp01(v) * 255f);
                px[y * w + x] = new Color32(b, b, b, 255);
            }
        }
        t.SetPixels32(px);
        t.Apply();
        return t;
    }
}

