using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public static class OfflineSummaryUI
{
    private static GameObject overlay;

    public static void Show(OfflineSummary summary)
    {
        if (summary == null || summary.seconds <= 0) return;
        if (overlay != null) UnityEngine.Object.Destroy(overlay);
        overlay = new GameObject("Offline progress", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = overlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200;
        CanvasScaler scaler = overlay.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        Image shade = Box(canvas.transform, "Backdrop", 0, 0, 0, new Color32(5, 23, 38, 135));
        shade.rectTransform.anchorMin = Vector2.zero;
        shade.rectTransform.anchorMax = Vector2.one;
        Image card = Box(shade.transform, "Summary", 680, 560, 0, new Color32(17, 47, 65, 252));
        Label(card.transform, "Welcome back!", 211, 46, 60);
        TimeSpan time = TimeSpan.FromSeconds(summary.seconds);
        Label(card.transform, $"Time away   {(int)time.TotalHours}h {time.Minutes}m {time.Seconds}s", 146, 26, 40);

        var text = new StringBuilder();
        if (summary.ingredients != null)
            foreach (var item in summary.ingredients)
                text.AppendLine($"{(IngredientType)item.ingredient_type}   <color=#94EDC0>+{item.amount}</color>");
        if (summary.repairs > 0) text.AppendLine($"Repairs completed   {summary.repairs}");
        if (summary.upgrades > 0) text.AppendLine($"Upgrades completed   {summary.upgrades}");
        Label(card.transform, text.Length == 0 ? "Production is still in progress." : text.ToString().TrimEnd(), -13, 27, 255);

        Image bar = Box(card.transform, "Continue", 300, 70, -207, new Color32(24, 132, 105, 255));
        Button button = bar.gameObject.AddComponent<Button>();
        button.targetGraphic = bar;
        button.onClick.AddListener(() => UnityEngine.Object.Destroy(overlay));
        Label(bar.transform, "Continue", 0, 30, 60);
    }

    private static Image Box(Transform parent, string name, float width, float height, float y, Color color)
    {
        Image image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.rectTransform.sizeDelta = new Vector2(width, height);
        image.rectTransform.anchoredPosition = new Vector2(0, y);
        image.color = color;
        return image;
    }

    private static void Label(Transform parent, string value, float y, int size, int height)
    {
        var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(parent, false);
        label.rectTransform.sizeDelta = new Vector2(630, height);
        label.rectTransform.anchoredPosition = new Vector2(0, y);
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = size;
        label.raycastTarget = false;
        label.text = value;
    }
}
