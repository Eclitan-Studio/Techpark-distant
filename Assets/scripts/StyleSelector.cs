using UnityEngine;

/// <summary>
/// Выбор стиля художественной обработки эскиза.
/// Кладётся на любой объект сцены (например, на мольберт или на панель стилей).
/// Стиль отправляется вместе с эскизом в ImageProcessor (поле style формы /process).
/// </summary>
public class StyleSelector : MonoBehaviour
{
    public enum Style { Storybook, Watercolor, Oil, LowPoly }

    [Header("Куда отправлять выбранный стиль")]
    public ImageProcessor processor;

    [Header("Текущий стиль")]
    public Style current = Style.Storybook;

    [Header("Отладочное переключение клавишами 1-4")]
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

        if (Input.GetKeyDown(KeyCode.Alpha1)) SelectStorybook();
        if (Input.GetKeyDown(KeyCode.Alpha2)) SelectWatercolor();
        if (Input.GetKeyDown(KeyCode.Alpha3)) SelectOil();
        if (Input.GetKeyDown(KeyCode.Alpha4)) SelectLowPoly();
    }

    public void SelectStorybook() { SetStyle(Style.Storybook); }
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

    /// <summary>Ключ стиля для сервера (см. STYLE_PRESETS на сервере).</summary>
    public static string KeyOf(Style style)
    {
        switch (style)
        {
            case Style.Watercolor: return "watercolor";
            case Style.Oil: return "oil";
            case Style.LowPoly: return "lowpoly";
            default: return "storybook";
        }
    }
}
