using UnityEngine;

/// <summary>
/// World-space loading ring that always turns its face towards the player.
/// The ring is drawn procedurally in the shader so its arc can grow and shrink
/// smoothly while the whole ring rotates, similar to a Material progress spinner.
/// </summary>
[DisallowMultipleComponent]
public class ProcessingSpinner : MonoBehaviour
{
    [Header("Look")]
    [Tooltip("World-space diameter of the ring in meters.")]
    public float diameter = 0.24f;

    [Tooltip("Degrees per second around the view axis. Positive = clockwise in view.")]
    public float spinSpeed = 120f;

    [Tooltip("Tint applied to the grayscale ring.")]
    public Color tint = Color.white;

    [Range(0.04f, 0.30f)]
    [Tooltip("Ring stroke width as a fraction of the diameter.")]
    public float ringThickness = 0.13f;

    [Range(0f, 1f)]
    [Tooltip("Brightness of the light end of the ring.")]
    public float lightBrightness = 0.90f;

    [Range(0f, 1f)]
    [Tooltip("Brightness of the dark end of the ring.")]
    public float darkBrightness = 0.60f;

    [Header("Arc animation")]
    [Range(10f, 359f)]
    [Tooltip("Shortest arc length while the spinner is animating.")]
    public float minArcDegrees = 30f;

    [Range(10f, 359f)]
    [Tooltip("Longest arc length while the spinner is animating.")]
    public float maxArcDegrees = 300f;

    [Min(0.2f)]
    [Tooltip("Seconds for one full grow/shrink cycle.")]
    public float arcCycleDuration = 2f;

    [Header("Animation")]
    public float fadeInDuration = 0.18f;
    public float fadeOutDuration = 0.45f;

    [Range(0.5f, 1f)]
    [Tooltip("Scale the ring starts at when it pops in.")]
    public float appearScale = 0.85f;

    private MeshRenderer _renderer;
    private Mesh _mesh;
    private Material _material;
    private Camera _camera;

    private float _baseScale = 1f;
    private float _alpha;
    private float _alphaTarget;
    private float _spinAngle;
    private float _shownAt = -1f;
    private bool _visible;
    private bool _built;
    private int _prewarmFrames;

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int ArcStartId = Shader.PropertyToID("_ArcStart");
    private static readonly int ArcLengthId = Shader.PropertyToID("_ArcLength");
    private static readonly int InnerRadiusId = Shader.PropertyToID("_InnerRadius");
    private static readonly int OuterRadiusId = Shader.PropertyToID("_OuterRadius");
    private static readonly int LightId = Shader.PropertyToID("_Light");
    private static readonly int DarkId = Shader.PropertyToID("_Dark");

    public bool IsVisible
    {
        get { return _visible; }
    }

    private void OnEnable()
    {
        Application.onBeforeRender += OnBeforeRenderBillboard;
    }

    private void OnDisable()
    {
        Application.onBeforeRender -= OnBeforeRenderBillboard;
    }

    private void OnBeforeRenderBillboard()
    {
        UpdateBillboard();
    }

    /// <summary>Builds the visual and parents it under the bell.</summary>
    public void Initialize(Transform parent, Vector3 localPosition, float parentScale)
    {
        Build();
        if (!_built) return;

        transform.SetParent(parent, false);
        transform.localPosition = localPosition;

        // Keep the requested diameter in world units even if the anchor is scaled.
        _baseScale = diameter / Mathf.Max(0.0001f, Mathf.Abs(parentScale));
        transform.localScale = Vector3.one * _baseScale;

        ResolveCamera();
        PrewarmShader();
    }

    /// <summary>
    /// Draws the quad once with almost zero alpha so the runtime material/shader
    /// is uploaded before the ring is actually needed. Without this the first
    /// appearance can hitch the VR compositor.
    /// </summary>
    private void PrewarmShader()
    {
        if (_renderer == null || _material == null) return;

        _material.SetFloat(AlphaId, 0.001f);
        _renderer.enabled = true;
        _prewarmFrames = 1;
    }

