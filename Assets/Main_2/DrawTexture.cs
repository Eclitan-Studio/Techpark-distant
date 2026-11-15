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
            if (!brush.moved || !brush.draw) continue;
            Vector2Int prePos = brush.pixleDelta.prePos;
            Vector2Int currPos = brush.pixleDelta.currPos;
            Color32 color = brush.color;
            float r = brush.size;
            float a = prePos.x;
            float b = prePos.y;
            float c = currPos.x;
            float d = currPos.y;

            float k = (a - c == 0) ? 99999 : (b - d) / (a - c);
            float z = b - k * a;
            for (int x = (int)(Mathf.Min(a, c) - r); x < Mathf.Max(a, c) + r; x++) 
            {
                if (x > 1023 || x < 0) continue;
                for (int y = (int)(Mathf.Min(b, d) - r); y < Mathf.Max(b, d) + r; y++)
                {
                    if (y > 1023 || y < 0) continue;
                    float W = (a + c) + k * (b + d) - 2 * (y * k + x);
                    bool line1 = (k * x + z - y) * (k * x + z - y) < r * r * (k * k + 1);
                    bool line2 = W * W <= ((a - c) * (a - c) + (b - d) * (b - d)) * (k * k + 1);
                    bool circle1 = (x - a) * (x - a) + (y - b) * (y - b) <= r * r;
                    bool circle2 = (x - c) * (x - c) + (y - d) * (y - d) <= r * r;
                    if ((line1 && line2) || circle1 || circle2) texture.SetPixel(x, y, color);
                }
            }
        }
        texture.Apply();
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
