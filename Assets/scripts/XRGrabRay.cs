using System;
using System.Collections;
using System.Collections.Generic;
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
    private static readonly List<XRGrabRay> ActiveRays = new List<XRGrabRay>();

    private XRGrabInteractable selectedGrab;
    private Rigidbody selectedBody;
    private Vector3 selectedVelocity;
    private bool manualSelection;
    private Renderer[] handRenderers;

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
        if (!ActiveRays.Contains(this))
            ActiveRays.Add(this);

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
        ActiveRays.Remove(this);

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

        Transform rayOrigin = rayInteractor.rayOriginTransform != null
            ? rayInteractor.rayOriginTransform
            : transform;

        Vector3 origin = rayOrigin.position;
        Vector3 direction = rayOrigin.forward;
        float maxDistance = rayInteractor.maxRaycastDistance > 0f
            ? rayInteractor.maxRaycastDistance
            : 5f;
        float radius = Mathf.Max(0.05f, rayInteractor.sphereCastRadius);

        // Do not depend on XRRayInteractor's hover state. If its internal
        // hover registration fails, the player sees no line at all. This cast
        // is the source of truth for the line and the grab target.
        RaycastHit[] hits = Physics.SphereCastAll(
            origin,
            radius,
            direction,
            maxDistance,
            rayInteractor.raycastMask,
            QueryTriggerInteraction.Ignore);

        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        RaycastHit hit = default;
        bool hasHit = false;
        XRGrabInteractable hitGrab = null;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null)
                continue;

            // Ignore the player rig and controller colliders.
            if (col.transform.IsChildOf(transform.root))
                continue;
            if (col.GetComponentInParent<CharacterController>() != null)
                continue;

            hit = hits[i];
            hasHit = true;
            hitGrab = col.GetComponentInParent<XRGrabInteractable>();
            break;
        }

        Vector3 endPoint = hasHit ? hit.point : origin + direction * maxDistance;
        bool hasTarget = hitGrab != null;
        bool heldByRay = rayInteractor.hasSelection;
        bool heldByDirect = directInteractor != null && directInteractor.hasSelection;
        bool anyHandHolding = AnyHandHolding();

        // No rays while either hand is holding something, and no ray unless
        // this ray actually points at a grabbable object.
        line.enabled = hasTarget && !heldByRay && !heldByDirect && !anyHandHolding;

        UpdateHandVisibility(heldByRay || heldByDirect);
        if (hasTarget)
        {
            line.startWidth = 0.008f;
            line.endWidth = 0.003f;
            line.SetPosition(0, origin);
            line.SetPosition(1, endPoint);
            line.startColor = lineColor;
            line.endColor = lineColor;
        }

        bool directNear = directInteractor != null && directInteractor.hasHover;

        if (!rayInteractor.hasSelection && pullAnchor != null)
            pullAnchor.position = endPoint;

        if (!directNear && !rayInteractor.hasSelection && hasTarget && hitGrab != pendingGrab)
        {
            RestorePendingMovement();
            pendingGrab = hitGrab;
            pendingGrab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        }

        if (!hasTarget || directNear)
            RestorePendingMovement();

        // While a far object is held, the hand's direct interactor must not
        // steal it or the object will drop and be pulled again in a loop.
        if (directInteractor != null)
            directInteractor.allowSelect = !rayInteractor.hasSelection;

        heldByDirect = directInteractor != null && directInteractor.hasSelection;

        // XRI's own ray hover can fail in some controller setups. Select the
        // target explicitly through the interaction manager so the pull works
        // even if XRRayInteractor did not register a hover.
        XRBaseController controller = rayInteractor.xrController;
        if (controller != null)
        {
            bool pressed = controller.selectInteractionState.active;

            rayInteractor.allowSelect = !directNear || rayInteractor.hasSelection;

            if (!pressed && rayInteractor.hasSelection && manualSelection)
            {
                var selected = rayInteractor.interactablesSelected;
                if (selected.Count > 0)
                {
                    var manager = rayInteractor.interactionManager;
                    if (manager != null)
                        manager.SelectExit(
                            (IXRSelectInteractor)rayInteractor,
                            selected[0]);
                }
            }
            else if (!directNear && !heldByDirect && pressed && !rayInteractor.hasSelection && hitGrab != null)
            {
                var manager = rayInteractor.interactionManager;
                if (manager != null)
                {
                    manualSelection = true;
                    manager.SelectEnter(
                        (IXRSelectInteractor)rayInteractor,
                        (IXRSelectInteractable)hitGrab);
                }
            }
        }
    }

    private void LateUpdate()
    {
        if (selectedGrab == null || selectedBody == null)
            return;

        // The native XRGrabInteractable + ray attach can still leave the body
        // moving under physics. Pin the selected object to the hand here, so
        // it cannot overshoot or fly through the player.
        selectedBody.isKinematic = true;
        selectedBody.useGravity = false;
        selectedBody.constraints = RigidbodyConstraints.None;

        Vector3 current = selectedGrab.transform.position;
        Vector3 target = GetHandPoint();
        Vector3 next = Vector3.MoveTowards(current, target, pullSpeed * Time.deltaTime);
        selectedVelocity = (next - current) / Mathf.Max(Time.deltaTime, 1f / 120f);
        selectedGrab.transform.position = next;

        // Once the object reaches the hand, hand it over to the normal direct
        // interactor. From that moment it behaves exactly like a normal grab.
        if (Vector3.Distance(next, target) <= 0.12f)
            TransferToDirect();
    }

    private void TransferToDirect()
    {
        if (selectedGrab == null || directInteractor == null)
            return;

        var grab = selectedGrab;
        var body = selectedBody;
        var manager = rayInteractor != null ? rayInteractor.interactionManager : null;
        if (manager == null)
            return;

        grab.trackPosition = true;
        grab.trackRotation = true;
        grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;

        if (body != null)
        {
            body.isKinematic = false;
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.None;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        directInteractor.allowSelect = true;

        // Objects use Single select mode. Temporarily allow a second selector so
        // the direct hand grab can be established before the ray releases; this
        // avoids a one-frame drop and the pull/drop loop.
        grab.selectMode = InteractableSelectMode.Multiple;
        manager.SelectEnter(
            (IXRSelectInteractor)directInteractor,
            (IXRSelectInteractable)grab);

        if (directInteractor.hasSelection)
        {
            if (rayInteractor.hasSelection)
                manager.SelectExit(
                    (IXRSelectInteractor)rayInteractor,
                    (IXRSelectInteractable)grab);

            grab.selectMode = InteractableSelectMode.Single;
            selectedGrab = null;
            selectedBody = null;
            selectedVelocity = Vector3.zero;
            manualSelection = false;
        }
        else
        {
            // Direct hand grab failed; keep the distance grab alive.
            grab.selectMode = InteractableSelectMode.Single;
            grab.trackPosition = false;
            grab.trackRotation = false;
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            if (body != null)
                body.isKinematic = true;
        }
    }

    private Vector3 GetHandPoint()
    {
        Transform hand = transform.parent != null ? transform.parent : transform;
        return hand.TransformPoint(0f, 0f, 0.03f);
    }

    private static bool AnyHandHolding()
    {
        for (int i = 0; i < ActiveRays.Count; i++)
        {
            var other = ActiveRays[i];
            if (other == null)
                continue;

            if (other.rayInteractor != null && other.rayInteractor.hasSelection)
                return true;
            if (other.directInteractor != null && other.directInteractor.hasSelection)
                return true;
        }

        return false;
    }

    private void UpdateHandVisibility(bool hide)
    {
        if (handRenderers == null || handRenderers.Length == 0)
        {
            Transform handRoot = transform.parent != null ? transform.parent : transform;
            var all = handRoot.GetComponentsInChildren<Renderer>(true);
            var result = new List<Renderer>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is LineRenderer)
                    continue;
                result.Add(all[i]);
            }
            handRenderers = result.ToArray();
        }

        for (int i = 0; i < handRenderers.Length; i++)
        {
            if (handRenderers[i] != null)
                handRenderers[i].enabled = !hide;
        }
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
        Vector3 handPoint = GetHandPoint();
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

        // If the direct interactor took over, this was a hand transfer, not a
        // real release. Do not restore gravity or velocity here.
        if (selectedGrab != null && directInteractor != null && directInteractor.hasSelection)
        {
            selectedGrab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            selectedGrab.trackPosition = true;
            selectedGrab.trackRotation = true;
            selectedGrab = null;
            selectedBody = null;
            selectedVelocity = Vector3.zero;
            manualSelection = false;
            pendingGrab = null;
            return;
        }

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
        manualSelection = false;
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
