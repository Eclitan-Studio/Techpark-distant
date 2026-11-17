using UnityEngine;

/// <summary>
/// Выбор стиля художественной обработки эскиза.
/// Кладётся на любой объект сцены (например, на мольберт или на панель стилей).
/// Стиль отправляется вместе с эскизом в ImageProcessor (поле style формы /process).
/// По умолчанию стоит Auto: сервер сам подбирает манеру по распознанному рисунку.
/// </summary>
public class StyleSelector : MonoBehaviour
{
    public enum Style { Auto, Book, Watercolor, Oil, LowPoly }

    [Header("Куда отправлять выбранный стиль")]
    public ImageProcessor processor;

    [Header("Текущий стиль")]
    public Style current = Style.Auto;

    [Header("Отладочное переключение клавишами 1-4 (0 — авто)")]
    public bool keyboardShortcuts = true;

    void Start()
    {
        if (processor == null)
        {
            processor = FindObjectOfType<ImageProcessor>();
        }
        Apply();
    }

    void Update()
    {
        if (!keyboardShortcuts) return;

        if (Input.GetKeyDown(KeyCode.Alpha0)) SelectAuto();
        if (Input.GetKeyDown(KeyCode.Alpha1)) SelectBook();
        if (Input.GetKeyDown(KeyCode.Alpha2)) SelectWatercolor();
        if (Input.GetKeyDown(KeyCode.Alpha3)) SelectOil();
        if (Input.GetKeyDown(KeyCode.Alpha4)) SelectLowPoly();
    }

    public void SelectAuto() { SetStyle(Style.Auto); }
    public void SelectBook() { SetStyle(Style.Book); }
    public void SelectWatercolor() { SetStyle(Style.Watercolor); }
    public void SelectOil() { SetStyle(Style.Oil); }
    public void SelectLowPoly() { SetStyle(Style.LowPoly); }

    public void SetStyle(Style style)
    {
        current = style;
        Apply();
    }

    void Apply()
    {
        if (processor == null) return;
        processor.SetStyle(KeyOf(current));
        Debug.Log("🎨 Стиль обработки: " + KeyOf(current));
    }

    /// <summary>Ключ стиля для сервера (см. STYLE_PRESETS и pick_style на сервере).</summary>
    public static string KeyOf(Style style)
    {
        switch (style)
        {
            case Style.Book: return "book";
            case Style.Watercolor: return "watercolor";
            case Style.Oil: return "oil";
            case Style.LowPoly: return "lowpoly";
            default: return "auto";
        }
    }
}
