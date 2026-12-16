using System;
using System.Collections.Generic;
using NeoModLoader.General;
using NeoModLoader.General.UI.Prefabs;
using NewEra2.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace NewEra2.UI
{
    internal sealed class Ne2StoneBanner
    {
        public GameObject Root;
        public Image Icon;
        public Text TitleText;
        public Text RightText;

        public void Set(string title, string rightText = "", string iconPath = null)
        {
            if (TitleText != null)
            {
                TitleText.font = LocalizedTextManager.current_font;
                TitleText.text = title ?? string.Empty;
            }
            if (RightText != null)
            {
                RightText.font = LocalizedTextManager.current_font;
                RightText.text = rightText ?? string.Empty;
                RightText.gameObject.SetActive(!string.IsNullOrEmpty(rightText));
            }
            if (Icon != null)
            {
                var sp = !string.IsNullOrEmpty(iconPath) ? Ne2WindowFactory.LoadIconSprite(iconPath) : null;
                Icon.sprite = sp;
                Icon.gameObject.SetActive(sp != null);
            }
        }
    }

    internal sealed class Ne2KpiPill
    {
        public GameObject Root;
        public Image Icon;
        public Text ValueText;
        public TipButton Tip;
    }

    internal sealed class Ne2OfficerHeader
    {
        public GameObject Root;
        public UiUnitAvatarElement Avatar;
        public Image FallbackAvatarIcon;
        public Text TitleText;
        public Text SubtitleText;
        public readonly List<Ne2KpiPill> Pills = new List<Ne2KpiPill>(3);
        public Actor BoundActor;

        public void Bind(
            Actor actor,
            string title,
            string subtitle,
            params (string IconPath, string Text, Color? Color, string TipTitleKey, string TipDescKey)[] kpis)
        {
            BoundActor = actor != null && !actor.isRekt() ? actor : null;

            if (Avatar != null)
            {
                if (BoundActor != null)
                {
                    Avatar.gameObject.SetActive(true);
                    Avatar.show(BoundActor);
                    if (FallbackAvatarIcon != null) FallbackAvatarIcon.gameObject.SetActive(false);
                }
                else
                {
                    Avatar.gameObject.SetActive(false);
                    if (FallbackAvatarIcon != null) FallbackAvatarIcon.gameObject.SetActive(true);
                }
            }
            else if (FallbackAvatarIcon != null)
            {
                FallbackAvatarIcon.gameObject.SetActive(true);
            }

            if (TitleText != null)
            {
                TitleText.font = LocalizedTextManager.current_font;
                TitleText.text = title ?? string.Empty;
            }
            if (SubtitleText != null)
            {
                SubtitleText.font = LocalizedTextManager.current_font;
                SubtitleText.text = subtitle ?? string.Empty;
            }

            int count = kpis != null ? kpis.Length : 0;
            for (int i = 0; i < Pills.Count; i++)
            {
                var pill = Pills[i];
                if (i < count)
                {
                    var item = kpis[i];
                    var sp = !string.IsNullOrEmpty(item.IconPath) ? Ne2WindowFactory.LoadIconSprite(item.IconPath) : null;
                    pill.Icon.sprite = sp;
                    pill.Icon.gameObject.SetActive(sp != null);
                    pill.ValueText.font = LocalizedTextManager.current_font;
                    pill.ValueText.text = item.Text ?? string.Empty;
                    pill.ValueText.color = item.Color ?? Ne2WindowFactory.GoldAccentColor;
                    if (pill.Tip != null)
                    {
                        bool hasTip = !string.IsNullOrEmpty(item.TipTitleKey);
                        pill.Tip.enabled = hasTip;
                        if (hasTip)
                        {
                            pill.Tip.textOnClick = item.TipTitleKey;
                            pill.Tip.textOnClickDescription = item.TipDescKey ?? string.Empty;
                        }
                    }
                    pill.Root.SetActive(true);
                }
                else
                {
                    pill.Root.SetActive(false);
                }
            }
        }
    }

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
    /// Shared native WorldBox pixel-art UI toolkit:
    /// - Wide ScrollWindow builder, screen clamping, and vertical-only scroll configuration;
    /// - Cached native prefabs (KeyValueFieldStats, Knowledge StatBar, SimpleButton sort-plate);
    /// - Unified sidebar WindowMetaTab injection, icon binding, tooltip setup, and localization helpers.
    /// </summary>
    internal static class Ne2WindowFactory
    {
        private const string MainInfoTabName = "Info";

        internal static readonly Color MutedColor = new Color(0.70f, 0.72f, 0.65f, 1f);
        internal static readonly Color AlertColor = new Color(0.95f, 0.48f, 0.42f, 1f);
        internal static readonly Color GoldAccentColor = new Color(1f, 0.90f, 0.56f, 1f);
        internal static readonly Color DividerColor = new Color(0.16f, 0.18f, 0.16f, 0.65f);

        private static ScrollWindow _cachedEmptyWindowPrefab;
        private static KeyValueField _cachedStatRowPrefab;
        private static StatBar _cachedKnowledgeBarPrefab;
        private static UiUnitAvatarElement _cachedAvatarPrefab;
        private static bool _avatarPrefabLoaded;

        internal static Sprite LoadIconSprite(string iconPath)
        {
            if (string.IsNullOrEmpty(iconPath)) return null;
            return SpriteTextureLoader.getSprite(iconPath)
                ?? (iconPath.StartsWith("ui/", StringComparison.Ordinal)
                    ? null
                    : SpriteTextureLoader.getSprite("ui/Icons/" + iconPath));
        }

        private static UiUnitAvatarElement GetAvatarPrefab()
        {
            if (!_avatarPrefabLoaded)
            {
                _avatarPrefabLoaded = true;
                _cachedAvatarPrefab = Resources.Load<UiUnitAvatarElement>("ui/UnitAvatarElement");
            }
            return _cachedAvatarPrefab;
        }

        internal static string Localize(string key) => LM.Has(key) ? LM.Get(key) : key;

        internal static string LocalizeOr(string key, string fallback) => LM.Has(key) ? LM.Get(key) : fallback;

        internal static KeyValueField GetStatRowPrefab()
        {
            if (_cachedStatRowPrefab == null)
                _cachedStatRowPrefab = Resources.Load<KeyValueField>("ui/KeyValueFieldStats");
            return _cachedStatRowPrefab;
        }

        private static ScrollWindow GetEmptyWindowPrefab()
        {
            if (_cachedEmptyWindowPrefab == null)
                _cachedEmptyWindowPrefab = Resources.Load<ScrollWindow>("windows/empty");
            return _cachedEmptyWindowPrefab;
        }

        private static StatBar GetKnowledgeBarPrefab()
        {
            if (_cachedKnowledgeBarPrefab == null)
            {
                var knowledge = Resources.Load<ScrollWindow>("windows/list_knowledge").GetComponentInChildren<KnowledgeWindow>(true);
                _cachedKnowledgeBarPrefab = knowledge._progress_bar;
            }
            return _cachedKnowledgeBarPrefab;
        }

        internal static ScrollWindow CreateWideWindow(string id, string parentWindowId, string iconPath, float width, float height)
        {
            var native = GetEmptyWindowPrefab();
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
            var backRoot = UnityEngine.Object.Instantiate(native._back_button_container, root.transform);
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
            window.close_background = UnityEngine.Object.Instantiate(native.close_background, root.transform);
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

        internal static void ConfigureVerticalScrollOnly(ScrollWindow window)
        {
            if (window?.scrollRect == null) return;
            window.scrollRect.horizontal = false;
            if (window.scrollRect.horizontalScrollbar != null)
            {
                window.scrollRect.horizontalScrollbar.gameObject.SetActive(false);
                window.scrollRect.horizontalScrollbar = null;
            }
            if (window.transform_scrollRect != null)
                Stretch(window.transform_scrollRect, new Vector2(8f, 8f), new Vector2(-24f, -30f));
        }

        internal static void FitWindowToCanvas(RectTransform windowRect, float designWidth, float designHeight, float frameMargin)
        {
            if (windowRect == null || CanvasMain.instance == null) return;
            var canvasRect = CanvasMain.instance.canvas_windows != null
                ? (RectTransform)CanvasMain.instance.canvas_windows.rootCanvas.transform
                : CanvasMain.instance.transformWindows as RectTransform;

            float maxW = canvasRect != null && canvasRect.rect.width > 100f
                ? canvasRect.rect.width - frameMargin * 2f
                : designWidth;
            float maxH = canvasRect != null && canvasRect.rect.height > 100f
                ? canvasRect.rect.height - 28f
                : designHeight;
            windowRect.sizeDelta = new Vector2(Mathf.Min(designWidth, maxW), Mathf.Min(designHeight, maxH));
        }

        internal static float GetBackOverhang()
        {
            var native = GetEmptyWindowPrefab();
            var frame = (RectTransform)native.transform.Find("Background");
            var button = (RectTransform)native._back_button.transform;
            float left = frame.InverseTransformPoint(button.TransformPoint(new Vector3(button.rect.xMin, 0f))).x;
            return Mathf.Max(0f, frame.rect.xMin - left);
        }

        internal static KeyValueField CreateStatRow(Transform parent, string name, string iconPath = null)
        {
            var row = UnityEngine.Object.Instantiate(GetStatRowPrefab(), parent);
            row.name = name;
            row.auto_odd_even_coloring = false;
            row.highlight_color = row.even_color;
            row._not_highlight_color = row.even_color;
            row.setEvenColor();
            if (row.background != null) row.background.raycastTarget = false;
            if (row.value != null && row.value.TryGetComponent<Button>(out var valBtn))
                valBtn.interactable = false;

            if (row.TryGetComponent<HorizontalLayoutGroup>(out var hlg))
            {
                hlg.childControlWidth = true;
                hlg.childForceExpandWidth = false;
                if (hlg.spacing < 4f) hlg.spacing = 4f;
            }
            if (row.icon != null)
            {
                var iconLe = row.icon.GetComponent<LayoutElement>() ?? row.icon.gameObject.AddComponent<LayoutElement>();
                iconLe.minWidth = 14f;
                iconLe.preferredWidth = 14f;
                iconLe.flexibleWidth = 0f;
                iconLe.minHeight = 14f;
                iconLe.preferredHeight = 14f;
                iconLe.flexibleHeight = 0f;
            }
            if (row.name_text != null)
            {
                var nameLe = row.name_text.GetComponent<LayoutElement>() ?? row.name_text.gameObject.AddComponent<LayoutElement>();
                nameLe.flexibleWidth = 1f;
            }
            if (row.value != null)
            {
                var valLe = row.value.GetComponent<LayoutElement>() ?? row.value.gameObject.AddComponent<LayoutElement>();
                valLe.flexibleWidth = 1f;
            }

            if (row.icon_secondary != null) row.icon_secondary.gameObject.SetActive(false);
            row.name_text.text = string.Empty;
            row.value.text = string.Empty;

            if (!string.IsNullOrEmpty(iconPath))
                SetRowIcon(row, iconPath);
            else if (row.icon != null)
                row.icon.gameObject.SetActive(false);

            return row;
        }

        internal static void SetRowIcon(KeyValueField row, string iconPath)
        {
            if (row?.icon == null) return;
            var sprite = LoadIconSprite(iconPath);
            if (sprite != null)
            {
                row.icon.sprite = sprite;
                row.icon.preserveAspect = true;
                row.icon.gameObject.SetActive(true);
            }
            else
            {
                row.icon.gameObject.SetActive(false);
            }
        }

        internal static void SetRowSprite(KeyValueField row, Sprite sprite)
        {
            if (row?.icon == null) return;
            if (sprite != null)
            {
                row.icon.sprite = sprite;
                row.icon.preserveAspect = true;
                row.icon.gameObject.SetActive(true);
            }
            else
            {
                row.icon.gameObject.SetActive(false);
            }
        }

        internal static void BindStatRow(KeyValueField row, string label, string value, Color? valueColor = null, string iconPath = null)
        {
            if (row == null) return;
            row.name_text.font = LocalizedTextManager.current_font;
            row.value.font = LocalizedTextManager.current_font;
            row.name_text.text = label;
            row.value.text = value;
            if (valueColor.HasValue)
                row.value.color = valueColor.Value;
            if (!string.IsNullOrEmpty(iconPath))
                SetRowIcon(row, iconPath);
        }

        internal static Button MakeRowClickable(KeyValueField row, UnityAction onClick)
        {
            if (row == null) return null;
            if (row.background != null)
            {
                row.background.raycastTarget = true;
                row.highlight_color = new Color(1f, 0.95f, 0.76f, 0.24f);
            }
            var btn = row.gameObject.GetComponent<Button>() ?? row.gameObject.AddComponent<Button>();
            btn.targetGraphic = row.background;
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick = new Button.ButtonClickedEvent();
            if (onClick != null) btn.onClick.AddListener(onClick);
            return btn;
        }

        internal static Ne2StoneBanner CreateStoneBanner(Transform parent, string name, int fontSize, string iconPath = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);

            var bg = go.GetComponent<Image>();
            bg.sprite = SpriteTextureLoader.getSprite("ui/special/windowInnerSliced");
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.75f, 0.78f, 0.72f, 0.72f);
            bg.raycastTarget = false;

            var le = go.GetComponent<LayoutElement>();
            le.minHeight = 19f;
            le.preferredHeight = 19f;

            var h = go.GetComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(6, 6, 2, 2);
            h.spacing = 4f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childForceExpandWidth = false;
            h.childControlHeight = true;
            h.childForceExpandHeight = false;

            var icon = CreateImage("Icon", go.transform);
            icon.preserveAspect = true;
            var iconLe = icon.gameObject.AddComponent<LayoutElement>();
            iconLe.minWidth = 13f;
            iconLe.preferredWidth = 13f;
            iconLe.minHeight = 13f;
            iconLe.preferredHeight = 13f;
            var sp = !string.IsNullOrEmpty(iconPath) ? LoadIconSprite(iconPath) : null;
            icon.sprite = sp;
            icon.gameObject.SetActive(sp != null);

            var title = CreateText("Title", go.transform, fontSize, GoldAccentColor, TextAnchor.MiddleLeft);
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            var titleLe = title.gameObject.AddComponent<LayoutElement>();
            titleLe.flexibleWidth = 1f;
            titleLe.minHeight = 14f;

            var right = CreateText("Right", go.transform, fontSize, new Color(1f, 0.94f, 0.76f, 1f), TextAnchor.MiddleRight);
            right.horizontalOverflow = HorizontalWrapMode.Overflow;
            var rightLe = right.gameObject.AddComponent<LayoutElement>();
            rightLe.minHeight = 14f;

            return new Ne2StoneBanner
            {
                Root = go,
                Icon = icon,
                TitleText = title,
                RightText = right
            };
        }

        internal static Ne2OfficerHeader CreateOfficerHeader(Transform parent, int fontSize, string name = "OfficerHeader")
        {
            var sliced = SpriteTextureLoader.getSprite("ui/special/windowInnerSliced");

            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);

            var bg = go.GetComponent<Image>();
            bg.sprite = sliced;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.52f);
            bg.raycastTarget = false;

            var le = go.GetComponent<LayoutElement>();
            le.minHeight = 38f;
            le.preferredHeight = 38f;

            var h = go.GetComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(6, 6, 4, 4);
            h.spacing = 6f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childForceExpandWidth = false;
            h.childControlHeight = true;
            h.childForceExpandHeight = false;

            // Left 30x30 recessed avatar box (clickable to inspect unit)
            var avatarBox = new GameObject("AvatarBox", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            avatarBox.transform.SetParent(go.transform, false);
            var abImg = avatarBox.GetComponent<Image>();
            abImg.sprite = sliced;
            abImg.type = Image.Type.Sliced;
            abImg.color = new Color(0.65f, 0.68f, 0.64f, 0.85f);
            abImg.raycastTarget = true;

            var abLe = avatarBox.GetComponent<LayoutElement>();
            abLe.minWidth = 30f;
            abLe.preferredWidth = 30f;
            abLe.minHeight = 30f;
            abLe.preferredHeight = 30f;

            var fallbackIcon = CreateImage("FallbackIcon", avatarBox.transform, new Color(0.70f, 0.73f, 0.67f, 0.55f));
            fallbackIcon.sprite = LoadIconSprite("ui/Icons/iconHumans");
            fallbackIcon.preserveAspect = true;
            Stretch(fallbackIcon.rectTransform, new Vector2(5f, 5f), new Vector2(-5f, -5f));

            UiUnitAvatarElement avatar = null;
            var avatarPrefab = GetAvatarPrefab();
            if (avatarPrefab != null)
            {
                avatar = UnityEngine.Object.Instantiate(avatarPrefab, avatarBox.transform, false);
                avatar.name = "LiveUnitAvatar";
                avatar.show_banner_kingdom = false;
                avatar.show_banner_clan = false;
                if (avatar.kingdomBanner != null) avatar.kingdomBanner.gameObject.SetActive(false);
                if (avatar.clanBanner != null) avatar.clanBanner.gameObject.SetActive(false);
                var avRect = (RectTransform)avatar.transform;
                avRect.anchorMin = avRect.anchorMax = avRect.pivot = new Vector2(0.5f, 0.5f);
                avRect.anchoredPosition = Vector2.zero;
                avRect.localScale = new Vector3(0.66f, 0.66f, 1f);
                avatar.gameObject.SetActive(false);
            }

            // Center title + subtitle
            var center = CreateRect("OfficerInfo", go.transform);
            var centerV = center.gameObject.AddComponent<VerticalLayoutGroup>();
            centerV.spacing = 1f;
            centerV.childAlignment = TextAnchor.MiddleLeft;
            centerV.childControlWidth = true;
            centerV.childForceExpandWidth = true;
            centerV.childControlHeight = true;
            centerV.childForceExpandHeight = false;
            var centerLe = center.gameObject.AddComponent<LayoutElement>();
            centerLe.flexibleWidth = 1f;
            centerLe.minHeight = 28f;

            var titleText = CreateText("Title", center, fontSize, new Color(1f, 0.95f, 0.80f, 1f), TextAnchor.MiddleLeft);
            titleText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var tLe = titleText.gameObject.AddComponent<LayoutElement>();
            tLe.minHeight = 14f;
            tLe.preferredHeight = 14f;

            var subText = CreateText("Subtitle", center, Mathf.Max(5, fontSize - 1), MutedColor, TextAnchor.MiddleLeft);
            subText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var sLe = subText.gameObject.AddComponent<LayoutElement>();
            sLe.minHeight = 12f;
            sLe.preferredHeight = 12f;

            // Right KPI pill host (up to 3 pills)
            var pillsHost = CreateRect("KpiPills", go.transform);
            var pillsH = pillsHost.gameObject.AddComponent<HorizontalLayoutGroup>();
            pillsH.spacing = 3f;
            pillsH.childAlignment = TextAnchor.MiddleRight;
            pillsH.childControlWidth = true;
            pillsH.childForceExpandWidth = false;
            pillsH.childControlHeight = true;
            pillsH.childForceExpandHeight = false;

            var header = new Ne2OfficerHeader
            {
                Root = go,
                Avatar = avatar,
                FallbackAvatarIcon = fallbackIcon,
                TitleText = titleText,
                SubtitleText = subText
            };

            for (int i = 0; i < 3; i++)
            {
                var pGo = new GameObject("KpiPill_" + i, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                pGo.transform.SetParent(pillsHost, false);
                var pImg = pGo.GetComponent<Image>();
                pImg.sprite = sliced;
                pImg.type = Image.Type.Sliced;
                pImg.color = new Color(0.55f, 0.58f, 0.54f, 0.72f);
                pImg.raycastTarget = true;

                var pH = pGo.GetComponent<HorizontalLayoutGroup>();
                pH.padding = new RectOffset(4, 5, 2, 2);
                pH.spacing = 2f;
                pH.childAlignment = TextAnchor.MiddleCenter;
                pH.childControlWidth = true;
                pH.childForceExpandWidth = false;
                pH.childControlHeight = true;
                pH.childForceExpandHeight = false;

                var pLe = pGo.GetComponent<LayoutElement>();
                pLe.minHeight = 18f;
                pLe.preferredHeight = 18f;

                var pIcon = CreateImage("Icon", pGo.transform);
                pIcon.preserveAspect = true;
                var piLe = pIcon.gameObject.AddComponent<LayoutElement>();
                piLe.minWidth = 11f;
                piLe.preferredWidth = 11f;
                piLe.minHeight = 11f;
                piLe.preferredHeight = 11f;

                var pVal = CreateText("Val", pGo.transform, Mathf.Max(5, fontSize - 1), GoldAccentColor, TextAnchor.MiddleCenter);
                pVal.horizontalOverflow = HorizontalWrapMode.Overflow;
                var pvLe = pVal.gameObject.AddComponent<LayoutElement>();
                pvLe.minHeight = 12f;

                var tip = pGo.AddComponent<TipButton>();
                tip.type = "tip";
                tip.showOnClick = false;
                tip.hoverAction = null;
                tip.setHoverAction(new TooltipAction(tip.showTooltipDefault), true);
                tip.enabled = false;

                pGo.SetActive(false);
                header.Pills.Add(new Ne2KpiPill { Root = pGo, Icon = pIcon, ValueText = pVal, Tip = tip });
            }

            var avBtn = avatarBox.GetComponent<Button>();
            avBtn.targetGraphic = abImg;
            avBtn.transition = Selectable.Transition.None;
            avBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            avBtn.onClick.AddListener(() =>
            {
                if (header.BoundActor != null && !header.BoundActor.isRekt() && !ScrollWindow.isAnimationActive())
                {
                    SelectedUnit.select(header.BoundActor);
                    ScrollWindow.showWindow("unit");
                }
            });

            return header;
        }

        internal static Sprite ResolveNodeSprite(NodeSystemKind system, string nodeId)
        {
            var mod = ModClass.I;
            if (string.IsNullOrEmpty(nodeId)) return LoadIconSprite("ui/Icons/iconKnowledge");
            switch (system)
            {
                case NodeSystemKind.Civilization:
                {
                    var civ = mod?.CivNodeLibrary?.Get(nodeId);
                    return LoadIconSprite(civ != null ? civ.IconPath : null) ?? LoadIconSprite("ui/Icons/iconCulture");
                }
                case NodeSystemKind.Development:
                {
                    var dev = mod?.KingdomDevLibrary?.Get(nodeId);
                    return dev?.getSprite() ?? LoadIconSprite("ui/Icons/iconCrown");
                }
                case NodeSystemKind.Management:
                {
                    if (nodeId.StartsWith("mgt_dir_", StringComparison.Ordinal)) return LoadIconSprite("ui/Icons/iconCulture");
                    if (nodeId.StartsWith("mgt_tax_", StringComparison.Ordinal)) return LoadIconSprite("ui/Icons/iconResGold");
                    if (nodeId.StartsWith("mgt_con_", StringComparison.Ordinal) || nodeId.StartsWith("mgt_mob_", StringComparison.Ordinal)) return LoadIconSprite("ui/Icons/iconWarriors");
                    if (nodeId.StartsWith("mgt_app_", StringComparison.Ordinal)) return LoadIconSprite("ui/Icons/iconCrown");
                    if (nodeId.StartsWith("mgt_enn_", StringComparison.Ordinal)) return LoadIconSprite("ui/Icons/iconClan");
                    if (nodeId.StartsWith("mgt_suc_", StringComparison.Ordinal)) return LoadIconSprite("ui/Icons/iconKings");
                    if (nodeId.StartsWith("mgt_prov_", StringComparison.Ordinal)) return LoadIconSprite("ui/Icons/iconCity");
                    return LoadIconSprite("ui/Icons/iconCrown");
                }
                default:
                    return ResolveTechSprite(nodeId);
            }
        }

        internal static Sprite ResolveTechSprite(string techId)
        {
            if (string.IsNullOrEmpty(techId)) return LoadIconSprite("ui/Icons/iconKnowledge");
            if (techId.Contains("tent") || techId.Contains("wood")) return LoadIconSprite("ui/Icons/iconResWood");
            if (techId.Contains("house") || techId.Contains("hall") || techId.Contains("quarters")) return LoadIconSprite("ui/Icons/iconCity");
            if (techId.Contains("market") || techId.Contains("gold")) return LoadIconSprite("ui/Icons/iconResGold");
            if (techId.Contains("temple") || techId.Contains("statue")) return LoadIconSprite("ui/Icons/iconCulture");
            if (techId.Contains("well") || techId.Contains("clean") || techId.Contains("herbal") || techId.Contains("doctor")) return LoadIconSprite("ui/Icons/iconHealth");
            if (techId.Contains("farm") || techId.Contains("crop") || techId.Contains("seed") || techId.Contains("windmill") || techId.Contains("compost") || techId.Contains("granary")) return LoadIconSprite("ui/Icons/iconResWheat");
            if (techId.Contains("fish") || techId.Contains("net")) return LoadIconSprite("ui/Icons/iconResFish");
            if (techId.Contains("port") || techId.Contains("ship") || techId.Contains("boat")) return LoadIconSprite("ui/Icons/iconBoat");
            if (techId.Contains("mine") || techId.Contains("stone") || techId.Contains("quarry") || techId.Contains("road") || techId.Contains("ore")) return LoadIconSprite("ui/Icons/iconResStone");
            if (techId.Contains("copper") || techId.Contains("bronze")) return LoadIconSprite("ui/Icons/iconResCommonMetals");
            if (techId.Contains("silver")) return LoadIconSprite("ui/Icons/iconResSilver");
            if (techId.Contains("mythril")) return LoadIconSprite("ui/Icons/iconResMythril");
            if (techId.Contains("adamantine")) return LoadIconSprite("ui/Icons/iconResAdamantine");
            if (techId.Contains("hide") || techId.Contains("bone")) return LoadIconSprite("ui/Icons/iconResLeather");
            if (techId.Contains("iron") || techId.Contains("steel") || techId.Contains("forge") || techId.Contains("smith") || techId.Contains("armor") || techId.Contains("weapon")) return LoadIconSprite("ui/Icons/iconAnvil");
            if (techId.Contains("barrack") || techId.Contains("tower") || techId.Contains("drill") || techId.Contains("shotgun") || techId.Contains("blaster") || techId.Contains("martial") || techId.Contains("legion")) return LoadIconSprite("ui/Icons/iconWarriors");
            if (techId.Contains("flame")) return LoadIconSprite("ui/Icons/iconFire");
            if (techId.Contains("book") || techId.Contains("archive") || techId.Contains("scrib") || techId.Contains("vault")) return LoadIconSprite("ui/Icons/iconBooks");
            if (techId.Contains("staff") || techId.Contains("ice") || techId.Contains("necro") || techId.Contains("rune") || techId.Contains("research")) return LoadIconSprite("ui/Icons/iconKnowledge");

            var asset = ModClass.I?.CityTechnologies?.Get(techId);
            if (asset != null)
            {
                switch (asset.CodexGroupId)
                {
                    case "codex_housing": return LoadIconSprite("ui/Icons/iconResWood");
                    case "codex_civic": return LoadIconSprite("ui/Icons/iconCity");
                    case "codex_works": return LoadIconSprite("ui/Icons/iconResStone");
                    case "codex_military": return LoadIconSprite("ui/Icons/iconWarriors");
                    case "codex_forging": return LoadIconSprite("ui/Icons/iconAnvil");
                    case "codex_relics": return LoadIconSprite("ui/Icons/iconReforge");
                }
            }
            return LoadIconSprite("ui/Icons/iconKnowledge");
        }

        internal static SimpleButton CreateSortActionButton(
            Transform parent,
            string name,
            string label,
            float width,
            UnityAction onClick,
            int maxFontSize)
        {
            var button = UnityEngine.Object.Instantiate(SimpleButton.Prefab, parent);
            button.name = name;
            button.Setup(onClick, null, label, new Vector2(width, 20f));
            button.Background.sprite = SpriteTextureLoader.getSprite("ui/tab_button_sort");
            button.Text.font = LocalizedTextManager.current_font;
            button.Text.resizeTextMaxSize = maxFontSize;
            var le = button.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = 20f;
            return button;
        }

        internal static GameObject CreateDivider(Transform parent, string name = "Divider")
        {
            var img = CreateImage(name, parent, DividerColor);
            var le = img.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 1f;
            le.preferredHeight = 1f;
            return img.gameObject;
        }

        internal static Ne2ResearchBar CreateResearchBar(string name, Transform parent, float height)
        {
            var bar = UnityEngine.Object.Instantiate(GetKnowledgeBarPrefab(), parent, false);
            bar.name = name;
            var rootGo = bar.gameObject;
            var fill = bar.bar;
            var label = bar.textField;

            // DestroyImmediate StatBar component before first SetActive(true) so OnEnable/OnRectTransformDimensionsChange never resets label text to "0"
            UnityEngine.Object.DestroyImmediate(bar);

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

        internal static float ResolveContentWidth(ScrollWindow window)
        {
            var vp = window.transform_viewport as RectTransform;
            if (vp != null && vp.rect.width > 120f)
                return Mathf.Max(160f, vp.rect.width - 14f);
            var bg = window.transform.Find("Background") as RectTransform;
            if (bg != null && bg.rect.width > 140f)
                return Mathf.Max(160f, bg.rect.width - 36f);
            return 190f;
        }

        internal static GameObject CreateTabContent(string name, Transform parent)
        {
            var rootGo = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            rootGo.SetActive(false);
            rootGo.transform.SetParent(parent, false);
            var layout = rootGo.GetComponent<VerticalLayoutGroup>();
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.spacing = 2f;
            layout.padding = new RectOffset(6, 6, 4, 4);
            return rootGo;
        }

        /// <summary>
        /// Ensures a native sidebar WindowMetaTab and its VerticalLayoutGroup content container exist on a ScrollWindow.
        /// Returns true if the tab/content was newly built during this call.
        /// </summary>
        internal static bool EnsureSidebarTab(
            ScrollWindow scrollWindow,
            string tabName,
            string contentName,
            string iconPath,
            string tipNameKey,
            string tipDescKey,
            Action<GameObject, WindowMetaTab> buildContent,
            Action onTabShown,
            out WindowMetaTab tab,
            out Transform contentTf,
            Action<WindowMetaTab> customTabInit = null)
        {
            tab = null;
            contentTf = null;
            if (scrollWindow?.tabs == null || scrollWindow.transform_content == null) return false;

            var tabs = scrollWindow.tabs;
            tab = tabs._tabs.Find(item => item != null && item.name == tabName);
            contentTf = scrollWindow.transform_content.Find(contentName);

            if (tab != null && contentTf != null && tabs._tabs.Contains(tab))
                return false;

            var infoTab = tabs._tabs.Find(t => IsUsableTab(t) && t.name == MainInfoTabName)
                ?? tabs.tab_default
                ?? tabs._tabs.Find(IsUsableTab)
                ?? tabs.GetComponentInChildren<WindowMetaTab>(true);

            if (tab == null)
            {
                if (infoTab == null) return false;
                tab = UnityEngine.Object.Instantiate(infoTab, tabs.transform);
                tab.name = tabName;
            }
            else
            {
                foreach (var elem in new List<Transform>(tab.tab_elements))
                {
                    if (elem != null && elem.name == contentName)
                        UnityEngine.Object.Destroy(elem.gameObject);
                }
            }

            tab.tab_elements.Clear();
            if (infoTab != null && infoTab != tab && infoTab.tab_elements != null)
            {
                for (int i = 0; i < infoTab.tab_elements.Count; i++)
                {
                    var elem = infoTab.tab_elements[i];
                    if (elem != null && elem.GetComponentInParent<HeaderContainer>() != null && !tab.tab_elements.Contains(elem))
                        tab.tab_elements.Add(elem);
                }
            }
            tab.container = tabs;
            if (!tabs._tabs.Contains(tab)) tabs._tabs.Add(tab);

            if (customTabInit != null)
                customTabInit(tab);
            else
                PlaceTabAfterMainInfo(tabs, tab);

            SetTabIcon(tab, iconPath);
            SetTabTooltip(tab, tipNameKey, tipDescKey);

            var rootGo = CreateTabContent(contentName, scrollWindow.transform_content);
            buildContent?.Invoke(rootGo, tab);

            tabs.addTabContent(tab, rootGo.transform);
            tab.tab_action = new WindowMetaTabEvent();
            tab.tab_action.AddListener(item =>
            {
                item.container.showTab(item);
                scrollWindow.GetComponentInChildren<StatsWindow>(true)?.updateStats();
                onTabShown?.Invoke();
            });
            tabs.refillTabsWithContent();
            contentTf = rootGo.transform;
            return true;
        }

        internal static void PlaceTabAfterMainInfo(WindowMetaTabButtonsContainer tabs, WindowMetaTab tab)
        {
            var cg = tab.GetComponent<CanvasGroup>();
            if (cg != null) cg.alpha = 1f;
            tab.gameObject.SetActive(true);

            var anchor = tabs._tabs.Find(t => t != tab && IsUsableTab(t) && t.name == MainInfoTabName)
                ?? tabs._tabs.Find(t => t != tab && IsUsableTab(t));
            if (anchor == null) return;

            tab.transform.SetParent(anchor.transform.parent, false);
            tab.transform.SetSiblingIndex(anchor.transform.GetSiblingIndex() + 1);
        }

        internal static bool IsUsableTab(WindowMetaTab tab)
        {
            if (tab == null || !tab.gameObject.activeSelf) return false;
            var cg = tab.GetComponent<CanvasGroup>();
            return cg == null || cg.alpha > 0.5f;
        }

        internal static void SetTabIcon(WindowMetaTab tab, string spritePath, string fallbackPath = null)
        {
            if (tab == null || string.IsNullOrEmpty(spritePath)) return;
            var sprite = SpriteTextureLoader.getSprite(spritePath)
                ?? (!string.IsNullOrEmpty(fallbackPath) ? SpriteTextureLoader.getSprite(fallbackPath) : null);
            if (sprite == null) return;

            foreach (var image in tab.GetComponentsInChildren<Image>(true))
            {
                if (image.transform == tab.transform) continue;
                image.sprite = sprite;
                return;
            }
        }

        internal static void SetTabTooltip(WindowMetaTab tab, string nameKey, string descriptionKey)
        {
            var tip = tab.GetComponent<TipButton>() ?? tab.gameObject.AddComponent<TipButton>();
            tab._tip_button = tip;
            tip.type = "tip";
            tip.textOnClick = nameKey;
            tip.textOnClickDescription = descriptionKey;
            tip.hoverAction = null;
            tip.setHoverAction(new TooltipAction(tip.showTooltipDefault), true);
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
