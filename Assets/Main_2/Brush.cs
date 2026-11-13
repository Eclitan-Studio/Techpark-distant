using UnityEngine;
using UnityEngine.InputSystem;

public class Brush : MonoBehaviour
{
    [HideInInspector] public bool draw, moved;
    public DeltaVector2Int pixleDelta;
    public Transform drawingPoint;
    public Color32 color;
    public InputActionReference triggerLeft;
    public InputActionReference triggerRight;
    public float triggerValue;
    public bool Hand;
    public int isTouchedPaint;
    public int size;
    [SerializeField] private bool isEraser;

    [Header("Ray Drawing")]
    [Tooltip("Откуда пускать луч. Если пусто — из этого DrawPoint.")]
    public Transform rayOrigin;

    [Min(0.1f)]
    [Tooltip("Максимальная длина луча в метрах.")]
    public float rayDistance = 10f;

    [Min(0.01f)]
    [Tooltip("Половина локального размера холста: local X/Y от -canvasHalfSize до +canvasHalfSize.")]
    public float canvasHalfSize = 0.75f;

    [Range(0f, 1f)]
    [Tooltip("Порог нажатия курка, ниже которого рисование не начинается.")]
    public float triggerThreshold = 0.1f;

    [Tooltip("Слои, по которым ищем холст. По умолчанию все; можно оставить только слой холста.")]
    public LayerMask raycastMask = ~0;

    private Vector2Int _previousPixel;
    private bool _hasPreviousPixel;
    private readonly RaycastHit[] _rayHits = new RaycastHit[16];

    private void Awake()
    {
        if (!DrawTexture.brushes.Contains(this))
        {
            DrawTexture.brushes.Add(this);
        }
    }

    private void OnDestroy()
    {
        DrawTexture.brushes.Remove(this);
    }

    void Update()
    {
        // Кисть должна быть в руке; прицеливаться можно с любого расстояния.
        draw = isTouchedPaint > 0;

        if (draw)
        {
            InputActionReference trigger = Hand ? triggerRight : triggerLeft;
            if (trigger != null && trigger.action != null)
            {
                triggerValue = trigger.action.ReadValue<float>();
            }
            else
            {
                triggerValue = 0f;
            }
        }
        else
        {
            triggerValue = 0f;
        }

        if (!draw || triggerValue <= triggerThreshold)
        {
            ClearStroke();
            return;
        }

        Transform origin = rayOrigin != null ? rayOrigin : transform;
        Vector2Int pixel;
        if (!TryGetCanvasPixel(origin.position, origin.forward, out pixel))
        {
            ClearStroke();
            return;
        }

        if (!_hasPreviousPixel)
        {
            _hasPreviousPixel = true;
            _previousPixel = pixel;
            pixleDelta.prePos = pixel;
            pixleDelta.currPos = pixel;
            moved = true; // первое попадание — ставим точку
            return;
        }

        if (pixel != _previousPixel)
        {
            pixleDelta.prePos = _previousPixel;
            pixleDelta.currPos = pixel;
            moved = true;
        }
        else
        {
            moved = false;
        }

        _previousPixel = pixel;
    }

    private void ClearStroke()
    {
        _hasPreviousPixel = false;
        moved = false;
    }

    private bool TryGetCanvasPixel(Vector3 origin, Vector3 direction, out Vector2Int pixel)
    {
        pixel = default(Vector2Int);

        if (direction.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        int hitCount = Physics.RaycastNonAlloc(
            origin,
            direction.normalized,
            _rayHits,
            rayDistance,
            raycastMask,
            QueryTriggerInteraction.Collide);

        int nearestIndex = -1;
        float nearestDistance = float.MaxValue;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = _rayHits[i];
            if (ShouldIgnore(hit.collider)) continue;

            if (hit.distance < nearestDistance)
            {
                nearestIndex = i;
                nearestDistance = hit.distance;
            }
        }

        if (nearestIndex < 0)
        {
            return false;
        }

        RaycastHit nearest = _rayHits[nearestIndex];
        Transform canvas = FindCanvas(nearest.collider.transform);
        if (canvas == null)
        {
            // Луч упёрся во что-то другое — не рисуем сквозь стены и предметы.
            return false;
        }

        Vector3 local = canvas.InverseTransformPoint(nearest.point);
        float half = Mathf.Max(0.01f, canvasHalfSize);
        int x = Mathf.FloorToInt(local.x * 512f / half) + 512;
        int y = Mathf.FloorToInt(local.y * 512f / half) + 512;

        if (x < 0 || x > 1023 || y < 0 || y > 1023)
        {
            return false;
        }

        pixel = new Vector2Int(x, y);
        return true;
    }

    private bool ShouldIgnore(Collider other)
    {
        if (other == null) return true;

        // Свой коллайдер DrawPoint и его дети.
        if (other.transform == transform || other.transform.IsChildOf(transform))
        {
            return true;
        }

        // Руки не должны загораживать холст.
        if (other.CompareTag("LeftHand") ||
            other.CompareTag("RightHand") ||
            other.CompareTag("PlayerHand"))
        {
            return true;
        }

        // Другие кисти тоже не должны перекрывать луч.
        if (other.GetComponentInParent<Brush>() != null)
        {
            return true;
        }

        return false;
    }

    private static Transform FindCanvas(Transform hitTransform)
    {
        Transform current = hitTransform;
        while (current != null)
        {
            if (current.CompareTag("DrawingCanvas"))
            {
                return current;
            }

            current = current.parent;
        }

        return null;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Palette") && !isEraser)
        {
            MeshRenderer palette = other.transform.GetComponent<MeshRenderer>();
            if (palette != null)
            {
                color = palette.material.color;
            }
        }

        if (other.CompareTag("RightHand"))
        {
            if (isTouchedPaint == 0)
            {
                Hand = true;
            }

            isTouchedPaint++;
        }

        if (other.CompareTag("LeftHand"))
        {
            if (isTouchedPaint == 0)
            {
                Hand = false;
            }

            isTouchedPaint++;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("LeftHand"))
        {
            if (isTouchedPaint == 2)
            {
                Hand = true;
            }

            isTouchedPaint--;
        }

        if (other.CompareTag("RightHand"))
        {
            if (isTouchedPaint == 2)
            {
                Hand = false;
            }

            isTouchedPaint--;
        }
    }
}

public struct DeltaVector2Int
{
    public Vector2Int currPos;
    public Vector2Int prePos;
}
