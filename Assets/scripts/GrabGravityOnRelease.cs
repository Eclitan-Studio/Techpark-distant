using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Keeps an object stable until it is grabbed, then lets gravity act on it
/// after release. This prevents overlapping scene colliders from launching
/// objects at the start of Play Mode while still giving them normal gravity.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(XRGrabInteractable))]
public class GrabGravityOnRelease : MonoBehaviour
{
    private Rigidbody body;
    private XRGrabInteractable grab;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        grab = GetComponent<XRGrabInteractable>();

        // The object is kinematic on scene start, so gravity cannot pull it
        // through/into neighbouring colliders. Gravity is still enabled and
        // is used as soon as the object is released after a grab.
        body.isKinematic = true;
        body.useGravity = true;
        grab.throwOnDetach = false;

        // При захвате двигаем объект Transform-ом, а не физической
        // скоростью: так он не «дрожит» и не падает, пока его держат.
        grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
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
        body.isKinematic = true;
        body.useGravity = false;
        // Kinematic body velocity is unsupported; the body is moved
        // through its Transform while held.
    }

    private void OnSelectExited(SelectExitEventArgs args)
    {
        if (body == null) return;

        // При захвате двумя руками не включаем физику, пока предмет
        // всё ещё удерживается вторым интерактором.
        if (grab != null && grab.isSelected) return;

        // Drop with gravity, but without inheriting an accidental explosion
        // velocity from the physics frame in which the object was released.
        body.isKinematic = false;
        body.useGravity = true;
        body.velocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
    }
}
