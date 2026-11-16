using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Keyboard-only test mode for checking the distance grab without VR
/// controllers. Aim with the camera and press G to pull the target into the
/// hand/test point; press G again to release it with inertia.
/// </summary>
public class GrabRayTestMode : MonoBehaviour
{
    [SerializeField] private bool testModeEnabled = true;
    [SerializeField] private Camera aimCamera;
    [SerializeField] private float maxDistance = 8f;
    [SerializeField] private float aimRadius = 0.2f;
    [SerializeField] private float pullDuration = 0.28f;
    [SerializeField] private Vector3 holdOffset = new Vector3(0f, -0.12f, 0.45f);
    [SerializeField] private Color lineColor = new Color(0.55f, 0.55f, 0.55f, 0.9f);

    private LineRenderer line;
    private XRGrabInteractable hoveredGrab;
    private XRGrabInteractable heldGrab;
    private Rigidbody heldBody;
    private Coroutine pullRoutine;
    private Vector3 previousHoldPosition;
    private Vector3 holdVelocity;
    private bool holding;

    private void Awake()
    {
        if (aimCamera == null)
            aimCamera = Camera.main != null ? Camera.main : FindObjectOfType<Camera>();

        line = GetComponent<LineRenderer>();
        if (line == null)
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

        line.enabled = false;
    }

    private void Update()
    {
        if (!testModeEnabled || aimCamera == null)
            return;

        UpdateHoverAndLine();

        if (Input.GetKeyDown(KeyCode.G))
        {
            if (holding)
                ReleaseHeld();
            else if (hoveredGrab != null)
                BeginGrab(hoveredGrab);
        }

        if (holding && heldBody != null)
        {
            Vector3 current = heldBody.transform.position;
            holdVelocity = (current - previousHoldPosition) / Mathf.Max(Time.deltaTime, 1f / 120f);
            previousHoldPosition = current;
        }
    }

    private void UpdateHoverAndLine()
    {
        hoveredGrab = null;

        RaycastHit hit;
        bool hasHit = Physics.SphereCast(
            aimCamera.transform.position,
            aimRadius,
            aimCamera.transform.forward,
            out hit,
            maxDistance,
            ~0,
            QueryTriggerInteraction.Ignore);

        if (hasHit)
        {
            var grab = hit.collider != null
                ? hit.collider.GetComponentInParent<XRGrabInteractable>()
                : null;

            if (grab != null)
            {
                hoveredGrab = grab;
                line.enabled = true;
                line.SetPosition(0, aimCamera.transform.position + aimCamera.transform.forward * 0.2f);
                line.SetPosition(1, hit.point);
                line.startColor = lineColor;
                line.endColor = lineColor;
                return;
            }
        }

        if (!holding)
            line.enabled = false;
    }

    private void BeginGrab(XRGrabInteractable grab)
    {
        if (grab == null || holding)
            return;

        heldGrab = grab;
        heldBody = grab.GetComponent<Rigidbody>();
        if (heldBody == null)
            return;

        holding = true;
        hoveredGrab = null;
        line.enabled = true;

        heldBody.isKinematic = true;
        heldBody.useGravity = false;
        heldBody.constraints = RigidbodyConstraints.None;
        heldBody.velocity = Vector3.zero;
        heldBody.angularVelocity = Vector3.zero;

        previousHoldPosition = heldBody.transform.position;
        holdVelocity = Vector3.zero;

        if (pullRoutine != null)
            StopCoroutine(pullRoutine);

        pullRoutine = StartCoroutine(PullToHoldPoint());
    }

    private IEnumerator PullToHoldPoint()
    {
        Vector3 start = heldGrab.transform.position;
        float elapsed = 0f;

        while (elapsed < pullDuration && heldGrab != null)
        {
            elapsed += Time.deltaTime;
            Vector3 target = GetHoldPoint();
            heldGrab.transform.position = Vector3.Lerp(start, target, Mathf.Clamp01(elapsed / pullDuration));
            yield return null;
        }

        if (heldGrab != null)
            heldGrab.transform.position = GetHoldPoint();

        pullRoutine = null;
    }

    private Vector3 GetHoldPoint()
    {
        return aimCamera.transform.TransformPoint(holdOffset);
    }

    private void ReleaseHeld()
    {
        if (pullRoutine != null)
        {
            StopCoroutine(pullRoutine);
            pullRoutine = null;
        }

        if (heldBody != null)
        {
            heldBody.isKinematic = false;
            heldBody.useGravity = true;
            heldBody.constraints = RigidbodyConstraints.None;
            heldBody.velocity = Vector3.ClampMagnitude(holdVelocity, 6f);
            heldBody.angularVelocity = Vector3.zero;
            heldBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        heldGrab = null;
        heldBody = null;
        holding = false;
        line.enabled = false;
    }
}
