using System;
using System.Collections.Generic;
using System.Text;
using NeoModLoader.General;
using NewEra2.Civilization;
using NewEra2.Const;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native WorldBox-styled, bottom-up fog-of-war Civilization Tree window.
    /// Uses native CultureTraitButton pixel plates, native ui/Icons sprites, native font sizing,
    /// native dual-axis ScrollRect, and native Tooltip (tooltips/tooltip_normal).
    /// </summary>
    public sealed class CivTreeWindow : MonoBehaviour
    {
        private const string TooltipId = "ne2_civ_node";
        private const float DesignWidth = 640f;
        private const float DesignHeight = 356f;
        private const float MinZoom = 0.75f;
        private const float MaxZoom = 1.6f;
        private const float ZoomStep = 0.15f;

        private const float NodeSlotWidth = 72f;
        private const float NodeSlotHeight = 46f;
        private const float OrdinaryPlateSize = 24f;
        private const float CorePlateSize = 28f;

        internal static CivTreeWindow Instance { get; private set; }
        private static bool _tooltipRegistered;

        private ScrollWindow _window;
        private RectTransform _rect;
        private float _frameMargin;
        private RectTransform _canvasRoot;
        private RectTransform _edgesLayer;
        private RectTransform _nodesLayer;

        private Image _nativePlateTemplate;
        private Text _fontReference;

        private Culture _targetCulture;
        private float _zoom = 1f;
        private int _scrollToRootFrames;
        private float _activeCanvasWidth;
        private float _activeCanvasHeight;

        private static Culture _tooltipCulture;
        private static string _tooltipNodeId;

        internal static void Open(Culture culture)
        {
            if (culture == null || culture.isRekt()) return;
            if (Instance == null) Create();
            Instance._targetCulture = culture;
            Instance._zoom = 1f;
            Instance._scrollToRootFrames = 4;
            ScrollWindow.showWindow(Ne2Const.CivTreeWindowId);
            Instance.Refresh();
        }

        private static void Create()
        {
            EnsureTooltipRegistered();

            float frameMargin = Mathf.Max(16f, Ne2WindowFactory.GetBackOverhang() + 8f);
            var window = Ne2WindowFactory.CreateWideWindow(
                Ne2Const.CivTreeWindowId,
                "culture",
                "iconCulture",
                ResolveWindowWidth(frameMargin),
                DesignHeight);

            var inst = window.gameObject.AddComponent<CivTreeWindow>();
            Instance = inst;
            inst._window = window;
            inst._rect = (RectTransform)window.transform;
            inst._frameMargin = frameMargin;
            inst._fontReference = Resources.Load<KeyValueField>("ui/KeyValueFieldStats").name_text;
            inst._nativePlateTemplate = Resources.Load<Transform>("ui/culture_window_elements/CultureTraitButton")
                .GetComponentInChildren<IconOutline>(true)
                .GetComponent<Image>();

            var content = window.transform_content;
            inst._canvasRoot = Ne2WindowFactory.CreateRect("TreeCanvas", content);
            inst._canvasRoot.anchorMin = inst._canvasRoot.anchorMax = inst._canvasRoot.pivot = new Vector2(0f, 1f);
            inst._canvasRoot.anchoredPosition = Vector2.zero;

            inst._edgesLayer = Ne2WindowFactory.CreateRect("EdgesLayer", inst._canvasRoot);
            Ne2WindowFactory.Stretch(inst._edgesLayer, Vector2.zero, Vector2.zero);

            inst._nodesLayer = Ne2WindowFactory.CreateRect("NodesLayer", inst._canvasRoot);
            Ne2WindowFactory.Stretch(inst._nodesLayer, Vector2.zero, Vector2.zero);

            ScrollWindow._all_windows[Ne2Const.CivTreeWindowId] = window;
            window.create();
        }

        private static void EnsureTooltipRegistered()
        {
            if (_tooltipRegistered) return;
            if (AssetManager.tooltips.get(TooltipId) == null)
            {
                AssetManager.tooltips.add(new TooltipAsset
                {
                    id = TooltipId,
                    prefab_id = "tooltips/tooltip_normal",
                    callback = ShowNodeTooltip
                });
            }
            _tooltipRegistered = true;
        }

        private static float ResolveWindowWidth(float frameMargin)
        {
            var canvas = (RectTransform)CanvasMain.instance.canvas_windows.rootCanvas.transform;
            return Mathf.Min(DesignWidth, canvas.rect.width - 2f * frameMargin);
        }

        private void OnEnable()
        {
            if (_rect != null)
                _rect.sizeDelta = new Vector2(ResolveWindowWidth(_frameMargin), DesignHeight);
            if (_targetCulture == null || _targetCulture.isRekt())
                _targetCulture = SelectedMetas.selected_culture;
            Refresh();
        }

        private void OnDisable()
        {
            Tooltip.hideTooltipNow();
        }

        private void Update()
        {
            if (!gameObject.activeInHierarchy) return;

            if (_scrollToRootFrames > 0 && !ScrollWindow.isAnimationActive() && _window != null && _window.scrollRect != null)
            {
                _scrollToRootFrames--;
                if (_scrollToRootFrames == 0)
                {
                    Canvas.ForceUpdateCanvases();
                    _window.scrollRect.verticalNormalizedPosition = 0f;
                    _window.scrollRect.horizontalNormalizedPosition = 0.5f;
                }
            }

            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f && _window != null && _window.transform_viewport != null)
            {
                if (RectTransformUtility.RectangleContainsScreenPoint(_window.transform_viewport, Input.mousePosition))
                {
                    _zoom = Mathf.Clamp(_zoom + (wheel > 0f ? ZoomStep : -ZoomStep), MinZoom, MaxZoom);
                    ApplyZoomLayout();
                }
            }
        }

        private void ApplyZoomLayout()
        {
            var graph = ModClass.I?.CivNodeLibrary?.Graph;
            if (graph == null || _canvasRoot == null || _window == null) return;

            float cw = _activeCanvasWidth > 0f ? _activeCanvasWidth : graph.CanvasWidth;
            float ch = _activeCanvasHeight > 0f ? _activeCanvasHeight : graph.CanvasHeight;

            _canvasRoot.sizeDelta = new Vector2(cw, ch);
            _canvasRoot.localScale = new Vector3(_zoom, _zoom, 1f);
            _window.transform_content.sizeDelta = new Vector2(cw * _zoom, ch * _zoom);
        }

        internal void Refresh()
        {
            var mod = ModClass.I;
            if (mod == null || _targetCulture == null || _targetCulture.isRekt()) return;

            var graph = mod.CivNodeLibrary.Graph;
            var state = mod.CivTreeManager.Get(_targetCulture);
            var visibility = graph.EvaluateVisibility(state.OwnedNodes);

            // Native title rule: localized window name only, without culture name or slashes.
            _window.titleText.font = LocalizedTextManager.current_font;
            _window.titleText.text = GetLoc("ne2.ui.civ_tree_title");

            ClearChildren(_edgesLayer);
            ClearChildren(_nodesLayer);

            // Dynamically fit canvas height to revealed nodes only (hidden fog leaves no empty dead space).
            float highestVisibleY = float.MinValue;
            float lowestVisibleY = float.MaxValue;
            foreach (var node in graph.TopologicalOrder)
            {
                if (visibility[node.id] == CivNodeVisibility.Hidden) continue;
                float ny = graph.Layouts[node.id].Position.y;
                if (ny > highestVisibleY) highestVisibleY = ny;
                if (ny < lowestVisibleY) lowestVisibleY = ny;
            }

            float topPad = CivTreeGraph.PaddingY;
            float yShift = highestVisibleY > float.MinValue ? (-topPad - highestVisibleY) : 0f;
            float viewportWidth = _window.transform_viewport != null && _window.transform_viewport.rect.width > 100f
                ? _window.transform_viewport.rect.width
                : DesignWidth - 36f;

            _activeCanvasWidth = Mathf.Max(graph.CanvasWidth, viewportWidth);
            _activeCanvasHeight = highestVisibleY > float.MinValue
                ? Mathf.Max(260f, (highestVisibleY - lowestVisibleY) + topPad * 2f + 44f)
                : graph.CanvasHeight;

            float xCenterOffset = (_activeCanvasWidth - graph.CanvasWidth) * 0.5f;
            Vector2 ToCanvas(Vector2 raw) => new Vector2(raw.x + xCenterOffset, raw.y + yShift);

            // Draw pixel-clean dependency lines behind plates
            foreach (var node in graph.TopologicalOrder)
            {
                if (visibility[node.id] == CivNodeVisibility.Hidden) continue;
                Vector2 toPos = ToCanvas(graph.Layouts[node.id].Position);

                foreach (string reqId in node.Requirements)
                {
                    if (visibility[reqId] == CivNodeVisibility.Hidden) continue;
                    Vector2 fromPos = ToCanvas(graph.Layouts[reqId].Position);

                    bool bothDone = visibility[reqId] == CivNodeVisibility.Completed && visibility[node.id] == CivNodeVisibility.Completed;
                    bool unlocking = visibility[reqId] == CivNodeVisibility.Completed && visibility[node.id] == CivNodeVisibility.Unlockable;

                    Color lineColor = bothDone
                        ? Toolbox.makeColor("#d8bd75")
                        : unlocking
                            ? new Color(0.68f, 0.78f, 0.72f, 0.80f)
                            : new Color(0.28f, 0.27f, 0.25f, 0.55f);

                    DrawEdge(fromPos, toPos, lineColor, bothDone ? 1.8f : 1.3f);
                }
            }

            // Build native pixel-art node plates + icons + native-sized labels
            foreach (var node in graph.TopologicalOrder)
            {
                var vis = visibility[node.id];
                if (vis == CivNodeVisibility.Hidden) continue;
                BuildNativeNode(node, ToCanvas(graph.Layouts[node.id].Position), vis, state);
            }

            ApplyZoomLayout();
        }

        private void BuildNativeNode(CivNodeAsset node, Vector2 centerPos, CivNodeVisibility vis, CivTreeState state)
        {
            bool isCore = node.Kind == CivNodeKind.Core || node.Kind == CivNodeKind.Root;
            float plateSize = isCore ? CorePlateSize : OrdinaryPlateSize;

            var go = new GameObject("Node_" + node.id, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(_nodesLayer, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(NodeSlotWidth, NodeSlotHeight);
            rect.anchoredPosition = centerPos;

            var hitBg = go.GetComponent<Image>();
            hitBg.color = Color.clear;
            hitBg.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = hitBg;
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };

            // Native CultureTraitButton pixel plate
            var plate = Ne2WindowFactory.CreateImage("Plate", rect);
            Ne2WindowFactory.CopyImage(plate, _nativePlateTemplate);
            var plateRect = plate.rectTransform;
            plateRect.anchorMin = plateRect.anchorMax = plateRect.pivot = new Vector2(0.5f, 1f);
            plateRect.anchoredPosition = new Vector2(0f, -1f);
            plateRect.sizeDelta = new Vector2(plateSize, plateSize);

            // Preserve native CultureTraitButton dark pixel plate tint instead of tinting to stark white.
            Color basePlateColor = _nativePlateTemplate != null ? _nativePlateTemplate.color : new Color(0.20f, 0.22f, 0.19f, 0.92f);
            plate.color = vis switch
            {
                CivNodeVisibility.Completed => isCore
                    ? Color.Lerp(basePlateColor, Toolbox.makeColor("#d8bd75"), 0.28f)
                    : basePlateColor,
                CivNodeVisibility.Unlockable => basePlateColor,
                _ => new Color(basePlateColor.r * 0.72f, basePlateColor.g * 0.72f, basePlateColor.b * 0.72f, basePlateColor.a * 0.78f)
            };

            if (isCore && vis != CivNodeVisibility.Silhouette)
            {
                var outline = plate.gameObject.AddComponent<Outline>();
                outline.effectColor = vis == CivNodeVisibility.Completed
                    ? new Color(0.86f, 0.74f, 0.44f, 0.55f)
                    : new Color(0.65f, 0.72f, 0.60f, 0.36f);
                outline.effectDistance = new Vector2(0.5f, -0.5f);
            }

            // Native pixel icon inside plate
            var icon = Ne2WindowFactory.CreateImage("Icon", plateRect);
            icon.sprite = ResolveNodeSprite(node, vis);
            icon.preserveAspect = true;
            icon.color = vis switch
            {
                CivNodeVisibility.Completed => Color.white,
                CivNodeVisibility.Unlockable => new Color(0.76f, 0.78f, 0.74f, 1f),
                _ => new Color(0.32f, 0.33f, 0.30f, 0.85f)
            };
            Ne2WindowFactory.Stretch(icon.rectTransform, new Vector2(3f, 3f), new Vector2(-3f, -3f));

            // Warm native progress bar on bottom edge of plate for parallel Unlockable nodes
            if (vis == CivNodeVisibility.Unlockable)
            {
                float xp = state.GetXp(node.id);
                float ratio = node.BaseCost > 0f ? Mathf.Clamp01(xp / node.BaseCost) : 1f;

                var progBg = Ne2WindowFactory.CreateImage("ProgressBg", plateRect, new Color(0.08f, 0.08f, 0.08f, 0.82f));
                progBg.rectTransform.anchorMin = new Vector2(0.08f, 0.06f);
                progBg.rectTransform.anchorMax = new Vector2(0.92f, 0.19f);
                progBg.rectTransform.offsetMin = Vector2.zero;
                progBg.rectTransform.offsetMax = Vector2.zero;

                var progFill = Ne2WindowFactory.CreateImage("ProgressFill", progBg.rectTransform, Toolbox.makeColor("#d8bd75"));
                progFill.rectTransform.anchorMin = Vector2.zero;
                progFill.rectTransform.anchorMax = new Vector2(ratio, 1f);
                progFill.rectTransform.offsetMin = Vector2.zero;
                progFill.rectTransform.offsetMax = Vector2.zero;
            }

            // Native-sized text label below plate (matches KeyValueFieldStats fontSize ~7)
            var label = Ne2WindowFactory.CreateText(
                "Name",
                rect,
                _fontReference != null ? _fontReference.fontSize : 7,
                vis == CivNodeVisibility.Silhouette
                    ? new Color(0.55f, 0.53f, 0.49f, 0.88f)
                    : vis == CivNodeVisibility.Completed
                        ? (isCore ? Toolbox.makeColor("#f6dc93") : new Color(0.95f, 0.93f, 0.87f, 1f))
                        : new Color(0.84f, 0.88f, 0.86f, 0.95f),
                TextAnchor.UpperCenter);
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(1f, 0f);
            label.rectTransform.offsetMax = new Vector2(-1f, -(plateSize + 3f));
            label.text = vis == CivNodeVisibility.Silhouette ? "???" : GetLoc(node.NameKey);

            // Pointer forwarding: native Tooltip on hover/click while passing drag/scroll straight to ScrollRect
            var pointer = go.AddComponent<CivTreeNodePointer>();
            pointer.Scroll = _window.scrollRect;
            string capturedId = node.id;
            pointer.OnShowTip = () => ShowTooltipForNode(go, capturedId);
            pointer.OnHideTip = () => Tooltip.hideTooltipNow();
            btn.onClick.AddListener(() => ShowTooltipForNode(go, capturedId));
        }

        internal void TriggerTooltipForTest(string nodeId)
        {
            var tf = _nodesLayer != null ? _nodesLayer.Find("Node_" + nodeId) : null;
            if (tf != null) ShowTooltipForNode(tf.gameObject, nodeId);
        }

        private void ShowTooltipForNode(GameObject anchor, string nodeId)
        {
            if (_targetCulture == null || _targetCulture.isRekt()) return;
            _tooltipCulture = _targetCulture;
            _tooltipNodeId = nodeId;
            Tooltip.show(anchor, TooltipId, new TooltipData { custom_data_string = new CustomDataContainer<string>() });
        }

        private static void ShowNodeTooltip(Tooltip tooltip, string type, TooltipData data)
        {
            var mod = ModClass.I;
            var culture = _tooltipCulture;
            if (mod == null || culture == null || culture.isRekt() || string.IsNullOrEmpty(_tooltipNodeId)) return;

            var node = mod.CivNodeLibrary.Get(_tooltipNodeId);
            if (node == null) return;

            var state = mod.CivTreeManager.Get(culture);
            var visibility = mod.CivNodeLibrary.Graph.EvaluateVisibility(state.OwnedNodes);
            var vis = visibility[node.id];

            if (vis == CivNodeVisibility.Silhouette || vis == CivNodeVisibility.Hidden)
            {
                tooltip.setTitle(node.Kind == CivNodeKind.Core ? GetLoc("ne2.ui.silhouette_core") : GetLoc("ne2.ui.silhouette_node"));
                tooltip.setDescription(GetLoc("ne2.ui.silhouette_hint"));
                return;
            }

            string title = GetLoc(node.NameKey);
            tooltip.setTitle(node.Kind == CivNodeKind.Core || node.Kind == CivNodeKind.Root
                ? Toolbox.coloredText(title, "#f6dc93")
                : title);

            var sb = new StringBuilder();
            sb.Append(GetLoc(node.DescKey));
            sb.AppendLine();

            if (vis == CivNodeVisibility.Completed)
            {
                sb.AppendLine().Append(GetLoc("ne2.ui.detail_completed"));
            }
            else if (vis == CivNodeVisibility.Unlockable)
            {
                float xp = state.GetXp(node.id);
                float gain = state.GetLastGain(node.id);
                sb.AppendLine().AppendFormat(GetLoc("ne2.ui.detail_progress"), xp.ToString("0.0"), node.BaseCost.ToString("0"), gain.ToString("0.0"));
            }

            if (node.Requirements.Count > 0)
            {
                string reqCat = GetLoc("ne2.ui.req_category");
                foreach (string reqId in node.Requirements)
                {
                    var reqNode = mod.CivNodeLibrary.Get(reqId);
                    if (reqNode == null) continue;
                    bool met = state.OwnedNodes.Contains(reqId);
                    char mark = met ? '✓' : '✗';
                    string sym = LocalizedTextManager.current_font.HasCharacter(mark) ? mark.ToString() : met ? "√" : "×";
                    sb.AppendLine().Append(reqCat).Append(" · ").Append(GetLoc(reqNode.NameKey)).Append(' ').Append(sym);
                }
            }

            tooltip.setDescription(sb.ToString());
        }

        private static Sprite ResolveNodeSprite(CivNodeAsset node, CivNodeVisibility vis)
        {
            if (vis == CivNodeVisibility.Silhouette)
                return LoadIcon("ui/Icons/iconCultureForgotten", "ui/Icons/iconCulture");

            if (!string.IsNullOrEmpty(node.IconPath))
                return LoadIcon(node.IconPath, "ui/Icons/iconKnowledge");

            string path = node.Kind switch
            {
                CivNodeKind.Root => "ui/Icons/iconFire",
                CivNodeKind.Core => "ui/Icons/iconFavoriteStar",
                _ => node.Domain switch
                {
                    CivDomain.Agriculture => "ui/Icons/iconResBread",
                    CivDomain.Metallurgy => node.IsTextTransition ? "ui/Icons/iconResCommonMetals" : "ui/Icons/iconReforge",
                    CivDomain.Maritime => node.id == "civ_coastal_foraging" ? "ui/Icons/iconResFish" : "ui/Icons/iconBoat",
                    CivDomain.Knowledge => "ui/Icons/iconBooks",
                    CivDomain.Civic => "ui/Icons/iconCrown",
                    CivDomain.Military => "ui/Icons/iconWarriors",
                    _ => "ui/Icons/iconCulture"
                }
            };
            return LoadIcon(path, "ui/Icons/iconKnowledge");
        }

        private static Sprite LoadIcon(string path, string fallback)
        {
            return SpriteTextureLoader.getSprite(path) ?? SpriteTextureLoader.getSprite(fallback);
        }

        private void DrawEdge(Vector2 from, Vector2 to, Color color, float thickness)
        {
            var img = Ne2WindowFactory.CreateImage("Edge", _edgesLayer, color);
            var rect = img.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 0.5f);

            // Connect cleanly from the top of the lower plate to below the upper label without crossing text.
            Vector2 start = new Vector2(from.x, from.y + 23f);
            Vector2 end = new Vector2(to.x, to.y - 21f);
            Vector2 delta = end - start;
            float len = delta.magnitude;
            if (len < 1f) return;

            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            rect.anchoredPosition = start;
            rect.sizeDelta = new Vector2(len, thickness);
            rect.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        private static void ClearChildren(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
                Destroy(parent.GetChild(i).gameObject);
        }

        private static string GetLoc(string key) => LM.Has(key) ? LM.Get(key) : key;
    }

    internal sealed class CivTreeNodePointer : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        internal ScrollRect Scroll;
        internal Action OnShowTip;
        internal Action OnHideTip;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (Config.tooltips_active) OnShowTip?.Invoke();
        }

        public void OnPointerExit(PointerEventData eventData) => OnHideTip?.Invoke();
        public void OnInitializePotentialDrag(PointerEventData eventData) => Scroll?.OnInitializePotentialDrag(eventData);
        public void OnBeginDrag(PointerEventData eventData) => Scroll?.OnBeginDrag(eventData);
        public void OnDrag(PointerEventData eventData) => Scroll?.OnDrag(eventData);
        public void OnEndDrag(PointerEventData eventData) => Scroll?.OnEndDrag(eventData);
        public void OnScroll(PointerEventData eventData) => Scroll?.OnScroll(eventData);
    }
}
