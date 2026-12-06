using System;
using System.Collections.Generic;
using NeoModLoader.General;
using NeoModLoader.General.UI.Prefabs;
using NewEra2.Civilization;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native-styled "Civilization Tree" subtab injected into CultureWindow.
    /// Uses native KeyValueFieldStats rows and native SimpleButton (ui/tab_button_sort) so it blends directly into WorldBox.
    /// </summary>
    internal static class CultureCivTab
    {
        private const string TabName = "NewEra2CivTreeTab";
        private const string ContentName = "NewEra2CivTreeContent";
        private const string MainInfoTabName = "Info";
        private const int MaxParallelRows = 6;

        private static WindowMetaTab _tab;
        private static CultureWindow _window;
        private static Transform _content;

        private static KeyValueField _rowProgress;
        private static KeyValueField _rowParallelCount;
        private static KeyValueField _rowDominant;
        private static KeyValueField _rowCorePop;
        private static KeyValueField _rowCoreInt;
        private static SimpleButton _openTreeButton;
        private static readonly List<KeyValueField> _parallelRows = new List<KeyValueField>();

        internal static void OnCultureWindowShow(CultureWindow window)
        {
            try
            {
                EnsureTab(window);
                Refresh();
            }
            catch (Exception e)
            {
                ModClass.LogWarning("CultureCivTab injection failed: " + e);
            }
        }

        private static void EnsureTab(CultureWindow window)
        {
            _window = window;
            var tabs = window.scroll_window.tabs;
            if (_tab != null && _content != null && tabs._tabs.Contains(_tab)) return;

            _tab = tabs._tabs.Find(t => t != null && t.name == TabName);
            if (_tab == null)
            {
                WindowMetaTab source = tabs._tabs.Find(IsUsableTab)
                    ?? tabs.GetComponentInChildren<WindowMetaTab>(true);
                _tab = UnityEngine.Object.Instantiate(source, tabs.transform);
                _tab.name = TabName;
            }
            else
            {
                foreach (var elem in new List<Transform>(_tab.tab_elements))
                {
                    if (elem != null && elem.name == ContentName)
                        UnityEngine.Object.Destroy(elem.gameObject);
                }
            }

            PlaceAfterMainInfo(tabs);
            _tab.tab_elements.Clear();
            _tab.container = tabs;
            if (!tabs._tabs.Contains(_tab)) tabs._tabs.Add(_tab);

            _content = BuildContent(window);

            _tab.tab_action = new WindowMetaTabEvent();
            _tab.tab_action.AddListener(item =>
            {
                item.container.showTab(item);
                Refresh();
            });
            tabs.addTabContent(_tab, _content);
            SetTabIcon(_tab, "ui/Icons/iconKnowledge");

            var tip = _tab.GetComponent<TipButton>() ?? _tab.gameObject.AddComponent<TipButton>();
            _tab._tip_button = tip;
            tip.type = "tip";
            tip.textOnClick = "ne2.tab.name";
            tip.textOnClickDescription = "ne2.tab.desc";
            tip.hoverAction = null;
            tip.setHoverAction(new TooltipAction(tip.showTooltipDefault), true);

            _content.gameObject.SetActive(false);
            tabs.refillTabsWithContent();
        }

        private static Transform BuildContent(CultureWindow window)
        {
            var host = window.scroll_window.transform_content;
            float width = ResolveContentWidth(window);

            var root = Ne2WindowFactory.CreateRect(ContentName, host);
            root.sizeDelta = new Vector2(width, 0f);

            var rootLe = root.gameObject.AddComponent<LayoutElement>();
            rootLe.minWidth = width;
            rootLe.preferredWidth = width;
            rootLe.flexibleWidth = 0f;

            var layout = root.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 4, 4);
            layout.spacing = 2f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            _rowProgress = Ne2WindowFactory.CreateStatRow(root, "RowProgress");
            _rowParallelCount = Ne2WindowFactory.CreateStatRow(root, "RowParallelCount");
            _rowDominant = Ne2WindowFactory.CreateStatRow(root, "RowDominant");
            _rowCorePop = Ne2WindowFactory.CreateStatRow(root, "RowCorePop");
            _rowCoreInt = Ne2WindowFactory.CreateStatRow(root, "RowCoreInt");

            // Native pixel-art button matching CityTechnologyView ("ui/tab_button_sort")
            _openTreeButton = UnityEngine.Object.Instantiate(SimpleButton.Prefab, root);
            _openTreeButton.name = "OpenCivTreeBtn";
            _openTreeButton.Setup(
                () => CivTreeWindow.Open(SelectedMetas.selected_culture),
                null,
                GetLoc("ne2.ui.open_civ_tree"),
                new Vector2(width - 12f, 20f));
            _openTreeButton.Background.sprite = SpriteTextureLoader.getSprite("ui/tab_button_sort");
            _openTreeButton.Text.font = LocalizedTextManager.current_font;
            _openTreeButton.Text.resizeTextMaxSize = _rowProgress.name_text.fontSize;
            var btnLe = _openTreeButton.gameObject.AddComponent<LayoutElement>();
            btnLe.preferredWidth = width - 12f;
            btnLe.preferredHeight = 20f;

            _parallelRows.Clear();
            for (int i = 0; i < MaxParallelRows; i++)
            {
                var row = Ne2WindowFactory.CreateStatRow(root, "ParallelRow_" + i);
                row.gameObject.SetActive(false);
                _parallelRows.Add(row);
            }

            return root;
        }

        internal static void Refresh()
        {
            var mod = ModClass.I;
            var culture = SelectedMetas.selected_culture;
            if (mod == null || culture == null || culture.isRekt() || _rowProgress == null) return;

            var graph = mod.CivNodeLibrary.Graph;
            var state = mod.CivTreeManager.Get(culture);
            var visibility = graph.EvaluateVisibility(state.OwnedNodes);

            var unlockables = new List<CivNodeAsset>();
            int revealed = 0;
            foreach (var node in graph.TopologicalOrder)
            {
                var vis = visibility[node.id];
                if (vis != CivNodeVisibility.Hidden) revealed++;
                if (vis == CivNodeVisibility.Unlockable) unlockables.Add(node);
            }

            string domName = string.IsNullOrEmpty(state.LastDominantKingdomName)
                ? GetLoc("ne2.ui.none")
                : state.LastDominantKingdomName;

            SetRow(_rowProgress, GetLoc("ne2.ui.row_completed"), $"{state.OwnedNodes.Count} / {revealed}");
            SetRow(_rowParallelCount, GetLoc("ne2.ui.row_parallel"), unlockables.Count.ToString());
            SetRow(_rowDominant, GetLoc("ne2.ui.row_dominant"), domName);
            SetRow(_rowCorePop, GetLoc("ne2.ui.row_core_pop"), $"{state.LastCorePopulation} / {state.LastTotalPopulation}");
            SetRow(_rowCoreInt, GetLoc("ne2.ui.row_core_int"), state.LastAverageCoreIntelligence.ToString("0.0"));

            if (_openTreeButton != null)
            {
                _openTreeButton.Text.font = LocalizedTextManager.current_font;
                _openTreeButton.Text.text = GetLoc("ne2.ui.open_civ_tree");
            }

            for (int i = 0; i < _parallelRows.Count; i++)
            {
                var row = _parallelRows[i];
                if (i < unlockables.Count)
                {
                    var node = unlockables[i];
                    float xp = state.GetXp(node.id);
                    float gain = state.GetLastGain(node.id);
                    int pct = node.BaseCost > 0f ? Mathf.RoundToInt(Mathf.Clamp01(xp / node.BaseCost) * 100f) : 100;
                    SetRow(row, GetLoc(node.NameKey), $"{pct}% (+{gain:0.0})");
                    row.gameObject.SetActive(true);
                }
                else
                {
                    row.gameObject.SetActive(false);
                }
            }
        }

        private static void SetRow(KeyValueField row, string label, string val)
        {
            row.name_text.font = LocalizedTextManager.current_font;
            row.value.font = LocalizedTextManager.current_font;
            row.name_text.text = label;
            row.value.text = val;
        }

        private static float ResolveContentWidth(CultureWindow window)
        {
            var vp = window.scroll_window.transform_viewport as RectTransform;
            if (vp != null && vp.rect.width > 120f)
                return Mathf.Max(160f, vp.rect.width - 14f);
            var bg = window.scroll_window.transform.Find("Background") as RectTransform;
            if (bg != null && bg.rect.width > 140f)
                return Mathf.Max(160f, bg.rect.width - 36f);
            return 190f;
        }

        private static void SetTabIcon(WindowMetaTab tab, string spritePath)
        {
            Sprite sprite = SpriteTextureLoader.getSprite(spritePath);
            if (sprite == null) return;
            foreach (var image in tab.GetComponentsInChildren<Image>(true))
            {
                if (image.transform == tab.transform) continue;
                image.sprite = sprite;
                return;
            }
        }

        private static void PlaceAfterMainInfo(WindowMetaTabButtonsContainer tabs)
        {
            var cg = _tab.GetComponent<CanvasGroup>();
            if (cg != null) cg.alpha = 1f;
            _tab.gameObject.SetActive(true);

            WindowMetaTab anchor = tabs._tabs.Find(t => IsUsableTab(t) && t.name == MainInfoTabName)
                ?? tabs._tabs.Find(IsUsableTab);
            if (anchor == null) return;

            _tab.transform.SetParent(anchor.transform.parent, false);
            _tab.transform.SetSiblingIndex(anchor.transform.GetSiblingIndex() + 1);
        }

        private static bool IsUsableTab(WindowMetaTab tab)
        {
            if (tab == null || !tab.gameObject.activeSelf) return false;
            var cg = tab.GetComponent<CanvasGroup>();
            return cg == null || cg.alpha > 0.5f;
        }

        private static string GetLoc(string key) => LM.Has(key) ? LM.Get(key) : key;
    }
}
