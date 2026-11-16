using System;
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
    [Header("=== TEST MODE WITHOUT VR ===")]
    [Tooltip("Включить тестовый режим. Наведи камеру на предмет и нажми G.")]
    public bool testModeEnabled = true;

    [Tooltip("Камера, которой игрок целится в тестовом режиме.")]
    [SerializeField] private Camera aimCamera;

    [Tooltip("Рука, из которой рисуется тестовый луч. Если пусто, будет найдена RightHand/LeftHand.")]
    [SerializeField] private Transform handRayOrigin;

    [SerializeField] private float maxDistance = 8f;
    [SerializeField] private float aimRadius = 0.2f;
    [SerializeField] private float pullDuration = 0.28f;
    [SerializeField] private Vector3 holdOffset = new Vector3(0f, -0.12f, 0.45f);
    [SerializeField] private Color lineColor = new Color(0.72f, 0.72f, 0.72f, 1f);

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

        if (handRayOrigin == null)
        {
            var rightHand = GameObject.FindGameObjectWithTag("RightHand");
            var leftHand = GameObject.FindGameObjectWithTag("LeftHand");
            if (rightHand != null)
                handRayOrigin = rightHand.transform;
            else if (leftHand != null)
                handRayOrigin = leftHand.transform;
        }

        line = GetComponent<LineRenderer>();
        if (line == null)
            line = gameObject.AddComponent<LineRenderer>();

        line.useWorldSpace = true;
        line.positionCount = 2;
        line.startWidth = 0.012f;
        line.endWidth = 0.005f;
        line.numCapVertices = 6;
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
        {
            if (line != null)
                line.enabled = false;
            return;
        }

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

        Vector3 origin = aimCamera.transform.position;
        Vector3 direction = aimCamera.transform.forward;
        Vector3 endpoint = origin + direction * maxDistance;

        // SphereCastAll is important here: a single SphereCast is stopped by
        // the player's own CharacterController before it can reach a prop.
        RaycastHit[] hits = Physics.SphereCastAll(
            origin,
            aimRadius,
            direction,
            maxDistance,
            ~0,
            QueryTriggerInteraction.Ignore);

        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null)
                continue;

            // Ignore the player rig, controllers and hand colliders.
            if (col.transform.IsChildOf(transform))
                continue;
            if (col.GetComponentInParent<CharacterController>() != null)
                continue;

            endpoint = hits[i].point;

            var grab = col.GetComponentInParent<XRGrabInteractable>();
            if (grab != null)
                hoveredGrab = grab;

            // The first non-player collider is the line endpoint, whether it
            // is a grabbable object or a wall/cabinet.
            break;
        }

        // Keep a visible grey test ray even when nothing is hovered.
        // The line starts from the actual hand/controller transform, not from
        // the camera axis; a line exactly along the camera looks like a dot.
        line.enabled = true;
        line.startWidth = 0.012f;
        line.endWidth = 0.005f;

        Vector3 handStart;
        if (handRayOrigin != null)
        {
            handStart = handRayOrigin.position + handRayOrigin.forward * 0.06f;
        }
        else
        {
            handStart = origin
                + aimCamera.transform.right * 0.18f
                - aimCamera.transform.up * 0.14f
                + direction * 0.25f;
        }

        line.SetPosition(0, handStart);
        line.SetPosition(1, endpoint);
        line.startColor = lineColor;
        line.endColor = lineColor;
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
