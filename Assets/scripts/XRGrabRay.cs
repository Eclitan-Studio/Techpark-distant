using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Grey ray for far grabbing. The ray is shown only when it points at a
/// grabbable object. On select, the object is pulled from the hit point into
/// the controller hand over a short time.
/// </summary>
[RequireComponent(typeof(XRRayInteractor))]
public class XRGrabRay : MonoBehaviour
{
    [SerializeField] private XRRayInteractor rayInteractor;
    [SerializeField] private XRDirectInteractor directInteractor;
    [SerializeField] private Transform pullAnchor;
    [SerializeField] private LineRenderer line;
    [SerializeField] private float pullDuration = 0.28f;
    [SerializeField] private Color lineColor = new Color(0.55f, 0.55f, 0.55f, 0.9f);

    private Coroutine pullRoutine;

    private void Awake()
    {
        if (rayInteractor == null)
            rayInteractor = GetComponent<XRRayInteractor>();

        if (directInteractor == null)
            directInteractor = GetComponentInParent<XRDirectInteractor>();

        if (pullAnchor == null)
        {
            var anchorObject = new GameObject("Distance Grab Pull Anchor");
            pullAnchor = anchorObject.transform;
            pullAnchor.SetParent(transform, false);
        }

        pullAnchor.localPosition = Vector3.zero;
        pullAnchor.localRotation = Quaternion.identity;

        if (rayInteractor != null)
            rayInteractor.attachTransform = pullAnchor;

        if (line == null)
        {
            line = gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.startWidth = 0.003f;
            line.endWidth = 0.0015f;
            line.numCapVertices = 4;
            line.textureMode = LineTextureMode.Stretch;
            line.startColor = lineColor;
            line.endColor = lineColor;

            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
                line.material = new Material(shader);
        }
    }

    private void OnEnable()
    {
        if (rayInteractor != null)
            rayInteractor.selectEntered.AddListener(OnSelected);
    }

    private void OnDisable()
    {
        if (rayInteractor != null)
            rayInteractor.selectEntered.RemoveListener(OnSelected);
    }

    private void Update()
    {
        if (line == null || rayInteractor == null)
            return;

        RaycastHit hit;
        bool hasTarget =
            rayInteractor.TryGetCurrent3DRaycastHit(out hit) &&
            rayInteractor.interactablesHovered.Count > 0;

        line.enabled = hasTarget;

        if (hasTarget)
        {
            Transform origin = rayInteractor.rayOriginTransform != null
                ? rayInteractor.rayOriginTransform
                : transform;
            line.SetPosition(0, origin.position);
            line.SetPosition(1, hit.point);
            line.startColor = lineColor;
            line.endColor = lineColor;

            // Keep the future attach point at the ray hit until the grab
            // starts, so the object flies from where the ray points.
            if (!rayInteractor.hasSelection && pullAnchor != null)
                pullAnchor.position = hit.point;
        }

        // Near objects should stay with the direct interactor; far objects
        // use the ray. This avoids two interactors fighting over one grab.
        if (directInteractor != null)
            rayInteractor.allowSelect = !directInteractor.hasHover;
    }

    private void OnSelected(SelectEnterEventArgs args)
    {
        if (pullAnchor == null)
            return;

        RaycastHit hit;
        if (rayInteractor != null && rayInteractor.TryGetCurrent3DRaycastHit(out hit))
            pullAnchor.position = hit.point;

        if (pullRoutine != null)
            StopCoroutine(pullRoutine);

        pullRoutine = StartCoroutine(PullToHand());
    }

    private IEnumerator PullToHand()
    {
        Vector3 start = pullAnchor.position;
        Vector3 target = transform.TransformPoint(0f, 0f, 0.06f);
        float elapsed = 0f;

        while (elapsed < pullDuration)
        {
            elapsed += Time.deltaTime;
            pullAnchor.position = Vector3.Lerp(start, target, Mathf.Clamp01(elapsed / pullDuration));
            yield return null;
        }

        pullAnchor.position = target;
        pullRoutine = null;
    }
}
