using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class HapticVisualizerSetup
{
    [MenuItem("Tools/Haptics/Create Visualizer In Scene")]
    public static void Create()
    {
        var existing = Object.FindObjectOfType<HapticVisualizer>();
        if (existing != null)
        {
            Selection.activeObject = existing.gameObject;
            EditorUtility.DisplayDialog("Haptic Visualizer", "Already exists in scene.", "OK");
            return;
        }

        int channelCount = 6;
        string[] labels =
        {
            HapticDriver.GetChannelLabel(0),
            HapticDriver.GetChannelLabel(1),
            HapticDriver.GetChannelLabel(2),
            HapticDriver.GetChannelLabel(3),
            HapticDriver.GetChannelLabel(4),
            HapticDriver.GetChannelLabel(5),
        };

        Color[] palette =
        {
            new Color(0.95f, 0.55f, 0.35f),
            new Color(0.40f, 0.85f, 1.00f),
            new Color(0.55f, 1.00f, 0.55f),
            new Color(0.75f, 1.00f, 0.40f),
            new Color(1.00f, 0.85f, 0.40f),
            new Color(1.00f, 0.65f, 0.40f),
        };

        var canvasGo = new GameObject("HapticVisualizer",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5000;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var panelGo = CreateRectChild(canvasGo.transform, "Panel");
        var panel = panelGo.AddComponent<Image>();
        panel.color = new Color(0f, 0f, 0f, 0.55f);
        var panelRT = panelGo.GetComponent<RectTransform>();
        panelRT.anchorMin = new Vector2(0f, 0f);
        panelRT.anchorMax = new Vector2(0f, 0f);
        panelRT.pivot = new Vector2(0f, 0f);
        panelRT.anchoredPosition = new Vector2(16f, 16f);
        panelRT.sizeDelta = new Vector2(440f, 360f);

        var stripsGo = CreateRectChild(panelGo.transform, "Strips");
        var stripsRT = stripsGo.GetComponent<RectTransform>();
        stripsRT.anchorMin = new Vector2(0f, 0f);
        stripsRT.anchorMax = new Vector2(0.65f, 1f);
        stripsRT.offsetMin = new Vector2(8f, 8f);
        stripsRT.offsetMax = new Vector2(-4f, -8f);

        var stripGraphics = new HapticStripGraphic[channelCount];
        var stripLabels = new Text[channelCount];
        float stripHeight = 1f / channelCount;
        for (int i = 0; i < channelCount; i++)
        {
            var rowGo = CreateRectChild(stripsGo.transform, $"Row_{labels[i]}");
            var rowRT = rowGo.GetComponent<RectTransform>();
            rowRT.anchorMin = new Vector2(0f, 1f - (i + 1) * stripHeight);
            rowRT.anchorMax = new Vector2(1f, 1f - i * stripHeight);
            rowRT.offsetMin = new Vector2(0f, 2f);
            rowRT.offsetMax = new Vector2(0f, -2f);

            var bgGo = CreateRectChild(rowGo.transform, "Bg");
            var bg = bgGo.AddComponent<Image>();
            bg.color = new Color(0.07f, 0.07f, 0.10f, 0.85f);
            StretchToParent(bgGo.GetComponent<RectTransform>());

            var midlineGo = CreateRectChild(rowGo.transform, "Midline");
            var midline = midlineGo.AddComponent<Image>();
            midline.color = new Color(1f, 1f, 1f, 0.10f);
            var midlineRT = midlineGo.GetComponent<RectTransform>();
            midlineRT.anchorMin = new Vector2(0f, 0.5f);
            midlineRT.anchorMax = new Vector2(1f, 0.5f);
            midlineRT.sizeDelta = new Vector2(0f, 1f);

            var stripGo = CreateRectChild(rowGo.transform, "Wave");
            var strip = stripGo.AddComponent<HapticStripGraphic>();
            strip.WaveColor = palette[i % palette.Length];
            StretchToParent(stripGo.GetComponent<RectTransform>());
            stripGraphics[i] = strip;

            var labelGo = CreateRectChild(rowGo.transform, "Label");
            var label = labelGo.AddComponent<Text>();
            label.text = labels[i];
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 12;
            label.color = new Color(1f, 1f, 1f, 0.85f);
            label.alignment = TextAnchor.UpperLeft;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            var labelRT = labelGo.GetComponent<RectTransform>();
            labelRT.anchorMin = new Vector2(0f, 0f);
            labelRT.anchorMax = new Vector2(1f, 1f);
            labelRT.offsetMin = new Vector2(6f, 2f);
            labelRT.offsetMax = new Vector2(-6f, -2f);
            stripLabels[i] = label;
        }

        var bodyGo = CreateRectChild(panelGo.transform, "Body");
        var bodyRT = bodyGo.GetComponent<RectTransform>();
        bodyRT.anchorMin = new Vector2(0.65f, 0f);
        bodyRT.anchorMax = new Vector2(1f, 1f);
        bodyRT.offsetMin = new Vector2(4f, 8f);
        bodyRT.offsetMax = new Vector2(-8f, -8f);

        var silhouetteGo = CreateRectChild(bodyGo.transform, "Silhouette");
        var silhouette = silhouetteGo.AddComponent<Image>();
        silhouette.color = new Color(1f, 1f, 1f, 0.10f);
        StretchToParent(silhouetteGo.GetComponent<RectTransform>());

        Vector2[] glowAnchors =
        {
            new Vector2(0.50f, 0.62f),
            new Vector2(0.50f, 0.78f),
            new Vector2(0.35f, 0.12f),
            new Vector2(0.35f, 0.04f),
            new Vector2(0.65f, 0.12f),
            new Vector2(0.65f, 0.04f),
        };

        var glows = new Image[channelCount];
        for (int i = 0; i < channelCount; i++)
        {
            var glowGo = CreateRectChild(bodyGo.transform, $"Glow_{labels[i]}");
            var glow = glowGo.AddComponent<Image>();
            glow.color = new Color(palette[i % palette.Length].r, palette[i % palette.Length].g, palette[i % palette.Length].b, 0f);
            var rt = glowGo.GetComponent<RectTransform>();
            rt.anchorMin = glowAnchors[i];
            rt.anchorMax = glowAnchors[i];
            rt.sizeDelta = new Vector2(48f, 48f);
            rt.anchoredPosition = Vector2.zero;
            glows[i] = glow;
        }

        var viz = canvasGo.AddComponent<HapticVisualizer>();
        var so = new SerializedObject(viz);
        so.FindProperty("strips").arraySize = channelCount;
        so.FindProperty("stripLabels").arraySize = channelCount;
        so.FindProperty("bodyGlows").arraySize = channelCount;
        for (int i = 0; i < channelCount; i++)
        {
            so.FindProperty("strips").GetArrayElementAtIndex(i).objectReferenceValue = stripGraphics[i];
            so.FindProperty("stripLabels").GetArrayElementAtIndex(i).objectReferenceValue = stripLabels[i];
            so.FindProperty("bodyGlows").GetArrayElementAtIndex(i).objectReferenceValue = glows[i];
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        Undo.RegisterCreatedObjectUndo(canvasGo, "Create Haptic Visualizer");
        Selection.activeObject = canvasGo;
        EditorUtility.DisplayDialog("Haptic Visualizer",
            "Created. Press F2 in Play Mode to toggle visibility.",
            "OK");
    }

    private static GameObject CreateRectChild(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    private static void StretchToParent(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
