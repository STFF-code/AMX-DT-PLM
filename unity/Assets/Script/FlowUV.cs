using UnityEngine;

/// <summary>
/// 通过材质 UV 偏移表现丝束/树脂流动。流动速度 = gearSpeed × feedRatio × unitToMeter（米/秒）。
/// 优先用 MaterialPropertyBlock，避免实例化共享材质。
/// </summary>
[RequireComponent(typeof(MeshRenderer))]
[DefaultExecutionOrder(110)]
public class FlowUV : MonoBehaviour
{
    [Header("速度")]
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
    float _offsetX;
    int _logFrame;

    void Awake()
    {
        _r = target != null ? target : GetComponent<Renderer>();
        if (generateStripeTexture) _tex = BuildStripeTexture(Mathf.Max(0, stripeCount));
        _mpb = new MaterialPropertyBlock();
    }

    void LateUpdate()
    {
        float gs = gearSpeed;
        float metersPerSec = gs * feedRatio * unitToMeter;
        _offsetX += flowSign * (metersPerSec * Time.deltaTime) / Mathf.Max(1e-4f, uvTileLength);

        Apply();

        if (logSpeed && Time.frameCount - _logFrame > 60)
        {
            _logFrame = Time.frameCount;
            Debug.Log(string.Format("[FlowUV] 转速={0:F2} → 送丝={1:F2} mm/s，UV 偏移={2:F2}", gs, gs * feedRatio, _offsetX), this);
        }
    }

    void Apply()
    {
        if (_r == null) return;
        var st = new Vector4(1f, 1f, _offsetX, 0f);

        if (useMPB)
        {
            _r.GetPropertyBlock(_mpb);
            _mpb.SetVector(textureProperty + "_ST", st);
            if (_tex != null) _mpb.SetTexture(textureProperty, _tex);
            _r.SetPropertyBlock(_mpb);
        }
        else
        {
            if (_matInstance == null) _matInstance = _r.material;
            if (_tex != null) _matInstance.SetTexture(textureProperty, _tex);
            _matInstance.SetVector(textureProperty + "_ST", st);
        }
    }

    /// <summary>设置转速（单位与 feedRatio/unitToMeter 匹配）。</summary>
    public void SetGearSpeed(float v) { gearSpeed = v; }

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
                    float s = Mathf.Abs(Mathf.Sin(u * Mathf.PI * stripes));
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
