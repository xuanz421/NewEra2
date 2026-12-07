using System;
using System.Collections.Generic;
using System.Linq;
using NeoModLoader.General;
using NewEra2.Careers;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native WorldBox-styled Individual Career tab injected into UnitWindow for sapient non-boat units.
    /// Displays active profession, 4-tier rank, proficiency bar, effective tenure, species slow-burn factor,
    /// decade switch countdown/history, and accumulated permanent career stat bonuses.
    /// </summary>
    public sealed class UnitCareerTab : MonoBehaviour
    {
        internal const string TabName = "NewEra2UnitCareerTab";
        private const string ContentName = "NewEra2UnitCareerContent";
        private const string MainInfoTabName = "Info";

        private ScrollWindow _window;
        private WindowMetaTab _tab;
        private LayoutElement _size;
        private KeyValueField _rowCareer;
        private KeyValueField _rowRank;
        private Ne2ResearchBar _proficiencyBar;
        private KeyValueField _rowTenure;
        private KeyValueField _rowLifespanRate;
        private KeyValueField _rowDecadeSwitch;
        private KeyValueField _rowSwitchHistory;
        private KeyValueField _rowGrowthBonuses;
        private Color _defaultValueColor;
        private static readonly Color MutedValueColor = new Color(0.70f, 0.72f, 0.65f, 1f);

        internal int VisibleRowCount { get; private set; }

        internal static void Ensure(UnitWindow owner)
        {
            if (owner == null || owner.scroll_window == null) return;
            try
            {
                var actor = owner.actor;
                bool eligible = actor != null && !actor.isRekt() && actor.asset != null && !actor.asset.is_boat && actor.isSapient();

                var tabs = owner.scroll_window.tabs;
                var tab = tabs._tabs.Find(item => item != null && item.name == TabName);
                Transform contentTf = owner.scroll_window.transform_content.Find(ContentName);

                if (!eligible)
                {
                    if (tab != null)
                    {
                        tab.toggleActive(false);
                        tabs.refillTabsWithContent();
                    }
                    return;
                }

                if (tab == null || contentTf == null)
                {
                    if (tab == null)
                    {
                        var source = tabs._tabs.Find(IsUsableTab)
                            ?? tabs.GetComponentInChildren<WindowMetaTab>(true);
                        if (source == null) return;
                        tab = Instantiate(source, tabs.transform);
                        tab.name = TabName;
                    }
                    else
                    {
                        foreach (var elem in new List<Transform>(tab.tab_elements))
                        {
                            if (elem != null && elem.name == ContentName)
                                Destroy(elem.gameObject);
                        }
                    }

                    PlaceAfterMainInfo(tabs, tab);
                    tab.tab_elements.Clear();
                    tab.container = tabs;
                    if (!tabs._tabs.Contains(tab)) tabs._tabs.Add(tab);

                    SetTabIcon(tab, "ui/Icons/citizen_jobs/iconCitizenJobFarmer");

                    var rootGo = new GameObject(ContentName, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
                    rootGo.SetActive(false);
                    rootGo.transform.SetParent(owner.scroll_window.transform_content, false);
                    var layout = rootGo.GetComponent<VerticalLayoutGroup>();
                    layout.childControlWidth = true;
                    layout.childForceExpandWidth = true;
                    layout.childControlHeight = true;
                    layout.childForceExpandHeight = false;
                    layout.childAlignment = TextAnchor.UpperCenter;
                    layout.spacing = 2f;
                    layout.padding = new RectOffset(6, 6, 4, 4);

                    var view = rootGo.AddComponent<UnitCareerTab>();
                    view._window = owner.scroll_window;
                    view._tab = tab;
                    view._size = rootGo.GetComponent<LayoutElement>();
                    view.Build(owner);

                    tabs.addTabContent(tab, rootGo.transform);
                    tab.tab_action = new WindowMetaTabEvent();
                    tab.tab_action.AddListener(item =>
                    {
                        item.container.showTab(item);
                        view.Refresh();
                    });
                    tabs.refillTabsWithContent();
                    contentTf = rootGo.transform;
                }

                tab.toggleActive(true);
                tabs.refillTabsWithContent();

                var tip = tab.GetComponent<TipButton>() ?? tab.gameObject.AddComponent<TipButton>();
                tab._tip_button = tip;
                tip.type = "tip";
                tip.textOnClick = "ne2.career.tab_name";
                tip.textOnClickDescription = "ne2.career.tab_desc";
                tip.hoverAction = null;
                tip.setHoverAction(new TooltipAction(tip.showTooltipDefault), true);

                var tabView = contentTf.GetComponent<UnitCareerTab>();
                tabView._tab = tab;
                tabView.Refresh();
            }
            catch (Exception e)
            {
                ModClass.LogWarning("UnitCareerTab injection failed: " + e);
            }
        }

        private void Build(UnitWindow owner)
        {
            float width = ResolveContentWidth(owner);
            var rootRect = (RectTransform)transform;
            rootRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            _size.minWidth = width;
            _size.preferredWidth = width;
            _size.flexibleWidth = 0f;

            _rowCareer = Ne2WindowFactory.CreateStatRow(transform, "RowCareer");
            _defaultValueColor = _rowCareer.value.color;
            _rowRank = Ne2WindowFactory.CreateStatRow(transform, "RowRank");
            _proficiencyBar = Ne2WindowFactory.CreateResearchBar("ProficiencyBar", transform, 14f);
            _rowTenure = Ne2WindowFactory.CreateStatRow(transform, "RowTenure");
            _rowLifespanRate = Ne2WindowFactory.CreateStatRow(transform, "RowLifespanRate");
            _rowDecadeSwitch = Ne2WindowFactory.CreateStatRow(transform, "RowDecadeSwitch");
            _rowSwitchHistory = Ne2WindowFactory.CreateStatRow(transform, "RowSwitchHistory");
            _rowGrowthBonuses = Ne2WindowFactory.CreateStatRow(transform, "RowGrowthBonuses");
        }

        private void OnEnable()
        {
            if (_window != null) Refresh();
        }

        internal void Refresh()
        {
            var mod = ModClass.I;
            var actor = SelectedUnit.unit;
            if (mod?.CareerSystem == null || actor == null || actor.isRekt() || _rowCareer == null) return;

            var snap = mod.CareerSystem.BuildSnapshot(actor);
            var asset = !string.IsNullOrEmpty(snap.CareerId) ? mod.CareerLibrary.Get(snap.CareerId) : null;

            if (_tab != null && asset != null && !string.IsNullOrEmpty(asset.IconPath))
                SetTabIcon(_tab, asset.IconPath);

            int rows = 5;
            if (asset != null)
            {
                SetRow(_rowCareer, GetLoc("ne2.career.row_current"), GetLoc(asset.NameKey), _defaultValueColor);
                string rankName = GetLoc(CareerLibrary.GetRankLocaleKey(snap.Rank));
                int tierNum = (int)snap.Rank + 1;
                SetRow(_rowRank, GetLoc("ne2.career.row_rank"), $"{rankName} ({tierNum} / 4)", _defaultValueColor);

                if (snap.Rank >= CareerRank.Elite)
                {
                    _proficiencyBar.Set(1f, $"{GetLoc("ne2.career.rank.elite")} · {snap.Proficiency:0.0}");
                    SetRow(_rowTenure, GetLoc("ne2.career.row_tenure"),
                        $"{snap.ActualTenureYears} {GetLoc("ne2.career.years_unit")} ({GetLoc("ne2.career.eff_short")} {snap.EffectiveTenureYears:0.0})",
                        _defaultValueColor);
                }
                else
                {
                    float ratio = snap.NextRankProficiency > 0f ? snap.Proficiency / snap.NextRankProficiency : 0f;
                    _proficiencyBar.Set(ratio, $"{snap.Proficiency:0.0} / {snap.NextRankProficiency:0.#}");
                    SetRow(_rowTenure, GetLoc("ne2.career.row_tenure"),
                        $"{snap.ActualTenureYears} {GetLoc("ne2.career.years_unit")} ({GetLoc("ne2.career.eff_short")} {snap.EffectiveTenureYears:0.0} / {snap.NextRankEffectiveYears:0.#})",
                        _defaultValueColor);
                }

                SetRow(_rowDecadeSwitch, GetLoc("ne2.career.row_switch_timer"),
                    $"{snap.YearsUntilSwitchReview} {GetLoc("ne2.career.years_unit")}", _defaultValueColor);
            }
            else
            {
                string uninitKey = snap.IsAdult ? "ne2.career.unassigned_adult" : "ne2.career.unassigned_youth";
                SetRow(_rowCareer, GetLoc("ne2.career.row_current"), GetLoc(uninitKey), MutedValueColor);
                SetRow(_rowRank, GetLoc("ne2.career.row_rank"), GetLoc("ne2.ui.none"), MutedValueColor);
                _proficiencyBar.Set(0f, "0 / " + CareerSystem.RegularReqProficiency.ToString("0"));
                SetRow(_rowTenure, GetLoc("ne2.career.row_tenure"), "0", MutedValueColor);
                SetRow(_rowDecadeSwitch, GetLoc("ne2.career.row_switch_timer"), GetLoc("ne2.ui.none"), MutedValueColor);
            }

            SetRow(_rowLifespanRate, GetLoc("ne2.career.row_lifespan_rate"),
                $"{snap.SpeciesBaseLifespan:0} · x{snap.SlowdownFactor:0.00}", _defaultValueColor);

            if (snap.SwitchCount > 0)
            {
                var prevAsset = !string.IsNullOrEmpty(snap.PreviousCareerId) ? mod.CareerLibrary.Get(snap.PreviousCareerId) : null;
                string prevText = prevAsset != null
                    ? $"{snap.SwitchCount} ({GetLoc(prevAsset.NameKey)})"
                    : snap.SwitchCount.ToString();
                SetRow(_rowSwitchHistory, GetLoc("ne2.career.row_switch_history"), prevText, _defaultValueColor);
                _rowSwitchHistory.gameObject.SetActive(true);
                rows++;
            }
            else
            {
                _rowSwitchHistory.gameObject.SetActive(false);
            }

            string bonusText = FormatBonusStats(snap);
            SetRow(_rowGrowthBonuses, GetLoc("ne2.career.row_bonuses"),
                string.IsNullOrEmpty(bonusText) ? GetLoc("ne2.ui.none") : bonusText,
                string.IsNullOrEmpty(bonusText) ? MutedValueColor : _defaultValueColor);
            rows++;

            VisibleRowCount = rows;
        }

        private static string FormatBonusStats(UnitCareerSnapshot snap)
        {
            var parts = new List<string>(4);
            if (snap.BonusHealth > 0) parts.Add($"HP+{snap.BonusHealth}");
            if (snap.BonusDamage > 0) parts.Add($"ATK+{snap.BonusDamage}");
            if (snap.BonusArmor > 0) parts.Add($"DEF+{snap.BonusArmor}");
            if (snap.BonusStamina > 0) parts.Add($"STA+{snap.BonusStamina}");
            return parts.Count > 0 ? string.Join(" ", parts) : string.Empty;
        }

        private static void SetTabIcon(WindowMetaTab tab, string spritePath)
        {
            var iconImg = tab.GetComponentsInChildren<Image>(true).FirstOrDefault(img => img.transform != tab.transform);
            if (iconImg == null) return;
            var sprite = SpriteTextureLoader.getSprite(spritePath) ?? SpriteTextureLoader.getSprite("ui/Icons/iconHumans");
            if (sprite != null) iconImg.sprite = sprite;
        }

        private static void SetRow(KeyValueField row, string label, string value, Color valueColor)
        {
            row.name_text.font = LocalizedTextManager.current_font;
            row.value.font = LocalizedTextManager.current_font;
            row.name_text.text = label;
            row.value.text = value;
            row.value.color = valueColor;
        }

        private static void PlaceAfterMainInfo(WindowMetaTabButtonsContainer tabs, WindowMetaTab tab)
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

        private static bool IsUsableTab(WindowMetaTab tab)
        {
            if (tab == null || !tab.gameObject.activeSelf) return false;
            var cg = tab.GetComponent<CanvasGroup>();
            return cg == null || cg.alpha > 0.5f;
        }

        private static float ResolveContentWidth(UnitWindow window)
        {
            var vp = window.scroll_window.transform_viewport as RectTransform;
            if (vp != null && vp.rect.width > 120f)
                return Mathf.Max(160f, vp.rect.width - 14f);
            var bg = window.scroll_window.transform.Find("Background") as RectTransform;
            if (bg != null && bg.rect.width > 140f)
                return Mathf.Max(160f, bg.rect.width - 36f);
            return 190f;
        }

        private static string GetLoc(string key) => LM.Has(key) ? LM.Get(key) : key;
    }
}
