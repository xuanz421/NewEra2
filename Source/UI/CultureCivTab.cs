using System;
using System.Collections.Generic;
using NeoModLoader.General.UI.Prefabs;
using NewEra2.Civilization;
using NewEra2.History;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native-styled "Civilization Tree" subtab injected into CultureWindow.
    /// Features Era stone banner, icon-equipped metrics, side-by-side Tree/Ledger buttons,
    /// and compact icon + progress bar parallel node rows.
    /// </summary>
    internal static class CultureCivTab
    {
        internal const string TabName = "NewEra2CivTreeTab";
        private const string ContentName = "NewEra2CivTreeContent";
        private const int MaxParallelRows = 5;

        private sealed class ParallelNodeRow
        {
            public GameObject Root;
            public Image Icon;
            public Text NameText;
            public Ne2ResearchBar Bar;
        }

        private static Ne2StoneBanner _eraBanner;
        private static KeyValueField _rowTopTags;
        private static KeyValueField _rowDominant;
        private static KeyValueField _rowCorePop;
        private static SimpleButton _openTreeButton;
        private static SimpleButton _openLedgerButton;
        private static readonly List<ParallelNodeRow> ParallelRows = new List<ParallelNodeRow>();
        private static readonly Dictionary<string, CivNodeVisibility> VisibilityScratch = new Dictionary<string, CivNodeVisibility>(128, StringComparer.Ordinal);
        private static readonly List<CivNodeAsset> UnlockablesScratch = new List<CivNodeAsset>(32);
        private static readonly List<KeyValuePair<string, float>> TopTagsScratch = new List<KeyValuePair<string, float>>(17);

        internal static void OnCultureWindowShow(CultureWindow window)
        {
            if (window?.scroll_window == null) return;
            try
            {
                Ne2WindowFactory.EnsureSidebarTab(
                    window.scroll_window,
                    TabName,
                    ContentName,
                    "ui/Icons/iconKnowledge",
                    "ne2.tab.name",
                    "ne2.tab.desc",
                    (rootGo, _) => BuildContent(window.scroll_window, rootGo),
                    Refresh,
                    out _,
                    out _);
                Refresh();
            }
            catch (Exception e)
            {
                ModClass.LogWarning("CultureCivTab injection failed: " + e);
            }
        }

        private static void BuildContent(ScrollWindow scrollWindow, GameObject rootGo)
        {
            float width = Ne2WindowFactory.ResolveContentWidth(scrollWindow);
            var root = (RectTransform)rootGo.transform;
            root.sizeDelta = new Vector2(width, 0f);

            var rootLe = rootGo.GetComponent<LayoutElement>();
            rootLe.minWidth = width;
            rootLe.preferredWidth = width;
            rootLe.flexibleWidth = 0f;

            var rowSample = Ne2WindowFactory.GetStatRowPrefab();
            int fontSize = rowSample != null ? rowSample.name_text.fontSize : 7;

            _eraBanner = Ne2WindowFactory.CreateStoneBanner(root, "EraBanner", fontSize, "ui/Icons/iconCulture");

            _rowTopTags = Ne2WindowFactory.CreateStatRow(root, "RowTopTags", "ui/Icons/iconFavoriteStar");
            _rowDominant = Ne2WindowFactory.CreateStatRow(root, "RowDominant", "ui/Icons/iconCrown");
            _rowCorePop = Ne2WindowFactory.CreateStatRow(root, "RowCorePop", "ui/Icons/iconPopulation");

            // Side-by-side dual action bar (Open Civ Tree | Open Evolution Ledger)
            var btnBar = Ne2WindowFactory.CreateRect("ActionButtonsRow", root);
            var h = btnBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 4f;
            h.childControlWidth = true;
            h.childForceExpandWidth = true;
            h.childControlHeight = true;
            h.childForceExpandHeight = true;
            var barLe = btnBar.gameObject.AddComponent<LayoutElement>();
            barLe.minHeight = 20f;
            barLe.preferredHeight = 20f;

            float halfW = Mathf.Max(70f, (width - 16f) * 0.5f);
            _openTreeButton = Ne2WindowFactory.CreateSortActionButton(
                btnBar,
                "OpenCivTreeBtn",
                Ne2WindowFactory.Localize("ne2.ui.open_civ_tree"),
                halfW,
                () => CivTreeWindow.Open(SelectedMetas.selected_culture),
                fontSize);

            _openLedgerButton = Ne2WindowFactory.CreateSortActionButton(
                btnBar,
                "OpenHistoryLedgerBtn",
                Ne2WindowFactory.Localize("ne2.history.culture"),
                halfW,
                () => Ne2HistoryLedgerWindow.OpenScope(Ne2HistoryEntityType.Culture, SelectedMetas.selected_culture?.getID() ?? -1L),
                fontSize);

            ParallelRows.Clear();
            var sliced = SpriteTextureLoader.getSprite("ui/special/windowInnerSliced");
            for (int i = 0; i < MaxParallelRows; i++)
            {
                var rowGo = new GameObject("ParallelRow_" + i, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                rowGo.transform.SetParent(root, false);
                var bg = rowGo.GetComponent<Image>();
                bg.sprite = sliced;
                bg.type = Image.Type.Sliced;
                bg.color = new Color(1f, 1f, 1f, 0.42f);
                bg.raycastTarget = false;

                var rLe = rowGo.GetComponent<LayoutElement>();
                rLe.minHeight = 18f;
                rLe.preferredHeight = 18f;

                var rH = rowGo.GetComponent<HorizontalLayoutGroup>();
                rH.padding = new RectOffset(4, 4, 2, 2);
                rH.spacing = 4f;
                rH.childAlignment = TextAnchor.MiddleLeft;
                rH.childControlWidth = true;
                rH.childForceExpandWidth = false;
                rH.childControlHeight = true;
                rH.childForceExpandHeight = false;

                var icon = Ne2WindowFactory.CreateImage("Icon", rowGo.transform);
                icon.preserveAspect = true;
                var icLe = icon.gameObject.AddComponent<LayoutElement>();
                icLe.minWidth = 13f;
                icLe.preferredWidth = 13f;
                icLe.minHeight = 13f;
                icLe.preferredHeight = 13f;

                var nameText = Ne2WindowFactory.CreateText("Name", rowGo.transform, Mathf.Max(5, fontSize - 1), Color.white, TextAnchor.MiddleLeft);
                nameText.horizontalOverflow = HorizontalWrapMode.Overflow;
                var nLe = nameText.gameObject.AddComponent<LayoutElement>();
                nLe.flexibleWidth = 1f;
                nLe.minHeight = 12f;

                var bar = Ne2WindowFactory.CreateResearchBar("MiniBar", rowGo.transform, 11f);
                var bLe = bar.Root.GetComponent<LayoutElement>();
                bLe.minWidth = 72f;
                bLe.preferredWidth = 72f;

                rowGo.SetActive(false);
                ParallelRows.Add(new ParallelNodeRow { Root = rowGo, Icon = icon, NameText = nameText, Bar = bar });
            }
        }

        internal static void Refresh()
        {
            var mod = ModClass.I;
            var culture = SelectedMetas.selected_culture;
            if (mod == null || culture == null || culture.isRekt() || _eraBanner == null) return;

            var graph = mod.CivNodeLibrary.Graph;
            var state = mod.CivTreeManager.Get(culture);
            graph.EvaluateVisibilityInto(
                state.OwnedNodes,
                VisibilityScratch,
                node => mod.CivTreeSystem.IsExternalConditionMet(culture, state, node));

            UnlockablesScratch.Clear();
            int revealed = 0;
            var topo = graph.TopologicalOrder;
            for (int i = 0; i < topo.Count; i++)
            {
                var node = topo[i];
                var vis = VisibilityScratch[node.id];
                if (vis != CivNodeVisibility.Hidden) revealed++;
                if (vis == CivNodeVisibility.Unlockable) UnlockablesScratch.Add(node);
            }

            // Sort unlockable nodes by completion ratio descending so most imminent nodes appear first
            UnlockablesScratch.Sort((a, b) =>
            {
                float ca = CivEraSystem.GetEffectiveNodeCost(mod.CivNodeLibrary, state, a);
                float cb = CivEraSystem.GetEffectiveNodeCost(mod.CivNodeLibrary, state, b);
                float ra = ca > 0f ? state.GetXp(a.id) / ca : 1f;
                float rb = cb > 0f ? state.GetXp(b.id) / cb : 1f;
                return rb.CompareTo(ra);
            });

            _eraBanner.Set(FormatEraSummary(state), $"{state.OwnedNodes.Count} / {revealed}", "ui/Icons/iconCulture");

            string domName = string.IsNullOrEmpty(state.LastDominantKingdomName)
                ? Ne2WindowFactory.Localize("ne2.ui.none")
                : state.LastDominantKingdomName;

            Ne2WindowFactory.BindStatRow(_rowTopTags, Ne2WindowFactory.Localize("ne2.ui.row_top_tags"), FormatTopTags(state, 3));
            Ne2WindowFactory.BindStatRow(_rowDominant, Ne2WindowFactory.Localize("ne2.ui.row_dominant"), domName);
            Ne2WindowFactory.BindStatRow(
                _rowCorePop,
                Ne2WindowFactory.Localize("ne2.ui.row_core_pop"),
                $"{state.LastCorePopulation}/{state.LastTotalPopulation} · {state.LastAverageCoreIntelligence:0.0}");

            if (_openTreeButton != null)
            {
                _openTreeButton.Text.font = LocalizedTextManager.current_font;
                _openTreeButton.Text.text = Ne2WindowFactory.Localize("ne2.ui.open_civ_tree");
            }
            if (_openLedgerButton != null)
            {
                _openLedgerButton.Text.font = LocalizedTextManager.current_font;
                _openLedgerButton.Text.text = Ne2WindowFactory.Localize("ne2.history.culture");
            }

            for (int i = 0; i < ParallelRows.Count; i++)
            {
                var row = ParallelRows[i];
                if (i < UnlockablesScratch.Count)
                {
                    var node = UnlockablesScratch[i];
                    float xp = state.GetXp(node.id);
                    float gain = state.GetLastGain(node.id);
                    float reqCost = CivEraSystem.GetEffectiveNodeCost(mod.CivNodeLibrary, state, node);
                    float ratio = reqCost > 0f ? Mathf.Clamp01(xp / reqCost) : 1f;
                    int pct = Mathf.RoundToInt(ratio * 100f);

                    row.Icon.sprite = Ne2WindowFactory.LoadIconSprite(node.IconPath) ?? Ne2WindowFactory.LoadIconSprite("ui/Icons/iconKnowledge");
                    row.NameText.font = LocalizedTextManager.current_font;
                    row.NameText.text = Ne2WindowFactory.Localize(node.NameKey);
                    row.Bar.Set(ratio, gain > 0.05f ? $"{pct}% (+{gain:0.#})" : $"{pct}%");
                    row.Root.SetActive(true);
                }
                else
                {
                    row.Root.SetActive(false);
                }
            }
        }

        internal static string FormatEraSummary(CivTreeState state)
        {
            if (state == null || state.EraLevel <= 0)
                return Ne2WindowFactory.LocalizeOr("ne2.era.level_0", "Dawn");

            string roman = state.EraLevel switch
            {
                1 => "I",
                2 => "II",
                3 => "III",
                _ => "IV"
            };
            string titleKey = state.CurrentEraTitleKey;
            string title = !string.IsNullOrEmpty(titleKey)
                ? Ne2WindowFactory.LocalizeOr(titleKey, titleKey)
                : Ne2WindowFactory.LocalizeOr("ne2.era.level_" + state.EraLevel, roman);
            return $"{roman} · {title}";
        }

        internal static string FormatTopTags(CivTreeState state, int maxCount)
        {
            if (state == null || state.TagAmplifiers.Count == 0)
                return Ne2WindowFactory.Localize("ne2.ui.none");

            TopTagsScratch.Clear();
            foreach (var pair in state.TagAmplifiers)
            {
                if (pair.Value > 0.001f)
                    TopTagsScratch.Add(pair);
            }
            if (TopTagsScratch.Count == 0)
                return Ne2WindowFactory.Localize("ne2.ui.none");

            TopTagsScratch.Sort((a, b) =>
            {
                int cmp = b.Value.CompareTo(a.Value);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Key, b.Key);
            });

            int count = Math.Min(maxCount, TopTagsScratch.Count);
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < count; i++)
            {
                if (i > 0) sb.Append(" · ");
                string tagName = Ne2WindowFactory.LocalizeOr("ne2_tag_" + TopTagsScratch[i].Key, TopTagsScratch[i].Key);
                sb.Append(tagName).Append(" +").Append(Mathf.RoundToInt(TopTagsScratch[i].Value * 100f)).Append('%');
            }
            return sb.ToString();
        }
    }
}
