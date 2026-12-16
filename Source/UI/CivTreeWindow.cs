using System;
using System.Collections.Generic;
using System.Text;
using NewEra2.Civilization;
using NewEra2.Const;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native WorldBox-styled, bottom-up fog-of-war Civilization Tree window.
    /// Pools node plates and dependency edges across refreshes to avoid Destroy/Instantiate churn.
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
        private const float NodeSlotHeight = 48f;
        private const float OrdinaryPlateSize = 24f;
        private const float CorePlateSize = 30f;

        internal static CivTreeWindow Instance { get; private set; }
        private static bool _tooltipRegistered;

        private sealed class NodeVisual
        {
            public string NodeId;
            public GameObject Root;
            public RectTransform Rect;
            public Image Plate;
            public Outline PlateOutline;
            public Image Icon;
            public GameObject ProgressBg;
            public RectTransform ProgressFill;
            public Text Label;
        }

        private ScrollWindow _window;
        private RectTransform _rect;
        private float _frameMargin;
        private RectTransform _canvasRoot;
        private RectTransform _edgesLayer;
        private RectTransform _nodesLayer;

        private Sprite _innerSlicedSprite;
        private int _nativeFontSize = 7;
        private Text _zoomLabel;

        private readonly List<Image> _edgePool = new List<Image>(160);
        private readonly List<NodeVisual> _nodePool = new List<NodeVisual>(112);
        private readonly Dictionary<string, CivNodeVisibility> _visibilityScratch = new Dictionary<string, CivNodeVisibility>(128, StringComparer.Ordinal);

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
            bool wasActive = Instance.isActiveAndEnabled;
            ScrollWindow.showWindow(Ne2Const.CivTreeWindowId);
            if (wasActive || !Instance.isActiveAndEnabled) Instance.Refresh();
        }

        private static void Create()
        {
            EnsureTooltipRegistered();

            float frameMargin = Mathf.Max(16f, Ne2WindowFactory.GetBackOverhang() + 8f);
            var window = Ne2WindowFactory.CreateWideWindow(
                Ne2Const.CivTreeWindowId,
                "culture",
                "iconCulture",
                DesignWidth,
                DesignHeight);

            var inst = window.gameObject.AddComponent<CivTreeWindow>();
            Instance = inst;
            inst._window = window;
            inst._rect = (RectTransform)window.transform;
            inst._frameMargin = frameMargin;
            Ne2WindowFactory.FitWindowToCanvas(inst._rect, DesignWidth, DesignHeight, frameMargin);

            var statRow = Ne2WindowFactory.GetStatRowPrefab();
            if (statRow?.name_text != null) inst._nativeFontSize = statRow.name_text.fontSize;
            inst._innerSlicedSprite = SpriteTextureLoader.getSprite("ui/special/windowInnerSliced");

            var content = window.transform_content;
            inst._canvasRoot = Ne2WindowFactory.CreateRect("TreeCanvas", content);
            inst._canvasRoot.anchorMin = inst._canvasRoot.anchorMax = inst._canvasRoot.pivot = new Vector2(0f, 1f);
            inst._canvasRoot.anchoredPosition = Vector2.zero;

            inst._edgesLayer = Ne2WindowFactory.CreateRect("EdgesLayer", inst._canvasRoot);
            Ne2WindowFactory.Stretch(inst._edgesLayer, Vector2.zero, Vector2.zero);

            inst._nodesLayer = Ne2WindowFactory.CreateRect("NodesLayer", inst._canvasRoot);
            Ne2WindowFactory.Stretch(inst._nodesLayer, Vector2.zero, Vector2.zero);

            inst.BuildFloatingHud(window.transform_scrollRect);

            ScrollWindow._all_windows[Ne2Const.CivTreeWindowId] = window;
            window.create();
        }

        private void BuildFloatingHud(Transform scrollArea)
        {
            if (scrollArea == null) return;
            var hud = new GameObject("TreeZoomHud", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
            hud.transform.SetParent(scrollArea, false);
            var rect = (RectTransform)hud.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-4f, -4f);
            rect.sizeDelta = new Vector2(96f, 18f);

            var bg = hud.GetComponent<Image>();
            bg.sprite = _innerSlicedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.55f, 0.58f, 0.54f, 0.85f);
            bg.raycastTarget = true;

            var h = hud.GetComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(3, 3, 2, 2);
            h.spacing = 2f;
            h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = true;
            h.childForceExpandWidth = false;
            h.childControlHeight = true;
            h.childForceExpandHeight = true;

            CreateHudButton(hud.transform, "-", 16f, () =>
            {
                _zoom = Mathf.Clamp(_zoom - ZoomStep, MinZoom, MaxZoom);
                ApplyZoomLayout();
            });

            _zoomLabel = Ne2WindowFactory.CreateText("ZoomPct", hud.transform, Mathf.Max(5, _nativeFontSize - 1), Color.white, TextAnchor.MiddleCenter);
            _zoomLabel.text = "100%";
            var zlLe = _zoomLabel.gameObject.AddComponent<LayoutElement>();
            zlLe.minWidth = 28f;
            zlLe.preferredWidth = 28f;

            CreateHudButton(hud.transform, "+", 16f, () =>
            {
                _zoom = Mathf.Clamp(_zoom + ZoomStep, MinZoom, MaxZoom);
                ApplyZoomLayout();
            });

            CreateHudButton(hud.transform, "\u25CE", 18f, () =>
            {
                _zoom = 1f;
                ApplyZoomLayout();
                _scrollToRootFrames = 2;
            });
        }

        private void CreateHudButton(Transform parent, string label, float width, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("HudBtn_" + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = _innerSlicedSprite;
            img.type = Image.Type.Sliced;
            img.color = new Color(0.28f, 0.31f, 0.27f, 0.85f);
            var le = go.GetComponent<LayoutElement>();
            le.minWidth = width;
            le.preferredWidth = width;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(onClick);

            var txt = Ne2WindowFactory.CreateText("Label", go.transform, Mathf.Max(5, _nativeFontSize - 1), Ne2WindowFactory.GoldAccentColor, TextAnchor.MiddleCenter);
            Ne2WindowFactory.Stretch(txt.rectTransform, Vector2.zero, Vector2.zero);
            txt.text = label;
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

        private void OnEnable()
        {
            Ne2WindowFactory.FitWindowToCanvas(_rect, DesignWidth, DesignHeight, _frameMargin);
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
            if (_zoomLabel != null)
            {
                _zoomLabel.font = LocalizedTextManager.current_font;
                _zoomLabel.text = $"{Mathf.RoundToInt(_zoom * 100f)}%";
            }
        }

        internal void Refresh()
        {
            var mod = ModClass.I;
            if (mod == null || _targetCulture == null || _targetCulture.isRekt()) return;

            var graph = mod.CivNodeLibrary.Graph;
            var state = mod.CivTreeManager.Get(_targetCulture);
            graph.EvaluateVisibilityInto(
                state.OwnedNodes,
                _visibilityScratch,
                node => mod.CivTreeSystem.IsExternalConditionMet(_targetCulture, state, node));

            _window.titleText.font = LocalizedTextManager.current_font;
            string baseTitle = Ne2WindowFactory.Localize("ne2.ui.civ_tree_title");
            string eraTag = CultureCivTab.FormatEraSummary(state);
            _window.titleText.text = $"{baseTitle} · {eraTag}";

            // Dynamically fit canvas height to revealed nodes only (hidden fog leaves no empty dead space).
            float highestVisibleY = float.MinValue;
            float lowestVisibleY = float.MaxValue;
            var topo = graph.TopologicalOrder;
            for (int i = 0; i < topo.Count; i++)
            {
                var node = topo[i];
                if (_visibilityScratch[node.id] == CivNodeVisibility.Hidden) continue;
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

            // Bind pooled dependency edges
            int edgeIndex = 0;
            for (int i = 0; i < topo.Count; i++)
            {
                var node = topo[i];
                var nodeVis = _visibilityScratch[node.id];
                if (nodeVis == CivNodeVisibility.Hidden) continue;
                Vector2 toPos = ToCanvas(graph.Layouts[node.id].Position);

                for (int r = 0; r < node.Requirements.Count; r++)
                {
                    string reqId = node.Requirements[r];
                    var reqVis = _visibilityScratch[reqId];
                    if (reqVis == CivNodeVisibility.Hidden) continue;
                    Vector2 fromPos = ToCanvas(graph.Layouts[reqId].Position);

                    bool bothDone = reqVis == CivNodeVisibility.Completed && nodeVis == CivNodeVisibility.Completed;
                    bool unlocking = reqVis == CivNodeVisibility.Completed && nodeVis == CivNodeVisibility.Unlockable;

                    Color lineColor = bothDone
                        ? Toolbox.makeColor("#d8bd75")
                        : unlocking
                            ? new Color(0.68f, 0.78f, 0.72f, 0.80f)
                            : new Color(0.28f, 0.27f, 0.25f, 0.55f);

                    BindEdge(ref edgeIndex, fromPos, toPos, lineColor, bothDone ? 1.8f : 1.3f);
                }
            }
            for (int i = edgeIndex; i < _edgePool.Count; i++)
                _edgePool[i].gameObject.SetActive(false);

            // Bind pooled node plates
            int nodeIndex = 0;
            for (int i = 0; i < topo.Count; i++)
            {
                var node = topo[i];
                var vis = _visibilityScratch[node.id];
                if (vis == CivNodeVisibility.Hidden) continue;
                BindNode(ref nodeIndex, mod.CivNodeLibrary, node, ToCanvas(graph.Layouts[node.id].Position), vis, state);
            }
            for (int i = nodeIndex; i < _nodePool.Count; i++)
                _nodePool[i].Root.SetActive(false);

            ApplyZoomLayout();
        }

        private NodeVisual CreateNodeVisual(int index)
        {
            var go = new GameObject("NodeSlot_" + index, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(_nodesLayer, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(NodeSlotWidth, NodeSlotHeight);

            var hitBg = go.GetComponent<Image>();
            hitBg.color = Color.clear;
            hitBg.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = hitBg;
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };

            var plate = Ne2WindowFactory.CreateImage("Plate", rect);
            plate.sprite = _innerSlicedSprite;
            plate.type = Image.Type.Sliced;
            var plateRect = plate.rectTransform;
            plateRect.anchorMin = plateRect.anchorMax = plateRect.pivot = new Vector2(0.5f, 1f);
            plateRect.anchoredPosition = new Vector2(0f, -1f);

            var outline = plate.gameObject.AddComponent<Outline>();
            outline.effectDistance = new Vector2(0.85f, -0.85f);
            outline.enabled = false;

            var icon = Ne2WindowFactory.CreateImage("Icon", plateRect);
            icon.preserveAspect = true;
            Ne2WindowFactory.Stretch(icon.rectTransform, new Vector2(3f, 3f), new Vector2(-3f, -3f));

            var progBg = Ne2WindowFactory.CreateImage("ProgressBg", plateRect, new Color(0.08f, 0.08f, 0.08f, 0.82f));
            progBg.rectTransform.anchorMin = new Vector2(0.08f, 0.06f);
            progBg.rectTransform.anchorMax = new Vector2(0.92f, 0.19f);
            progBg.rectTransform.offsetMin = Vector2.zero;
            progBg.rectTransform.offsetMax = Vector2.zero;

            var progFill = Ne2WindowFactory.CreateImage("ProgressFill", progBg.rectTransform, Toolbox.makeColor("#d8bd75"));
            progFill.rectTransform.anchorMin = Vector2.zero;
            progFill.rectTransform.anchorMax = Vector2.one;
            progFill.rectTransform.offsetMin = Vector2.zero;
            progFill.rectTransform.offsetMax = Vector2.zero;
            progBg.gameObject.SetActive(false);

            var label = Ne2WindowFactory.CreateText("Name", rect, _nativeFontSize, Color.white, TextAnchor.UpperCenter);
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(1f, 0f);

            var visual = new NodeVisual
            {
                Root = go,
                Rect = rect,
                Plate = plate,
                PlateOutline = outline,
                Icon = icon,
                ProgressBg = progBg.gameObject,
                ProgressFill = progFill.rectTransform,
                Label = label
            };

            var pointer = go.AddComponent<CivTreeNodePointer>();
            pointer.Scroll = _window.scrollRect;
            pointer.OnShowTip = () => ShowTooltipForNode(visual.Root, visual.NodeId);
            pointer.OnHideTip = () => Tooltip.hideTooltipNow();
            btn.onClick.AddListener(() => ShowTooltipForNode(visual.Root, visual.NodeId));

            return visual;
        }

        private void BindNode(
            ref int nodeIndex,
            CivNodeLibrary library,
            CivNodeAsset node,
            Vector2 centerPos,
            CivNodeVisibility vis,
            CivTreeState state)
        {
            while (_nodePool.Count <= nodeIndex)
                _nodePool.Add(CreateNodeVisual(_nodePool.Count));

            var visual = _nodePool[nodeIndex++];
            visual.NodeId = node.id;
            visual.Root.name = "Node_" + node.id;
            visual.Root.SetActive(true);
            visual.Rect.anchoredPosition = centerPos;

            bool isCore = node.Kind == CivNodeKind.Core || node.Kind == CivNodeKind.Root || node.Kind == CivNodeKind.Specialization;
            bool isSpec = node.Kind == CivNodeKind.Specialization;
            float plateSize = isCore ? CorePlateSize : OrdinaryPlateSize;
            visual.Plate.rectTransform.sizeDelta = new Vector2(plateSize, plateSize);

            visual.Plate.color = vis switch
            {
                CivNodeVisibility.Completed => isCore
                    ? (isSpec ? new Color(0.92f, 0.78f, 1f, 0.96f) : new Color(1f, 0.94f, 0.74f, 0.96f))
                    : new Color(0.96f, 0.96f, 0.90f, 0.88f),
                CivNodeVisibility.Unlockable => new Color(0.88f, 0.92f, 0.86f, 0.80f),
                _ => new Color(0.62f, 0.65f, 0.60f, 0.56f)
            };

            visual.PlateOutline.enabled = true;
            if (vis == CivNodeVisibility.Silhouette)
            {
                visual.PlateOutline.effectColor = isCore
                    ? new Color(0.68f, 0.62f, 0.44f, 0.55f)
                    : new Color(0.45f, 0.48f, 0.44f, 0.40f);
            }
            else if (vis == CivNodeVisibility.Completed)
            {
                visual.PlateOutline.effectColor = isSpec
                    ? Toolbox.makeColor("#C792EA")
                    : isCore
                        ? Toolbox.makeColor("#F5CE57")
                        : new Color(0.85f, 0.74f, 0.46f, 0.75f);
            }
            else
            {
                visual.PlateOutline.effectColor = isCore
                    ? new Color(0.95f, 0.82f, 0.40f, 0.72f)
                    : new Color(0.68f, 0.78f, 0.68f, 0.58f);
            }

            visual.Icon.sprite = ResolveNodeSprite(node, vis);
            visual.Icon.color = vis switch
            {
                CivNodeVisibility.Completed => Color.white,
                CivNodeVisibility.Unlockable => new Color(0.76f, 0.78f, 0.74f, 1f),
                _ => new Color(0.32f, 0.33f, 0.30f, 0.85f)
            };

            if (vis == CivNodeVisibility.Unlockable)
            {
                float xp = state.GetXp(node.id);
                float reqCost = CivEraSystem.GetEffectiveNodeCost(library, state, node);
                float ratio = reqCost > 0f ? Mathf.Clamp01(xp / reqCost) : 1f;
                visual.ProgressBg.SetActive(true);
                visual.ProgressFill.anchorMax = new Vector2(ratio, 1f);
            }
            else
            {
                visual.ProgressBg.SetActive(false);
            }

            visual.Label.font = LocalizedTextManager.current_font;
            visual.Label.color = vis == CivNodeVisibility.Silhouette
                ? new Color(0.55f, 0.53f, 0.49f, 0.88f)
                : vis == CivNodeVisibility.Completed
                    ? (isCore ? Toolbox.makeColor("#f6dc93") : new Color(0.95f, 0.93f, 0.87f, 1f))
                    : new Color(0.84f, 0.88f, 0.86f, 0.95f);
            visual.Label.rectTransform.offsetMax = new Vector2(-1f, -(plateSize + 3f));
            visual.Label.text = vis == CivNodeVisibility.Silhouette ? "???" : Ne2WindowFactory.Localize(node.NameKey);
        }

        private void BindEdge(ref int edgeIndex, Vector2 from, Vector2 to, Color color, float thickness)
        {
            Vector2 start = new Vector2(from.x, from.y + 24f);
            Vector2 end = new Vector2(to.x, to.y - 22f);
            float dx = end.x - start.x;
            float dy = end.y - start.y;
            if (Mathf.Abs(dx) < 1f && Mathf.Abs(dy) < 1f) return;

            // Orthogonal 3-segment stepped routing (vertical -> horizontal -> vertical)
            if (Mathf.Abs(dx) < 1.5f)
            {
                DrawAxisSegment(ref edgeIndex, start.x, Mathf.Min(start.y, end.y), thickness, Mathf.Abs(dy), color, isHorizontal: false);
                return;
            }

            float midY = (start.y + end.y) * 0.5f;
            DrawAxisSegment(ref edgeIndex, start.x, Mathf.Min(start.y, midY), thickness, Mathf.Abs(midY - start.y), color, isHorizontal: false);
            DrawAxisSegment(ref edgeIndex, Mathf.Min(start.x, end.x) - thickness * 0.5f, midY, Mathf.Abs(dx) + thickness, thickness, color, isHorizontal: true);
            DrawAxisSegment(ref edgeIndex, end.x, Mathf.Min(midY, end.y), thickness, Mathf.Abs(end.y - midY), color, isHorizontal: false);
        }

        private void DrawAxisSegment(ref int edgeIndex, float x, float y, float w, float h, Color color, bool isHorizontal)
        {
            if (w < 0.5f || h < 0.5f) return;
            while (_edgePool.Count <= edgeIndex)
            {
                var created = Ne2WindowFactory.CreateImage("Edge_" + _edgePool.Count, _edgesLayer, color);
                created.rectTransform.anchorMin = created.rectTransform.anchorMax = new Vector2(0f, 1f);
                _edgePool.Add(created);
            }

            var img = _edgePool[edgeIndex++];
            img.gameObject.SetActive(true);
            img.color = color;
            var rect = img.rectTransform;
            rect.localRotation = Quaternion.identity;
            if (isHorizontal)
            {
                rect.pivot = new Vector2(0f, 0.5f);
                rect.anchoredPosition = new Vector2(x, y);
                rect.sizeDelta = new Vector2(w, h);
            }
            else
            {
                rect.pivot = new Vector2(0.5f, 0f);
                rect.anchoredPosition = new Vector2(x, y);
                rect.sizeDelta = new Vector2(w, h);
            }
        }

        internal void TriggerTooltipForTest(string nodeId)
        {
            var tf = _nodesLayer != null ? _nodesLayer.Find("Node_" + nodeId) : null;
            if (tf != null) ShowTooltipForNode(tf.gameObject, nodeId);
        }

        private void ShowTooltipForNode(GameObject anchor, string nodeId)
        {
            if (_targetCulture == null || _targetCulture.isRekt() || string.IsNullOrEmpty(nodeId)) return;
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
            var visibility = mod.CivTreeSystem.EvaluateCultureVisibility(culture);
            var vis = visibility[node.id];

            if (vis == CivNodeVisibility.Silhouette || vis == CivNodeVisibility.Hidden)
            {
                if (node.Kind == CivNodeKind.Specialization && vis == CivNodeVisibility.Silhouette)
                {
                    var gate = CivEraSystem.EvaluateSpecializationGate(mod.CivNodeLibrary, state, node);
                    string specTitle = Ne2WindowFactory.Localize(node.NameKey);
                    tooltip.setTitle(Toolbox.coloredText(specTitle, "#f6dc93"));
                    var specSb = new StringBuilder();
                    specSb.Append(Ne2WindowFactory.Localize(node.DescKey)).AppendLine();
                    AppendSpecializationGateDetails(specSb, gate);
                    tooltip.setDescription(specSb.ToString());
                    return;
                }

                tooltip.setTitle(node.Kind == CivNodeKind.Core
                    ? Ne2WindowFactory.Localize("ne2.ui.silhouette_core")
                    : Ne2WindowFactory.Localize("ne2.ui.silhouette_node"));
                tooltip.setDescription(Ne2WindowFactory.Localize("ne2.ui.silhouette_hint"));
                return;
            }

            string title = Ne2WindowFactory.Localize(node.NameKey);
            tooltip.setTitle(node.Kind == CivNodeKind.Core || node.Kind == CivNodeKind.Root || node.Kind == CivNodeKind.Specialization
                ? Toolbox.coloredText(title, "#f6dc93")
                : title);

            var sb = new StringBuilder();
            sb.Append(Ne2WindowFactory.Localize(node.DescKey));
            sb.AppendLine();

            if (vis == CivNodeVisibility.Completed)
            {
                sb.AppendLine().Append(Ne2WindowFactory.Localize("ne2.ui.detail_completed"));
            }
            else if (vis == CivNodeVisibility.Unlockable)
            {
                float xp = state.GetXp(node.id);
                float gain = state.GetLastGain(node.id);
                float reqCost = CivEraSystem.GetEffectiveNodeCost(mod.CivNodeLibrary, state, node);
                sb.AppendLine().AppendFormat(
                    Ne2WindowFactory.Localize("ne2.ui.detail_progress"),
                    xp.ToString("0.0"),
                    reqCost.ToString("0"),
                    gain.ToString("0.0"));
            }

            if (node.Kind == CivNodeKind.Specialization && vis != CivNodeVisibility.Completed)
            {
                var gate = CivEraSystem.EvaluateSpecializationGate(mod.CivNodeLibrary, state, node);
                AppendSpecializationGateDetails(sb, gate);
            }

            if (node.Requirements.Count > 0)
            {
                string reqCat = Ne2WindowFactory.Localize("ne2.ui.req_category");
                for (int i = 0; i < node.Requirements.Count; i++)
                {
                    string reqId = node.Requirements[i];
                    var reqNode = mod.CivNodeLibrary.Get(reqId);
                    if (reqNode == null) continue;
                    bool met = state.OwnedNodes.Contains(reqId);
                    char mark = met ? '✓' : '✗';
                    string sym = LocalizedTextManager.current_font.HasCharacter(mark) ? mark.ToString() : met ? "√" : "×";
                    sb.AppendLine().Append(reqCat).Append(" · ").Append(Ne2WindowFactory.Localize(reqNode.NameKey)).Append(' ').Append(sym);
                }
            }

            tooltip.setDescription(sb.ToString());
        }

        private static void AppendSpecializationGateDetails(StringBuilder sb, SpecializationGateReport gate)
        {
            sb.AppendLine()
              .AppendFormat(
                  Ne2WindowFactory.LocalizeOr("ne2.ui.spec_gate_era", "Era: {0} / {1}"),
                  gate.CurrentEraLevel,
                  CivEraSystem.RequiredSpecEraLevel);
            sb.AppendLine()
              .AppendFormat(
                  Ne2WindowFactory.LocalizeOr("ne2.ui.spec_gate_tags", "Tag Amp: +{0}% / +{1}% (Top +{2}% / +{3}%)"),
                  Mathf.RoundToInt(gate.TagAmpSum * 100f),
                  Mathf.RoundToInt(gate.RequiredTagAmpSum * 100f),
                  Mathf.RoundToInt(gate.TopSingleTagAmp * 100f),
                  Mathf.RoundToInt(gate.RequiredTopSingleTagAmp * 100f));
            sb.AppendLine()
              .AppendFormat(
                  Ne2WindowFactory.LocalizeOr("ne2.ui.spec_gate_cost", "Effective Cost: {0}"),
                  Mathf.RoundToInt(gate.EffectiveXpCost));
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
