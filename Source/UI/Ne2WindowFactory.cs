using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    internal sealed class Ne2ResearchBar
    {
        public GameObject Root;
        public RectTransform Fill;
        public Text Label;

        public void Set(float ratio, string text)
        {
            if (Label != null)
            {
                Label.font = LocalizedTextManager.current_font;
                Label.text = text;
            }
            if (Fill != null)
            {
                Fill.anchorMax = new Vector2(Mathf.Clamp01(ratio), Fill.anchorMax.y);
                Fill.offsetMin = new Vector2(0f, Fill.offsetMin.y);
                Fill.offsetMax = new Vector2(0f, Fill.offsetMax.y);
            }
        }
    }

    /// <summary>
    /// Native-styled ScrollWindow factory aligned with WorldBox's pixel art frame, scrollbars, and typography.
    /// </summary>
    internal static class Ne2WindowFactory
    {
        internal static ScrollWindow CreateWideWindow(string id, string parentWindowId, string iconPath, float width, float height)
        {
            var native = Resources.Load<ScrollWindow>("windows/empty");
            var root = new GameObject(id, typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            root.SetActive(false);
            root.transform.SetParent(CanvasMain.instance.transformWindows, false);

            var rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(width, height);

            var nativeFrame = (RectTransform)native.transform.Find("Background");
            CopyImage(root.GetComponent<Image>(), nativeFrame.GetComponent<Image>());

            var asset = AssetManager.window_library.get(id) ?? AssetManager.window_library.add(new WindowAsset
            {
                id = id,
                icon_path = iconPath,
                related_parent_window = parentWindowId,
                window_toolbar_enabled = false
            });

            var window = root.AddComponent<ScrollWindow>();
            window.screen_id = id;
            window._asset = asset;
            window._canvas_group = root.GetComponent<CanvasGroup>();
            window._bg_rect = rect;
            window._initialized = true;

            var title = CreateText("Title", root.transform, native.titleText.fontSize, native.titleText.color, TextAnchor.MiddleCenter);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = Vector2.one;
            title.rectTransform.pivot = new Vector2(0.5f, 1f);
            title.rectTransform.offsetMin = new Vector2(40f, -25f);
            title.rectTransform.offsetMax = new Vector2(-40f, -3f);
            window.titleText = title;

            // Native back button
            var backRoot = Object.Instantiate(native._back_button_container, root.transform);
            backRoot.name = "BackButtonContainer";
            window._back_button_container = backRoot;
            window._back_button = FindClone(native._back_button, native._back_button_container.transform, backRoot.transform);
            window.previous_window_icon = FindClone(native.previous_window_icon, native._back_button_container.transform, backRoot.transform);
            window._back_button.onClick = new Button.ButtonClickedEvent();
            window._back_button.targetGraphic.raycastTarget = true;

            var backRect = (RectTransform)backRoot.transform;
            backRect.anchorMin = backRect.anchorMax = new Vector2(0f, 1f);
            backRect.anchoredPosition = Vector2.zero;

            var buttonRect = (RectTransform)window._back_button.transform;
            var center = rect.InverseTransformPoint(buttonRect.TransformPoint(buttonRect.rect.center));
            var nativeButton = (RectTransform)native._back_button.transform;
            var nativeCenter = nativeFrame.InverseTransformPoint(nativeButton.TransformPoint(nativeButton.rect.center));
            backRect.anchoredPosition += new Vector2(
                rect.rect.xMin + nativeCenter.x - nativeFrame.rect.xMin - center.x,
                rect.rect.yMax + nativeCenter.y - nativeFrame.rect.yMax - center.y);

            // Native close button
            window.close_background = Object.Instantiate(native.close_background, root.transform);
            window.close_background.name = "CloseBackground";
            var closeRect = window.close_background.rectTransform;
            closeRect.anchorMin = closeRect.anchorMax = Vector2.one;
            closeRect.pivot = new Vector2(0.5f, 0.5f);
            closeRect.anchoredPosition = new Vector2(-15f, -8f);
            window._close_button_tip = FindClone(native._close_button_tip, native.close_background.transform, closeRect);
            var closeBtn = window._close_button_tip.GetComponent<Button>();
            closeBtn.onClick = new Button.ButtonClickedEvent();
            closeBtn.onClick.AddListener(() => window.clickCloseButton());
            window._close_button_tip.showOnClick = false;
            window.close_sprites = new List<Sprite>(native.close_sprites);

            // Full native scroll area with both vertical & horizontal native scrollbars
            var area = CreateRect("ScrollArea", root.transform);
            Stretch(area, new Vector2(8f, 24f), new Vector2(-24f, -30f));
            CopyImage(area.gameObject.AddComponent<Image>(), native.transform_scrollRect.GetComponent<Image>());

            var scroll = area.gameObject.AddComponent<ScrollRect>();
            window.transform_scrollRect = area;
            window.scrollRect = scroll;

            var viewport = CreateRect("Viewport", area);
            Stretch(viewport, Vector2.zero, Vector2.zero);
            viewport.gameObject.AddComponent<RectMask2D>();

            var content = CreateRect("Content", viewport);
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(0f, 1f);
            content.sizeDelta = Vector2.zero;
            content.anchoredPosition = Vector2.zero;

            window.transform_viewport = viewport;
            window.transform_content = content;
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = true;
            scroll.vertical = true;
            scroll.movementType = native.scrollRect.movementType;
            scroll.inertia = native.scrollRect.inertia;
            scroll.decelerationRate = native.scrollRect.decelerationRate;
            scroll.scrollSensitivity = native.scrollRect.scrollSensitivity;

            // Vertical native scrollbar
            var barHost = CreateRect("ScrollbarHost", area);
            barHost.anchorMin = new Vector2(1f, 0f);
            barHost.anchorMax = Vector2.one;
            barHost.pivot = new Vector2(0.5f, 0.5f);
            barHost.sizeDelta = new Vector2(16f, -4f);
            barHost.anchoredPosition = new Vector2(8f, 0f);
            barHost.gameObject.AddComponent<RectMask2D>();
            var bar = CreateRect("Scrollbar", barHost);
            Stretch(bar, Vector2.zero, Vector2.zero);
            CopyImage(bar.gameObject.AddComponent<Image>(), native.scrollRect.verticalScrollbar.GetComponent<Image>());
            var handle = CreateImage("Handle", bar);
            CopyImage(handle, native.scrollRect.verticalScrollbar.image);
            Stretch(handle.rectTransform, new Vector2(2f, 0f), new Vector2(-2f, 0f));
            handle.raycastTarget = true;
            var vScrollbar = bar.gameObject.AddComponent<Scrollbar>();
            vScrollbar.handleRect = handle.rectTransform;
            vScrollbar.targetGraphic = handle;
            vScrollbar.direction = Scrollbar.Direction.BottomToTop;
            vScrollbar.navigation = new Navigation { mode = Navigation.Mode.None };
            scroll.verticalScrollbar = vScrollbar;

            // Horizontal native scrollbar
            var hBar = CreateRect("HorizontalScrollbar", root.transform);
            hBar.anchorMin = Vector2.zero;
            hBar.anchorMax = new Vector2(1f, 0f);
            hBar.offsetMin = new Vector2(8f, 8f);
            hBar.offsetMax = new Vector2(-24f, 20f);
            CopyImage(hBar.gameObject.AddComponent<Image>(), native.scrollRect.verticalScrollbar.GetComponent<Image>());
            var hHandle = CreateImage("Handle", hBar);
            CopyImage(hHandle, native.scrollRect.verticalScrollbar.image);
            Stretch(hHandle.rectTransform, new Vector2(0f, 2f), new Vector2(0f, -2f));
            hHandle.raycastTarget = true;
            var hScrollbar = hBar.gameObject.AddComponent<Scrollbar>();
            hScrollbar.handleRect = hHandle.rectTransform;
            hScrollbar.targetGraphic = hHandle;
            hScrollbar.direction = Scrollbar.Direction.LeftToRight;
            hScrollbar.navigation = new Navigation { mode = Navigation.Mode.None };
            scroll.horizontalScrollbar = hScrollbar;

            // Invisible placeholder required by native ScrollWindow.checkGradient()
            var gradient = CreateImage("ScrollGradientPlaceholder", root.transform);
            gradient.enabled = false;
            gradient.color = Color.clear;
            gradient.rectTransform.sizeDelta = Vector2.zero;
            window.scrollingGradient = gradient;

            return window;
        }

        internal static float GetBackOverhang()
        {
            var native = Resources.Load<ScrollWindow>("windows/empty");
            var frame = (RectTransform)native.transform.Find("Background");
            var button = (RectTransform)native._back_button.transform;
            float left = frame.InverseTransformPoint(button.TransformPoint(new Vector3(button.rect.xMin, 0f))).x;
            return Mathf.Max(0f, frame.rect.xMin - left);
        }

        internal static KeyValueField CreateStatRow(Transform parent, string name)
        {
            var row = Object.Instantiate(Resources.Load<KeyValueField>("ui/KeyValueFieldStats"), parent);
            row.name = name;
            row.icon.gameObject.SetActive(false);
            if (row.icon_secondary != null) row.icon_secondary.gameObject.SetActive(false);
            row.name_text.text = string.Empty;
            row.value.text = string.Empty;
            return row;
        }

        internal static Ne2ResearchBar CreateResearchBar(string name, Transform parent, float height)
        {
            var knowledge = Resources.Load<ScrollWindow>("windows/list_knowledge").GetComponentInChildren<KnowledgeWindow>(true);
            var bar = Object.Instantiate(knowledge._progress_bar, parent, false);
            bar.name = name;
            var rootGo = bar.gameObject;
            var fill = bar.bar;
            var label = bar.textField;

            // DestroyImmediate StatBar component before first SetActive(true) so OnEnable/OnRectTransformDimensionsChange never resets label text to "0"
            Object.DestroyImmediate(bar);

            var rect = (RectTransform)rootGo.transform;
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            var size = rootGo.GetComponent<LayoutElement>() ?? rootGo.AddComponent<LayoutElement>();
            size.minHeight = height;
            size.preferredHeight = height;
            foreach (var graphic in rootGo.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            if (fill != null)
            {
                fill.anchorMin = new Vector2(0f, fill.anchorMin.y);
                fill.anchorMax = new Vector2(0f, fill.anchorMax.y);
                fill.offsetMin = new Vector2(0f, fill.offsetMin.y);
                fill.offsetMax = new Vector2(0f, fill.offsetMax.y);
            }
            return new Ne2ResearchBar { Root = rootGo, Fill = fill, Label = label };
        }

        internal static RectTransform CreateRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        internal static Image CreateImage(string name, Transform parent, Color? color = null)
        {
            var img = CreateRect(name, parent).gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            if (color.HasValue) img.color = color.Value;
            return img;
        }

        internal static Text CreateText(string name, Transform parent, int fontSize, Color color, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            var text = CreateRect(name, parent).gameObject.AddComponent<Text>();
            text.font = LocalizedTextManager.current_font;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(0.5f, -0.5f);
            return text;
        }

        internal static void Stretch(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        internal static void CopyImage(Image target, Image source)
        {
            target.sprite = source.sprite;
            target.material = source.material;
            target.fillCenter = source.fillCenter;
            target.color = source.color;
            target.type = source.type;
            target.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;
            target.preserveAspect = false;
        }

        private static T FindClone<T>(T source, Transform sourceRoot, Transform cloneRoot) where T : Component
        {
            var path = new Stack<string>();
            for (var t = source.transform; t != null && t != sourceRoot; t = t.parent)
                path.Push(t.name);
            var current = cloneRoot;
            while (path.Count > 0 && current != null)
                current = current.Find(path.Pop());
            return current != null ? current.GetComponent<T>() : null;
        }
    }
}
