using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Enables the cabinet's solid collider at runtime so the player cannot walk
/// through it, while ignoring collisions between that cabinet collider and the
/// grabbable books stored inside it. Ignoring the pairs prevents the books from
/// being launched by the newly enabled collider; the books stay grabbable.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class CabinetCollisionSetup : MonoBehaviour
{
    [Tooltip("Solid collider that blocks the player. Falls back to the BoxCollider on this object.")]
    [SerializeField] private BoxCollider cabinetCollider;

    private void Awake()
    {
        if (cabinetCollider == null)
            cabinetCollider = GetComponent<BoxCollider>();

        if (cabinetCollider == null) return;

        // The collider is disabled in the authored scene so the overlaps it
        // creates do not cook anything before this setup runs.
        cabinetCollider.isTrigger = false;
        cabinetCollider.enabled = true;

        foreach (var collider in GetComponentsInChildren<Collider>(true))
        {
            if (collider == null || collider == cabinetCollider) continue;

            // Only books and other grabbable props get their collisions ignored.
            if (collider.GetComponentInParent<XRGrabInteractable>() == null) continue;

            Physics.IgnoreCollision(cabinetCollider, collider, true);
        }
    }
}
