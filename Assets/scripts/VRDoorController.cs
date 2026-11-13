using UnityEngine;

public class VRDoorController : MonoBehaviour
{
    [Header("Настройки")]
    public Transform doorTransform;               // сама дверь, которую нужно вращать
    public float openAngle = 90f;                 // на сколько градусов открыть дверь
    public float speed = 2f;                      // скорость открытия/закрытия

    private bool isOpen = false;
    private bool isMoving = false;
    private Quaternion closedRotation;
    private Quaternion openedRotation;
    private Vector3 closedLeafCenterLocal;

    void Start()
    {
        if (doorTransform == null)
            doorTransform = transform.parent;

        if (doorTransform == null)
        {
            Debug.LogWarning("[VRDoorController] Не назначен doorTransform.", this);
            enabled = false;
            return;
        }

        closedRotation = doorTransform.localRotation;
        CaptureClosedLeafCenter();
    }

    private void OnTriggerEnter(Collider other)
    {
        if ((!other.CompareTag("RightHand") && !other.CompareTag("LeftHand")) || isMoving) return;

        isOpen = !isOpen;
        StopAllCoroutines();

        if (isOpen)
        {
            // В момент открытия выбираем сторону, противоположную человеку.
            openedRotation = ComputeOpenedRotation(GetPersonPosition(other));
        }

        StartCoroutine(RotateDoor(isOpen ? openedRotation : closedRotation));
    }

    private Vector3 GetPersonPosition(Collider other)
    {
        Camera playerCamera = Camera.main;
        if (playerCamera != null)
            return playerCamera.transform.position;

        return other != null ? other.transform.position : transform.position;
    }

    private Quaternion ComputeOpenedRotation(Vector3 personPosition)
    {
        float angle = Mathf.Abs(openAngle);
        Quaternion positive = closedRotation * Quaternion.Euler(0f, angle, 0f);
        Quaternion negative = closedRotation * Quaternion.Euler(0f, -angle, 0f);

        if (angle < 0.01f)
            return positive;

        Quaternion parentWorld = doorTransform.parent != null
            ? doorTransform.parent.rotation
            : Quaternion.identity;
        Vector3 pivot = doorTransform.position;
        Vector3 toPerson = Vector3.ProjectOnPlane(personPosition - pivot, Vector3.up);

        Vector3 leafPositive = Vector3.ProjectOnPlane(
            parentWorld * positive * closedLeafCenterLocal, Vector3.up);
        Vector3 leafNegative = Vector3.ProjectOnPlane(
            parentWorld * negative * closedLeafCenterLocal, Vector3.up);

        // Центр полотна должен уйти в сторону, противоположную игроку.
        float dotPositive = Vector3.Dot(leafPositive, toPerson);
        float dotNegative = Vector3.Dot(leafNegative, toPerson);

        if (Mathf.Abs(dotPositive - dotNegative) < 0.0001f)
        {
            // Симметричный случай: игрок на оси петли или центр совпал с петлёй.
            float distancePositive = (pivot + leafPositive - personPosition).sqrMagnitude;
            float distanceNegative = (pivot + leafNegative - personPosition).sqrMagnitude;
            return distanceNegative > distancePositive ? negative : positive;
        }

        return dotNegative < dotPositive ? negative : positive;
    }

    private void CaptureClosedLeafCenter()
    {
        Renderer[] renderers = doorTransform.GetComponentsInChildren<Renderer>(true);
        bool hasBounds = false;
        Bounds bounds = default(Bounds);

        foreach (Renderer renderer in renderers)
        {
            if (!renderer.enabled) continue;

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
            Collider collider = doorTransform.GetComponentInChildren<Collider>(true);
            if (collider != null)
            {
                bounds = collider.bounds;
                hasBounds = true;
            }
        }

        closedLeafCenterLocal = hasBounds
            ? doorTransform.InverseTransformPoint(bounds.center)
            : Vector3.zero;
    }

    private System.Collections.IEnumerator RotateDoor(Quaternion targetRotation)
    {
        isMoving = true;

        while (Quaternion.Angle(doorTransform.localRotation, targetRotation) > 0.1f)
        {
            doorTransform.localRotation = Quaternion.Lerp(doorTransform.localRotation, targetRotation, Time.deltaTime * speed);
            yield return null;
        }

        doorTransform.localRotation = targetRotation;
        isMoving = false;
    }
}