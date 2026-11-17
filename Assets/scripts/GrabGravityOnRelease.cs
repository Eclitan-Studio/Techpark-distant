using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Keeps an object stable until it is grabbed, then gives it normal gravity
/// after release. The Rigidbody stays dynamic (like the paint brush setup),
/// but position/rotation are frozen until a grab starts.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(XRGrabInteractable))]
public class GrabGravityOnRelease : MonoBehaviour
{
    private Rigidbody body;
    private XRGrabInteractable grab;
    private readonly List<Collider> selfColliders = new List<Collider>();
    private readonly List<Collider> ignoredOtherColliders = new List<Collider>();

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        grab = GetComponent<XRGrabInteractable>();

        // Use the same movement mode as the paint brush. Throw remains on so
        // the object keeps its release velocity and falls naturally after
        // flying through the air.
        grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
        grab.throwOnDetach = true;

        // Dynamic body, but frozen so overlapping scene colliders cannot
        // launch it before the player grabs it.
        body.isKinematic = false;
        body.useGravity = true;
        body.constraints = RigidbodyConstraints.FreezeAll;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
    }

    private void OnEnable()
    {
        if (grab == null) grab = GetComponent<XRGrabInteractable>();
        if (grab != null)
        {
            grab.selectEntered.AddListener(OnSelectEntered);
            grab.selectExited.AddListener(OnSelectExited);
        }
    }

    private void OnDisable()
    {
        if (grab != null)
        {
            grab.selectEntered.RemoveListener(OnSelectEntered);
            grab.selectExited.RemoveListener(OnSelectExited);
        }
    }

    private void OnSelectEntered(SelectEnterEventArgs args)
    {
        if (body == null) return;

        body.constraints = RigidbodyConstraints.None;
        body.useGravity = false;

        // Far grabs use Instantaneous movement while the object is pulled to
        // the hand. Keeping the body kinematic prevents it from overshooting
        // and flying through the player.
        bool instantaneous = grab != null &&
            grab.movementType == XRBaseInteractable.MovementType.Instantaneous;
        body.isKinematic = instantaneous;

        if (!instantaneous)
        {
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        IgnoreOtherPropCollisions();
    }

    private void IgnoreOtherPropCollisions()
    {
        if (ignoredOtherColliders.Count > 0)
            return;

        selfColliders.Clear();
        var own = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < own.Length; i++)
        {
            if (own[i] != null && !own[i].isTrigger)
                selfColliders.Add(own[i]);
        }

        foreach (var other in FindObjectsOfType<XRGrabInteractable>(true))
        {
            if (other == null || other == grab)
                continue;

            foreach (var otherCollider in other.GetComponentsInChildren<Collider>(true))
            {
                if (otherCollider == null || otherCollider.isTrigger)
                    continue;

                ignoredOtherColliders.Add(otherCollider);

                for (int i = 0; i < selfColliders.Count; i++)
                    Physics.IgnoreCollision(selfColliders[i], otherCollider, true);
            }
        }
    }

    private void RestoreOtherPropCollisions()
    {
        for (int i = 0; i < selfColliders.Count; i++)
        {
            for (int j = 0; j < ignoredOtherColliders.Count; j++)
            {
                if (selfColliders[i] != null && ignoredOtherColliders[j] != null)
                    Physics.IgnoreCollision(selfColliders[i], ignoredOtherColliders[j], false);
            }
        }

        selfColliders.Clear();
        ignoredOtherColliders.Clear();
    }

    private void OnSelectExited(SelectExitEventArgs args)
    {
        if (body == null) return;

        // При захвате двумя руками ждём, пока предмет не отпустят полностью.
        if (grab != null && grab.isSelected) return;

        RestoreOtherPropCollisions();

        body.constraints = RigidbodyConstraints.None;
        body.isKinematic = false;
        body.useGravity = true;
        // Do not zero velocity here: XRGrabInteractable has already applied
        // the throw velocity, so the object flies onward and then falls.
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        // The next grab should use normal velocity tracking again.
        if (grab != null)
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
    }
}
