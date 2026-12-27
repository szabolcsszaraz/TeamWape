using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public static class OfflineSummaryUI
{
    private static GameObject overlay;
    public static bool IsVisible => overlay != null;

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
        Image card = Box(shade.transform, "Summary", 680, 640, 0, new Color32(17, 47, 65, 252));
        Label(card.transform, "Welcome back!", 260, 46, 60);
        Label(card.transform, $"Time away   {Duration(summary.seconds)}", 201, 26, 40);
        if (summary.limited)
        {
            string note = summary.credited_seconds < summary.seconds
                ? $"Offline rewards limited to {Duration(summary.credited_seconds)}"
                : "Offline reward limit reached";
            Label(card.transform, $"<color=#FFDA86>{note}</color>", 158, 23, 36);
        }

        var text = new StringBuilder();
        if (summary.coins > 0)
            text.AppendLine($"Coins   <color=#FFDA86>+{summary.coins}</color>");
        if (summary.ingredients != null)
            foreach (var item in summary.ingredients)
                text.AppendLine($"{(IngredientType)item.ingredient_type}   <color=#94EDC0>+{item.amount}</color>");
        if (summary.repairs > 0) text.AppendLine($"Repairs completed   {summary.repairs}");
        if (summary.upgrades > 0) text.AppendLine($"Upgrades completed   {summary.upgrades}");
        Label(card.transform, text.Length == 0 ? "No new rewards this time." : text.ToString().TrimEnd(), -34, 26, 310);

        Image bar = Box(card.transform, "Continue", 300, 70, -257, new Color32(24, 132, 105, 255));
        Button button = bar.gameObject.AddComponent<Button>();
        button.targetGraphic = bar;
        button.onClick.AddListener(() => UnityEngine.Object.Destroy(overlay));
        Label(bar.transform, "Continue", 0, 30, 60);
    }

    private static string Duration(int seconds)
    {
        TimeSpan time = TimeSpan.FromSeconds(seconds);
        return $"{(int)time.TotalHours}h {time.Minutes}m {time.Seconds}s";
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
