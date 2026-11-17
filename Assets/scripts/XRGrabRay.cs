using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Grey ray for far grabbing. The ray is shown only when it points at a
/// grabbable object. Far grabs use an instantaneous hold while the object is
/// pulled to the hand, so physics cannot overshoot and fly through the player.
/// </summary>
[RequireComponent(typeof(XRRayInteractor))]
public class XRGrabRay : MonoBehaviour
{
    [SerializeField] private XRRayInteractor rayInteractor;
    [SerializeField] private XRDirectInteractor directInteractor;
    [SerializeField] private Transform pullAnchor;
    [SerializeField] private LineRenderer line;
    [SerializeField] private float pullDuration = 0.28f;
    [SerializeField] private float pullSpeed = 12f;
    [SerializeField] private Color lineColor = new Color(0.72f, 0.72f, 0.72f, 1f);

    private Coroutine pullRoutine;
    private XRGrabInteractable pendingGrab;
    private XRGrabInteractable selectedGrab;
    private Rigidbody selectedBody;
    private Vector3 selectedVelocity;
    private int pinFrames;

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
            line = gameObject.AddComponent<LineRenderer>();

        line.useWorldSpace = true;
        line.positionCount = 2;
        line.startWidth = 0.008f;
        line.endWidth = 0.003f;
        line.numCapVertices = 6;
        line.textureMode = LineTextureMode.Stretch;
        line.startColor = lineColor;
        line.endColor = lineColor;
        line.enabled = false;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader != null)
            line.material = new Material(shader);
    }

    private void OnEnable()
    {
        if (rayInteractor != null)
        {
            rayInteractor.selectEntered.AddListener(OnSelected);
            rayInteractor.selectExited.AddListener(OnSelectExited);
            rayInteractor.hoverEntered.AddListener(OnHoverEntered);
            rayInteractor.hoverExited.AddListener(OnHoverExited);
        }
    }

    private void OnDisable()
    {
        if (rayInteractor != null)
        {
            rayInteractor.selectEntered.RemoveListener(OnSelected);
            rayInteractor.selectExited.RemoveListener(OnSelectExited);
            rayInteractor.hoverEntered.RemoveListener(OnHoverEntered);
            rayInteractor.hoverExited.RemoveListener(OnHoverExited);
        }
    }

    private void OnHoverEntered(HoverEnterEventArgs args)
    {
        var grab = args.interactableObject as XRGrabInteractable;
        if (grab == null)
            return;

        RestorePendingMovement();
        pendingGrab = grab;
        // Set the movement mode before the select action can start the grab.
        pendingGrab.movementType = XRBaseInteractable.MovementType.Instantaneous;
    }

    private void OnHoverExited(HoverExitEventArgs args)
    {
        if (rayInteractor != null && rayInteractor.hasSelection)
            return;

        RestorePendingMovement();
    }

    private void Update()
    {
        if (line == null || rayInteractor == null)
            return;

        RaycastHit hit;
        bool hasHit = rayInteractor.TryGetCurrent3DRaycastHit(out hit);
        XRGrabInteractable hitGrab = null;
        if (hasHit && hit.collider != null)
            hitGrab = hit.collider.GetComponentInParent<XRGrabInteractable>();

        bool hasTarget = hasHit && (hitGrab != null || rayInteractor.interactablesHovered.Count > 0);

        bool directNear = directInteractor != null && directInteractor.hasHover;
        line.enabled = hasTarget;

        if (hasTarget)
        {
            Transform origin = rayInteractor.rayOriginTransform != null
                ? rayInteractor.rayOriginTransform
                : transform;
            line.startWidth = 0.008f;
            line.endWidth = 0.003f;
            line.SetPosition(0, origin.position);
            line.SetPosition(1, hit.point);
            line.startColor = lineColor;
            line.endColor = lineColor;

            // Keep the future attach point at the ray hit until the grab
            // starts, so the object flies from where the ray points.
            if (!rayInteractor.hasSelection && pullAnchor != null)
                pullAnchor.position = hit.point;

            if (!directNear && !rayInteractor.hasSelection && hitGrab != null)
            {
                if (hitGrab != pendingGrab)
                {
                    RestorePendingMovement();
                    pendingGrab = hitGrab;
                    // The object is far away; an instantaneous hold makes the
                    // pull follow the anchor exactly and stop in the hand.
                    pendingGrab.movementType = XRBaseInteractable.MovementType.Instantaneous;
                }
            }
        }
        else
        {
            RestorePendingMovement();
        }

        if (directNear)
            RestorePendingMovement();

        // Near objects should stay with the direct interactor; far objects
        // use the ray. This avoids two interactors fighting over one grab.
        if (directInteractor != null)
            rayInteractor.allowSelect = !directNear;
    }

    private void LateUpdate()
    {
        if (selectedGrab == null || selectedBody == null)
            return;

        pinFrames++;

        // The native XRGrabInteractable + ray attach can still leave the body
        // moving under physics. Pin the selected object to the hand here, so
        // it cannot overshoot or fly through the player.
        selectedBody.isKinematic = true;
        selectedBody.useGravity = false;
        selectedBody.constraints = RigidbodyConstraints.None;

        Vector3 current = selectedGrab.transform.position;
        Vector3 target = transform.TransformPoint(0f, 0f, 0.08f);
        Vector3 next = Vector3.MoveTowards(current, target, pullSpeed * Time.deltaTime);
        selectedVelocity = (next - current) / Mathf.Max(Time.deltaTime, 1f / 120f);
        selectedGrab.transform.position = next;
    }

    private void OnSelected(SelectEnterEventArgs args)
    {
        selectedGrab = args.interactableObject as XRGrabInteractable;
        if (selectedGrab != null)
        {
            pendingGrab = null;
            selectedGrab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            // XRGrabInteractable and the custom pin must not both move the
            // body. Let this component own the position while it is selected.
            selectedGrab.trackPosition = false;
            selectedGrab.trackRotation = false;
            selectedBody = selectedGrab.GetComponent<Rigidbody>();
        }

        if (pullAnchor == null)
            return;

        // Set the attach point directly to the hand. Pulling the anchor through
        // a coroutine while XRGrabInteractable is also moving the body caused
        // the object to overshoot and fly away in VR.
        Vector3 handPoint = transform.TransformPoint(0f, 0f, 0.06f);
        pullAnchor.position = handPoint;

        if (pullRoutine != null)
        {
            StopCoroutine(pullRoutine);
            pullRoutine = null;
        }
    }

    private void OnSelectExited(SelectExitEventArgs args)
    {
        if (pullRoutine != null)
        {
            StopCoroutine(pullRoutine);
            pullRoutine = null;
        }

        if (pullAnchor != null)
            pullAnchor.localPosition = Vector3.zero;

        if (selectedGrab != null)
        {
            selectedGrab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            selectedGrab.trackPosition = true;
            selectedGrab.trackRotation = true;
            selectedGrab = null;
        }

        if (selectedBody != null)
        {
            selectedBody.isKinematic = false;
            selectedBody.useGravity = true;
            selectedBody.constraints = RigidbodyConstraints.None;
            selectedBody.velocity = Vector3.ClampMagnitude(selectedVelocity, 5f);
            selectedBody.angularVelocity = Vector3.zero;
            selectedBody = null;
        }

        selectedVelocity = Vector3.zero;
        pendingGrab = null;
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

    private void RestorePendingMovement()
    {
        if (pendingGrab == null)
            return;

        pendingGrab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
        pendingGrab = null;
    }
}