    public void Show()
    {
        Build();
        if (!_built) return;

        _visible = true;
        _alphaTarget = 1f;
        _shownAt = Time.unscaledTime;

        if (_renderer != null)
        {
            _renderer.enabled = true;
        }
    }

    public void Hide()
    {
        _alphaTarget = 0f;
    }

    private void Update()
    {
        if (!_built) return;

        // One hidden frame right after creation: let the GPU upload the material.
        if (_prewarmFrames > 0)
        {
            _prewarmFrames--;
            if (_prewarmFrames == 0 && !_visible && _renderer != null)
            {
                _renderer.enabled = false;
            }
            return;
        }

        if (!_visible && _alpha <= 0.001f)
        {
            if (_renderer != null && _renderer.enabled) _renderer.enabled = false;
            return;
        }

        float dt = Time.unscaledDeltaTime;
        _spinAngle = Mathf.Repeat(_spinAngle + spinSpeed * dt, 360f);

        float duration = _alphaTarget > _alpha ? fadeInDuration : fadeOutDuration;
        _alpha = duration > 0.0001f
            ? Mathf.MoveTowards(_alpha, _alphaTarget, dt / duration)
            : _alphaTarget;

        if (_material != null)
        {
            _material.SetFloat(AlphaId, _alpha);
            _material.SetColor(ColorId, tint);
        }

        if (_renderer != null)
        {
            _renderer.enabled = _alpha > 0.001f;
        }

        if (_alphaTarget <= 0f && _alpha <= 0.001f)
        {
            _visible = false;
            _shownAt = -1f;
            if (_renderer != null) _renderer.enabled = false;
            return;
        }

        // Colab-style arc: the head runs forward, then the tail catches up.
        float cycleSeconds = Mathf.Max(0.2f, arcCycleDuration);
        float elapsed = Mathf.Max(0f, Time.unscaledTime - _shownAt);
        float cycles = elapsed / cycleSeconds;
        int wholeCycles = Mathf.FloorToInt(cycles);
        float arcT = cycles - wholeCycles;

        float minRad = minArcDegrees * Mathf.Deg2Rad;
        float maxRad = maxArcDegrees * Mathf.Deg2Rad;
        float span = maxRad - minRad;
        float baseStart = wholeCycles * span;

        float arcStart;
        float arcLength;
        if (arcT < 0.5f)
        {
            // Head extends forward while the tail stays put.
            float grow = SmoothStep01(0f, 1f, arcT * 2f);
            arcStart = baseStart;
            arcLength = Mathf.Lerp(minRad, maxRad, grow);
        }
        else
        {
            // Head stays put while the tail catches up from behind.
            float shrink = SmoothStep01(0f, 1f, (arcT - 0.5f) * 2f);
            arcLength = Mathf.Lerp(maxRad, minRad, shrink);
            arcStart = baseStart + (maxRad - arcLength);
        }

        if (_material != null)
        {
            _material.SetFloat(ArcStartId, arcStart);
            _material.SetFloat(ArcLengthId, arcLength);
        }

        // Small pop when the ring appears, then settle at full size.
        float scale = 1f;
        if (_shownAt >= 0f && fadeInDuration > 0.0001f)
        {
            float t = Mathf.Clamp01((Time.unscaledTime - _shownAt) / fadeInDuration);
            scale = Mathf.Lerp(appearScale, 1f, Mathf.SmoothStep(0f, 1f, t));
        }

        transform.localScale = Vector3.one * (_baseScale * scale);
    }

    private void LateUpdate()
    {
        UpdateBillboard();
    }

