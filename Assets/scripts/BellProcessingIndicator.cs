using UnityEngine;

/// <summary>
/// Keeps the golden bell pressed down while <see cref="ImageProcessor"/> is busy
/// and shows a player-facing loading ring above the bell. When processing ends,
/// the ring fades away and the bell is released so its spring animation lifts it.
/// </summary>
[DisallowMultipleComponent]
public class BellProcessingIndicator : MonoBehaviour
{
    [Header("References")]
    public ImageProcessor imageProcessor;
    public Transform bellRoot;
    public string bellNameFallback = "Predmeti/Zvon";

    [Header("Spinner")]
    public bool showSpinner = true;
    public float heightAboveBell = 0.17f;
    public float diameter = 0.24f;
    public float spinSpeed = 120f;
    public Color tint = Color.white;
    public float fadeInDuration = 0.18f;
    public float fadeOutDuration = 0.45f;

    [Header("Arc animation")]
    [Range(10f, 359f)]
    public float minArcDegrees = 30f;

    [Range(10f, 359f)]
    public float maxArcDegrees = 300f;

    [Min(0.2f)]
    public float arcCycleDuration = 2f;

    [Header("Bell state")]
    [Tooltip("Hold the bell down for the whole upload while the loading ring is visible.")]
    public bool lockBellDownWhileProcessing = true;
    public string bellDownParameter = "isDown";

    [Header("Debug")]
    public bool logStateChanges = true;
    public bool debugForceShow = false;

    private Animator _bellAnimator;
    private bool _hasBellParameter;
    private ProcessingSpinner _spinner;
    private bool _initialized;
    private bool _wasProcessing;
    private bool _warnedMissingAnimator;

    /// <summary>
    /// Creates the indicator automatically in any scene that contains an
    /// ImageProcessor, so the feature does not depend on manual scene wiring.
    /// A manually placed component is preferred when present.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreateAfterSceneLoad()
    {
        if (FindObjectOfType<BellProcessingIndicator>() != null) return;

        ImageProcessor processor = FindObjectOfType<ImageProcessor>();
        if (processor == null) return;

        GameObject bell = GameObject.Find("Predmeti/Zvon");
        if (bell == null) bell = GameObject.Find("Zvon");
        if (bell == null) return;

        GameObject host = new GameObject("[Bell Processing Indicator]");
        BellProcessingIndicator indicator = host.AddComponent<BellProcessingIndicator>();
        indicator.Configure(processor, bell.transform);
    }

    public void Configure(ImageProcessor processor, Transform bell)
    {
        imageProcessor = processor;
        bellRoot = bell;
        EnsureInitialized();
    }

    public void PreviewShowSpinner()
    {
        EnsureInitialized();
        if (_spinner != null) _spinner.Show();
    }

    public void PreviewHideSpinner()
    {
        EnsureInitialized();
        if (_spinner != null) _spinner.Hide();
    }

    private void Awake()
    {
        EnsureInitialized();
    }

