using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(100)]
public class DrawTexture : MonoBehaviour
{
    [SerializeField] private RawImage canvas;
    static public Texture2D texture;
    public static List<Brush> brushes = new List<Brush>();

    // Визуальный холст. Именно у RawImage правильные оси/размер,
    // а не у служебного коллайдера DrawingCanvas.
    public static RawImage CanvasImage;

    void Awake()
    {
        CanvasImage = canvas;
        if (texture == null) newTexture();
    }

    void OnEnable()
    {
        CanvasImage = canvas;
        if (texture == null) newTexture();
    }

    void Update()
    {
        // Надёжная ленивая инициализация: не зависим от порядка Awake/OnEnable
        // и от перезагрузки домена/статики между Play-сессиями.
        if (texture == null) newTexture();
        if (texture == null) return;

        EnsureBrushes();

        foreach(Brush brush in brushes)
        {
            if (brush == null) continue;

            // Забираем ВСЕ накопленные отрезки, а не только последний.
            // Даже если кисть успела сделать несколько быстрых перемещений
            // между кадрами отрисовки, ни один отрезок не потеряется.
            while (brush.pendingSegments.Count > 0)
            {
                DrawSegment(brush.pendingSegments.Dequeue());
            }
        }
        texture.Apply();
    }

    private void DrawSegment(Brush.StrokeSegment segment)
    {
        Vector2 a = new Vector2(segment.from.x, segment.from.y);
        Vector2 b = new Vector2(segment.to.x, segment.to.y);
        Vector2 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        float r = Mathf.Max(1f, segment.size);

        int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - r));
        int maxX = Mathf.Min(texture.width - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + r));
        int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - r));
        int maxY = Mathf.Min(texture.height - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + r));

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                Vector2 p = new Vector2(x, y);
                float t = lenSq > 0.0001f
                    ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq)
                    : 0f;
                Vector2 closest = a + ab * t;
                if ((p - closest).sqrMagnitude <= r * r)
                {
                    texture.SetPixel(x, y, segment.color);
                }
            }
        }
    }

    private static void EnsureBrushes()
    {
        if (brushes == null)
        {
            brushes = new List<Brush>();
        }

        bool hasLiveBrush = false;
        foreach (Brush brush in brushes)
        {
            if (brush != null)
            {
                hasLiveBrush = true;
                break;
            }
        }

        if (hasLiveBrush) return;

        brushes.Clear();
        Brush[] found = UnityEngine.Object.FindObjectsOfType<Brush>(true);
        foreach (Brush brush in found)
        {
            if (brush != null) brushes.Add(brush);
        }
    }

    public void newTexture() {
        CanvasImage = canvas;
        texture = new Texture2D(1024, 1024, TextureFormat.RGBA32, false);
        texture.filterMode = FilterMode.Point;
        Color[] white = new Color[1024 * 1024];
        for(int i =0;i<1024*1024;i++)
        {
            white[i] = Color.white;
        }
        texture.SetPixels(white);
        if (canvas != null) canvas.texture = texture;
    }
}