    private void UpdateBillboard()
    {
        if (!_built || _renderer == null || !_renderer.enabled) return;

        ResolveCamera();
        if (_camera == null) return;

        Vector3 toCamera = _camera.transform.position - transform.position;
        if (toCamera.sqrMagnitude < 0.000001f) return;

        Vector3 forward = toCamera.normalized;
        Vector3 up = Vector3.up;
        if (Mathf.Abs(Vector3.Dot(forward, up)) > 0.999f)
        {
            up = _camera.transform.up;
        }

        // Look at the player, then roll around the local view axis.
        transform.rotation = Quaternion.LookRotation(forward, up) *
                             Quaternion.Euler(0f, 0f, _spinAngle);
    }

    private void ResolveCamera()
    {
        if (_camera != null && _camera.isActiveAndEnabled) return;

        _camera = Camera.main;
        if (_camera != null) return;

        Camera[] cameras = Camera.allCameras;
        for (int i = 0; i < cameras.Length; i++)
        {
            if (cameras[i] != null && cameras[i].isActiveAndEnabled &&
                cameras[i].cameraType == CameraType.Game)
            {
                _camera = cameras[i];
                return;
            }
        }
    }

    private void Build()
    {
        if (_built) return;
        _built = true;

        Shader shader = Shader.Find("Techpark/ProcessingSpinnerRing");
        if (shader == null)
        {
            shader = Resources.Load<Shader>("ProcessingSpinner/SpinnerRing");
        }
        if (shader == null)
        {
            Debug.LogError("[ProcessingSpinner] Shader 'Techpark/ProcessingSpinnerRing' was not found.");
            enabled = false;
            return;
        }

        MeshFilter meshFilter = gameObject.AddComponent<MeshFilter>();
        _mesh = BuildQuadMesh();
        meshFilter.sharedMesh = _mesh;

        _renderer = gameObject.AddComponent<MeshRenderer>();
        _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        _renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

        _material = new Material(shader);
        _material.name = "ProcessingSpinnerRing (Runtime)";
        _material.SetColor(ColorId, tint);
        _material.SetFloat(AlphaId, 0f);
        _material.SetFloat(ArcStartId, 0f);
        _material.SetFloat(ArcLengthId, maxArcDegrees * Mathf.Deg2Rad);
        _material.SetFloat(InnerRadiusId, Mathf.Clamp(0.92f - ringThickness * 2f, 0.05f, 0.95f));
        _material.SetFloat(OuterRadiusId, 0.92f);
        _material.SetFloat(LightId, ColorSpaceBrightness(lightBrightness));
        _material.SetFloat(DarkId, ColorSpaceBrightness(darkBrightness));
        _renderer.sharedMaterial = _material;
        _renderer.enabled = false;
    }

    /// <summary>Converts an inspector sRGB brightness for a linear color-space project.</summary>
    private static float ColorSpaceBrightness(float gamma)
    {
        gamma = Mathf.Clamp01(gamma);
        return QualitySettings.activeColorSpace == ColorSpace.Linear
            ? Mathf.GammaToLinearSpace(gamma)
            : gamma;
    }

    private static Mesh BuildQuadMesh()
    {
        Mesh mesh = new Mesh();
        mesh.name = "ProcessingSpinnerQuad";
        mesh.vertices = new Vector3[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3( 0.5f, -0.5f, 0f),
            new Vector3( 0.5f,  0.5f, 0f),
            new Vector3(-0.5f,  0.5f, 0f)
        };
        mesh.uv = new Vector2[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f)
        };
        mesh.normals = new Vector3[]
        {
            Vector3.forward,
            Vector3.forward,
            Vector3.forward,
            Vector3.forward
        };
        mesh.triangles = new int[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// Normalized smoothstep (the GLSL edge function). Unity's
    /// Mathf.SmoothStep interpolates between two values instead, so it cannot be
    /// used for mask falloff.
    /// </summary>
    private static float SmoothStep01(float edge0, float edge1, float value)
    {
        float t = Mathf.Clamp01((value - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    private void OnDestroy()
    {
        if (_material != null) Destroy(_material);
        if (_mesh != null) Destroy(_mesh);
    }
}
