using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

[DefaultExecutionOrder(-100)]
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

    [Min(0f)]
    [Tooltip("Сколько секунд держать последнюю точку при кратком пропадании луча, чтобы линия не рвалась.")]
    public float canvasMissGrace = 0.5f;

    [Header("Палитра")]
    [Min(0.01f)]
    [Tooltip("Дальность луча до цветов палитры.")]
    public float paletteRayDistance = 1.5f;

    [Min(0.01f)]
    [Tooltip("Сколько секунд держать кисть у цвета, прежде чем применить его.")]
    public float paletteDwellTime = 1f;

    [Min(0.005f)]
    [Tooltip("Радиус широкого луча для попадания по маленьким шарикам палитры.")]
    public float paletteRayRadius = 0.035f;

    [Header("Тест без VR")]
    [Tooltip("Разрешить рисование без рук и без VR: достаточно двигать DrawPoint. Перед проверкой в шлеме выключить.")]
    public bool testDrawWithoutHands = false;

    [Tooltip("Слои, по которым ищем холст. По умолчанию все; можно оставить только слой холста.")]
    public LayerMask raycastMask = ~0;

    public struct StrokeSegment
    {
        public Vector2Int from;
        public Vector2Int to;
        public Color32 color;
        public float size;
    }

    // Все новые отрезки складываем в очередь. DrawTexture забирает их
    // независимо от того, в каком порядке Unity вызвала Update у скриптов.
    public readonly Queue<StrokeSegment> pendingSegments = new Queue<StrokeSegment>();

    private Vector2Int _previousPixel;
    private bool _hasPreviousPixel;
    private int _handContacts;
    private float _lastCanvasHitTime;

    private Color32 _pendingPaletteColor;
    private bool _hasPaletteCandidate;
    private float _paletteCandidateTime;

    private XRGrabInteractable _brushGrab;

    private readonly RaycastHit[] _rayHits = new RaycastHit[16];

    private void Awake()
    {
        if (canvasMissGrace <= 0f)
        {
            canvasMissGrace = 0.5f;
        }

        if (paletteRayDistance <= 0f)
        {
            paletteRayDistance = 1.5f;
        }

        if (paletteDwellTime <= 0f)
        {
            paletteDwellTime = 1f;
        }

        if (paletteRayRadius <= 0f)
        {
            paletteRayRadius = 0.035f;
        }

        _brushGrab = GetComponentInParent<XRGrabInteractable>();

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
        // 1. Курок: в тестовом режиме всегда нажат, в VR читаем реальный action.
        if (testDrawWithoutHands)
        {
            triggerValue = 1f;
        }
        else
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

        // 2. Каждый кадр проверяем именно попадание в холст.
        // isTouchedPaint теперь означает "луч реально попал в холст",
        // а не "рука коснулась кисти".
        Transform origin = rayOrigin != null ? rayOrigin : transform;

        // В кисти направление рисования — зелёная ось (local up), а не синяя (forward).
        Vector2Int pixel;
        bool canvasHit = TryGetCanvasPixel(origin.position, origin.up, out pixel);
        isTouchedPaint = canvasHit ? 1 : 0;

        // 3. Рисовать можно рукой (VR), захваченной XRGrab-кистью
        // или в тестовом режиме без рук.
        bool handHeld = _handContacts > 0;
        bool grabHeld = _brushGrab != null && _brushGrab.isSelected;
        bool canHoldBrush = testDrawWithoutHands || handHeld || grabHeld;
        bool wantsDraw = canHoldBrush && triggerValue > triggerThreshold;

        // Палитра работает отдельно от курка: достаточно подержать кисть
        // зелёной осью у цвета около секунды.
        if (canHoldBrush)
        {
            UpdatePalette(origin);
        }
        else
        {
            ResetPaletteCandidate();
        }

        draw = wantsDraw && canvasHit;

        if (!wantsDraw)
        {
            ClearStroke();
            return;
        }

        if (!canvasHit)
        {
            // Краткий промах луча не должен рвать штрих: держим последнюю точку
            // canvasMissGrace секунд. Если луч вернулся — линия соединит точки.
            moved = false;
            if (_hasPreviousPixel &&
                Time.unscaledTime - _lastCanvasHitTime <= canvasMissGrace)
            {
                return;
            }

            ClearStroke();
            return;
        }

        // Любое новое попадание всегда соединяем с предыдущей точкой.
        // Никакого ограничения на длину прыжка: линия строится по формуле
        // из DrawTexture между prePos и currPos.
        _lastCanvasHitTime = Time.unscaledTime;

        if (!_hasPreviousPixel)
        {
            _hasPreviousPixel = true;
            _previousPixel = pixel;
            pixleDelta.prePos = pixel;
            pixleDelta.currPos = pixel;
            moved = true;
            pendingSegments.Enqueue(new StrokeSegment
            {
                from = pixel,
                to = pixel,
                color = color,
                size = size
            });
            return;
        }

        if (pixel != _previousPixel)
        {
            pixleDelta.prePos = _previousPixel;
            pixleDelta.currPos = pixel;
            moved = true;
            pendingSegments.Enqueue(new StrokeSegment
            {
                from = _previousPixel,
                to = pixel,
                color = color,
                size = size
            });
        }
        else
        {
            moved = false;
        }

        _previousPixel = pixel;
    }

    private void UpdatePalette(Transform origin)
    {
        Vector3 direction = origin.up;
        Ray ray = new Ray(origin.position - direction * 0.02f, direction);

        // Широкий луч: маленькие цветные шарики палитры иначе легко
        // проскакивают между кадрами движения кисти.
        int hitCount = Physics.SphereCastNonAlloc(
            ray,
            paletteRayRadius,
            _rayHits,
            paletteRayDistance,
            raycastMask,
            QueryTriggerInteraction.Collide);

        int nearestIndex = -1;
        float nearestDistance = float.MaxValue;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = _rayHits[i];
            if (ShouldIgnore(hit.collider)) continue;
            if (!hit.collider.CompareTag("Palette")) continue;

            if (hit.distance < nearestDistance)
            {
                nearestIndex = i;
                nearestDistance = hit.distance;
            }
        }

        if (nearestIndex < 0)
        {
            ResetPaletteCandidate();
            return;
        }

        RaycastHit paletteHit = _rayHits[nearestIndex];

        MeshRenderer paletteRenderer = paletteHit.collider.GetComponent<MeshRenderer>();
        if (paletteRenderer == null)
        {
            paletteRenderer = paletteHit.collider.GetComponentInParent<MeshRenderer>();
        }

        if (paletteRenderer == null || paletteRenderer.sharedMaterial == null)
        {
            ResetPaletteCandidate();
            return;
        }

        Color32 paletteColor = paletteRenderer.sharedMaterial.color;

        if (!_hasPaletteCandidate ||
            _pendingPaletteColor.r != paletteColor.r ||
            _pendingPaletteColor.g != paletteColor.g ||
            _pendingPaletteColor.b != paletteColor.b ||
            _pendingPaletteColor.a != paletteColor.a)
        {
            _pendingPaletteColor = paletteColor;
            _paletteCandidateTime = Time.unscaledTime;
            _hasPaletteCandidate = true;
        }

        if (Time.unscaledTime - _paletteCandidateTime >= paletteDwellTime)
        {
            color = paletteColor;
        }
    }

    private void ResetPaletteCandidate()
    {
        _hasPaletteCandidate = false;
    }

    private void ClearStroke()
    {
        _hasPreviousPixel = false;
        moved = false;
        // Уже нарисованные сегменты не выбрасываем: DrawTexture
        // заберёт их даже если курок отпустили в этом же кадре.
    }

    private bool TryGetCanvasPixel(Vector3 origin, Vector3 direction, out Vector2Int pixel)
    {
        pixel = default(Vector2Int);

        if (direction.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        Vector3 dir = direction.normalized;
        // Не начинаем ровно в коллайдере/плоскости холста: у тонкого Canvas
        // при близком контакте луч иначе часто не находит коллайдер.
        Vector3 castOrigin = origin - dir * 0.02f;
        Ray ray = new Ray(castOrigin, dir);
        float castDistance = rayDistance + 0.05f;

        int hitCount = Physics.RaycastNonAlloc(
            ray,
            _rayHits,
            castDistance,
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

        if (nearestIndex >= 0)
        {
            RaycastHit nearest = _rayHits[nearestIndex];
            Transform hitCanvas = FindCanvas(nearest.collider.transform);
            if (hitCanvas == null)
            {
                // Луч упёрся во что-то другое — не рисуем сквозь стены и предметы.
                return false;
            }

            Vector3 planePoint;
            if (TryGetPlanePoint(ray, out planePoint) &&
                TryWorldToPixel(planePoint, out pixel))
            {
                return true;
            }

            // Резерв: если RawImage почему-то не найден, используем точку коллайдера.
            return TryWorldToPixel(nearest.point, out pixel);
        }

        // Луч не нашёл коллайдер. Рядом с холстом кисть может начинаться внутри
        // его тонкого BoxCollider. Тогда считаем пересечение с плоскостью RawImage.
        Vector3 fallbackPoint;
        if (TryGetPlanePoint(ray, out fallbackPoint) &&
            TryWorldToPixel(fallbackPoint, out pixel))
        {
            RaycastHit blocker;
            if (Physics.Linecast(ray.origin, fallbackPoint, out blocker,
                raycastMask, QueryTriggerInteraction.Collide))
            {
                if (blocker.collider != null &&
                    !ShouldIgnore(blocker.collider) &&
                    FindCanvas(blocker.collider.transform) == null)
                {
                    return false;
                }
            }

            return true;
        }

        return false;
    }

    private bool TryGetPlanePoint(Ray ray, out Vector3 point)
    {
        point = default(Vector3);

        RawImage raw = DrawTexture.CanvasImage;
        if (raw == null)
        {
            return false;
        }

        RectTransform rt = raw.rectTransform;
        Vector3 normal = rt.forward;
        if (Vector3.Dot(normal, ray.origin - rt.position) < 0f)
        {
            normal = -normal;
        }

        Plane plane = new Plane(normal, rt.position);
        float enter;
        if (!plane.Raycast(ray, out enter))
        {
            return false;
        }

        if (enter < 0f || enter > rayDistance + 0.1f)
        {
            return false;
        }

        point = ray.GetPoint(enter);
        return true;
    }

    private bool TryWorldToPixel(Vector3 worldPoint, out Vector2Int pixel)
    {
        pixel = default(Vector2Int);

        RawImage raw = DrawTexture.CanvasImage;
        if (raw == null)
        {
            return false;
        }

        RectTransform rt = raw.rectTransform;
        Rect rect = rt.rect;
        Vector3 local = rt.InverseTransformPoint(worldPoint);

        if (local.x < rect.xMin || local.x > rect.xMax ||
            local.y < rect.yMin || local.y > rect.yMax)
        {
            return false;
        }

        float u = Mathf.InverseLerp(rect.xMin, rect.xMax, local.x);
        float v = Mathf.InverseLerp(rect.yMin, rect.yMax, local.y);

        // Учитываем возможный сдвиг/масштаб uvRect у RawImage.
        Rect uv = raw.uvRect;
        u = uv.x + u * uv.width;
        v = uv.y + v * uv.height;

        if (u < 0f || u > 1f || v < 0f || v > 1f)
        {
            return false;
        }

        int width = DrawTexture.texture != null ? DrawTexture.texture.width : 1024;
        int height = DrawTexture.texture != null ? DrawTexture.texture.height : 1024;
        pixel = new Vector2Int(
            Mathf.Clamp(Mathf.FloorToInt(u * width), 0, width - 1),
            Mathf.Clamp(Mathf.FloorToInt(v * height), 0, height - 1));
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
        if (other.CompareTag("RightHand"))
        {
            if (_handContacts == 0)
            {
                Hand = true;
            }

            _handContacts++;
        }

        if (other.CompareTag("LeftHand"))
        {
            if (_handContacts == 0)
            {
                Hand = false;
            }

            _handContacts++;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("LeftHand"))
        {
            if (_handContacts == 2)
            {
                Hand = true;
            }

            _handContacts = Mathf.Max(0, _handContacts - 1);
        }

        if (other.CompareTag("RightHand"))
        {
            if (_handContacts == 2)
            {
                Hand = false;
            }

            _handContacts = Mathf.Max(0, _handContacts - 1);
        }
    }
}

public struct DeltaVector2Int
{
    public Vector2Int currPos;
    public Vector2Int prePos;
}