    private void EnsureInitialized()
    {
        if (_initialized) return;

        if (imageProcessor == null)
        {
            imageProcessor = FindObjectOfType<ImageProcessor>();
        }

        if (bellRoot == null)
        {
            GameObject bell = GameObject.Find(bellNameFallback);
            if (bell == null) bell = GameObject.Find("Zvon");
            if (bell != null) bellRoot = bell.transform;
        }

        if (imageProcessor == null || bellRoot == null) return;

        if (_bellAnimator == null)
        {
            _bellAnimator = bellRoot.GetComponentInChildren<Animator>(true);
            if (_bellAnimator != null)
            {
                _hasBellParameter = HasBoolParameter(_bellAnimator, bellDownParameter);
            }
        }

        if (_bellAnimator == null && !_warnedMissingAnimator)
        {
            _warnedMissingAnimator = true;
            Debug.LogWarning("[BellProcessingIndicator] No Animator found on " + bellRoot.name +
                             " - the loading ring will show, but the bell will not be held down.");
        }

        if (showSpinner && _spinner == null)
        {
            GameObject spinnerHost = new GameObject("ProcessingSpinner");
            _spinner = spinnerHost.AddComponent<ProcessingSpinner>();

            Vector3 localPosition;
            float parentScale;
            ComputeBellTopAnchor(bellRoot, out localPosition, out parentScale);

            _spinner.diameter = diameter;
            _spinner.spinSpeed = spinSpeed;
            _spinner.tint = tint;
            _spinner.fadeInDuration = fadeInDuration;
            _spinner.fadeOutDuration = fadeOutDuration;
            _spinner.minArcDegrees = minArcDegrees;
            _spinner.maxArcDegrees = maxArcDegrees;
            _spinner.arcCycleDuration = arcCycleDuration;
            _spinner.Initialize(bellRoot, localPosition, parentScale);
        }

        _initialized = true;

        _wasProcessing = IsBusy();
        if (_wasProcessing)
        {
            if (_spinner != null) _spinner.Show();
            SetBellDown(true);
        }
    }

    private void Update()
    {
        if (!_initialized)
        {
            EnsureInitialized();
            if (!_initialized) return;
        }

        bool busy = IsBusy();

        if (busy != _wasProcessing)
        {
            _wasProcessing = busy;

            if (busy)
            {
                if (_spinner != null) _spinner.Show();
                SetBellDown(true);
                if (logStateChanges)
                {
                    Debug.Log("[BellProcessingIndicator] Processing started - loading ring visible, bell held down.");
                }
            }
            else
            {
                if (_spinner != null) _spinner.Hide();
                SetBellDown(false);
                if (logStateChanges)
                {
                    Debug.Log("[BellProcessingIndicator] Processing finished - loading ring hidden, bell released.");
                }
            }
        }

        // Re-assert the pressed state; the button's trigger logic must not release
        // the bell while the server is still working.
        if (_wasProcessing && lockBellDownWhileProcessing)
        {
            SetBellDown(true);
        }
    }

    private bool IsBusy()
    {
        if (debugForceShow) return true;
        return imageProcessor != null && imageProcessor.isProcessing;
    }

    private void SetBellDown(bool down)
    {
        if (_bellAnimator == null || !_hasBellParameter) return;
        if (_bellAnimator.GetBool(bellDownParameter) != down)
        {
            _bellAnimator.SetBool(bellDownParameter, down);
        }
    }

    private static bool HasBoolParameter(Animator animator, string parameterName)
    {
        AnimatorControllerParameter[] parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].name == parameterName &&
                parameters[i].type == AnimatorControllerParameterType.Bool)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Finds the top-center of the bell in its local space and lifts the anchor
    /// by the requested world-space offset. Uses renderer bounds so it keeps
    /// working if the bell model is tweaked.
    /// </summary>
    private void ComputeBellTopAnchor(Transform bell, out Vector3 localPosition, out float parentScale)
    {
        parentScale = Mathf.Max(0.0001f, Mathf.Abs(bell.lossyScale.y));

        Renderer[] renderers = bell.GetComponentsInChildren<Renderer>(true);
        bool hasBounds = false;
        Bounds bounds = new Bounds();

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null) continue;
            if (renderer is ParticleSystemRenderer ||
                renderer is TrailRenderer ||
                renderer is LineRenderer)
            {
                continue;
            }

            if (!hasBounds)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        if (!hasBounds)
        {
            localPosition = new Vector3(0f, 0.6f, 0f);
            return;
        }

        Vector3 worldTopCenter = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
        Vector3 local = bell.InverseTransformPoint(worldTopCenter);
        localPosition = new Vector3(
            local.x,
            local.y + heightAboveBell / parentScale,
            local.z);
    }

    private void OnDestroy()
    {
        if (_spinner != null)
        {
            Destroy(_spinner.gameObject);
        }
    }
}
