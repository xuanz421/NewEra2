using System;
using System.Collections.Generic;
using NewEra2.Careers;
using NewEra2.History;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native WorldBox-styled Individual Career tab injected into UnitWindow for sapient non-boat units.
    /// Features a compact tier-framed Career Badge Card with diamond rank pips (◆ ◆ ◇ ◇) and bonus stats,
    /// followed by 3-4 clean icon-equipped metric rows.
    /// </summary>
    public sealed class UnitCareerTab : MonoBehaviour
    {
        internal const string TabName = "NewEra2UnitCareerTab";
        private const string ContentName = "NewEra2UnitCareerContent";

        private ScrollWindow _window;
        private WindowMetaTab _tab;
        private LayoutElement _size;
        private Image _careerPlate;
        private Outline _careerOutline;
        private Image _careerIcon;
        private Text _careerTitle;
        private Text _careerPips;
        private Text _careerBonuses;
        private Ne2ResearchBar _proficiencyBar;
        private KeyValueField _rowTenure;
        private KeyValueField _rowDecadeSwitch;
        private KeyValueField _rowSwitchHistory;
        private Text _historyLabel;
        private KeyValueField _rowLifespanRate;
        private Color _defaultValueColor;

        internal int VisibleRowCount { get; private set; }

        internal static void Ensure(UnitWindow owner)
        {
            if (owner?.scroll_window == null) return;
            try
            {
                var actor = owner.actor;
                bool eligible = actor != null && !actor.isRekt() && actor.asset != null && !actor.asset.is_boat && actor.isSapient();
                var tabs = owner.scroll_window.tabs;

                if (!eligible)
                {
                    var existing = tabs._tabs.Find(item => item != null && item.name == TabName);
                    if (existing != null)
                    {
                        existing.toggleActive(false);
                        tabs.refillTabsWithContent();
                    }
                    return;
                }

                Ne2WindowFactory.EnsureSidebarTab(
                    owner.scroll_window,
                    TabName,
                    ContentName,
                    "ui/Icons/citizen_jobs/iconCitizenJobFarmer",
                    "ne2.career.tab_name",
                    "ne2.career.tab_desc",
                    (rootGo, createdTab) =>
                    {
                        var view = rootGo.AddComponent<UnitCareerTab>();
                        view._window = owner.scroll_window;
                        view._tab = createdTab;
                        view._size = rootGo.GetComponent<LayoutElement>();
                        view.Build(owner);
                    },
                    null,
                    out var tab,
                    out var contentTf);

                if (tab == null || contentTf == null) return;
                tab.toggleActive(true);
                tabs.refillTabsWithContent();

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
            float width = Ne2WindowFactory.ResolveContentWidth(owner.scroll_window);
            var rootRect = (RectTransform)transform;
            rootRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            _size.minWidth = width;
            _size.preferredWidth = width;
            _size.flexibleWidth = 0f;

            var rowSample = Ne2WindowFactory.GetStatRowPrefab();
            int fontSize = rowSample != null ? rowSample.name_text.fontSize : 7;
            _defaultValueColor = rowSample != null ? rowSample.value.color : Ne2WindowFactory.GoldAccentColor;
            var sliced = SpriteTextureLoader.getSprite("ui/special/windowInnerSliced");

            // Top Career Badge Card
            var card = new GameObject("CareerBadgeCard", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            card.transform.SetParent(transform, false);
            var cardBg = card.GetComponent<Image>();
            cardBg.sprite = sliced;
            cardBg.type = Image.Type.Sliced;
            cardBg.color = new Color(1f, 1f, 1f, 0.50f);
            cardBg.raycastTarget = false;

            var cardV = card.GetComponent<VerticalLayoutGroup>();
            cardV.padding = new RectOffset(6, 6, 5, 5);
            cardV.spacing = 4f;
            cardV.childControlWidth = true;
            cardV.childForceExpandWidth = true;
            cardV.childControlHeight = true;
            cardV.childForceExpandHeight = false;

            var top = Ne2WindowFactory.CreateRect("TopRow", card.transform);
            var topH = top.gameObject.AddComponent<HorizontalLayoutGroup>();
            topH.spacing = 6f;
            topH.childAlignment = TextAnchor.MiddleLeft;
            topH.childControlWidth = true;
            topH.childForceExpandWidth = false;
            topH.childControlHeight = true;
            topH.childForceExpandHeight = false;
            var topLe = top.gameObject.AddComponent<LayoutElement>();
            topLe.minHeight = 26f;
            topLe.preferredHeight = 26f;

            // Left 24x24 tier-framed career icon
            var plateGo = new GameObject("CareerPlate", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            plateGo.transform.SetParent(top, false);
            _careerPlate = plateGo.GetComponent<Image>();
            _careerPlate.sprite = sliced;
            _careerPlate.type = Image.Type.Sliced;
            _careerPlate.raycastTarget = false;
            var pLe = plateGo.GetComponent<LayoutElement>();
            pLe.minWidth = 24f;
            pLe.preferredWidth = 24f;
            pLe.minHeight = 24f;
            pLe.preferredHeight = 24f;

            _careerOutline = plateGo.AddComponent<Outline>();
            _careerOutline.effectDistance = new Vector2(0.75f, -0.75f);

            _careerIcon = Ne2WindowFactory.CreateImage("Icon", plateGo.transform);
            _careerIcon.preserveAspect = true;
            Ne2WindowFactory.Stretch(_careerIcon.rectTransform, new Vector2(3f, 3f), new Vector2(-3f, -3f));

            // Center title + rank pips
            var mid = Ne2WindowFactory.CreateRect("CenterCol", top);
            var midV = mid.gameObject.AddComponent<VerticalLayoutGroup>();
            midV.spacing = 1f;
            midV.childAlignment = TextAnchor.MiddleLeft;
            midV.childControlWidth = true;
            midV.childForceExpandWidth = true;
            midV.childControlHeight = true;
            midV.childForceExpandHeight = false;
            var midLe = mid.gameObject.AddComponent<LayoutElement>();
            midLe.flexibleWidth = 1f;
            midLe.minHeight = 24f;

            _careerTitle = Ne2WindowFactory.CreateText("Title", mid, fontSize, new Color(1f, 0.95f, 0.78f, 1f), TextAnchor.MiddleLeft);
            _careerTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
            var ctLe = _careerTitle.gameObject.AddComponent<LayoutElement>();
            ctLe.minHeight = 12f;

            _careerPips = Ne2WindowFactory.CreateText("Pips", mid, Mathf.Max(5, fontSize - 1), Ne2WindowFactory.GoldAccentColor, TextAnchor.MiddleLeft);
            _careerPips.horizontalOverflow = HorizontalWrapMode.Overflow;
            var cpLe = _careerPips.gameObject.AddComponent<LayoutElement>();
            cpLe.minHeight = 11f;

            // Right compact bonus stats
            _careerBonuses = Ne2WindowFactory.CreateText("Bonuses", top, Mathf.Max(5, fontSize - 1), new Color(0.62f, 0.92f, 0.56f, 1f), TextAnchor.MiddleRight);
            _careerBonuses.horizontalOverflow = HorizontalWrapMode.Overflow;
            var cbLe = _careerBonuses.gameObject.AddComponent<LayoutElement>();
            cbLe.minHeight = 22f;

            _proficiencyBar = Ne2WindowFactory.CreateResearchBar("ProficiencyBar", card.transform, 12f);

            // Clean icon-equipped metric rows
            _rowTenure = Ne2WindowFactory.CreateStatRow(transform, "RowTenure", "ui/Icons/iconAge");
            _rowDecadeSwitch = Ne2WindowFactory.CreateStatRow(transform, "RowDecadeSwitch", "ui/Icons/iconAbout");
            _rowSwitchHistory = Ne2WindowFactory.CreateStatRow(transform, "RowSwitchHistory", "ui/Icons/iconBooks");
            _rowLifespanRate = Ne2WindowFactory.CreateStatRow(transform, "RowLifespanRate", "ui/Icons/iconPopulation");
            _historyLabel = Ne2WindowFactory.CreateSortActionButton(transform, "OpenActorHistoryBtn",
                L("ne2.history.actor"), width - 12f,
                () => Ne2HistoryLedgerWindow.OpenScope(Ne2HistoryEntityType.Actor, SelectedUnit.unit?.getID() ?? -1L), fontSize).Text;
        }

        private void OnEnable()
        {
            if (_window != null) Refresh();
        }

        internal void Refresh()
        {
            var mod = ModClass.I;
            var actor = SelectedUnit.unit;
            if (mod?.CareerSystem == null || actor == null || actor.isRekt() || _rowTenure == null) return;

            _historyLabel.font = LocalizedTextManager.current_font;
            _historyLabel.text = L("ne2.history.actor");
            var snap = mod.CareerSystem.BuildSnapshot(actor);
            var asset = !string.IsNullOrEmpty(snap.CareerId) ? mod.CareerLibrary.Get(snap.CareerId) : null;

            if (_tab != null && asset != null && !string.IsNullOrEmpty(asset.IconPath))
                Ne2WindowFactory.SetTabIcon(_tab, asset.IconPath, "ui/Icons/iconHumans");

            int rows = 3;
            if (asset != null)
            {
                string rankName = L(CareerLibrary.GetRankLocaleKey(snap.Rank));
                Color rankColor = GetRankColor(snap.Rank);
                _careerIcon.sprite = Ne2WindowFactory.LoadIconSprite(asset.IconPath) ?? Ne2WindowFactory.LoadIconSprite("ui/Icons/iconHumans");
                _careerIcon.color = Color.white;
                _careerPlate.color = new Color(1f, 0.98f, 0.90f, 0.85f);
                _careerOutline.effectColor = rankColor;
                _careerOutline.enabled = true;

                _careerTitle.font = LocalizedTextManager.current_font;
                _careerTitle.text = $"{L(asset.NameKey)} · {rankName}";
                int reading = Books.ImprovementEdition.LearnedPercent(actor, asset.Id);
                if (reading > 0) _careerTitle.text += $" · {L("ne2.book.practice")} +{reading}%";
                _careerPips.font = LocalizedTextManager.current_font;
                _careerPips.text = BuildRankPips((int)snap.Rank + 1);
                _careerPips.color = rankColor;

                if (snap.Rank >= CareerRank.Elite)
                {
                    _proficiencyBar.Set(1f, $"{L("ne2.career.rank.elite")} · {snap.Proficiency:0.0}");
                    Ne2WindowFactory.BindStatRow(_rowTenure, L("ne2.career.row_tenure"),
                        $"{snap.ActualTenureYears} {L("ne2.career.years_unit")} ({L("ne2.career.eff_short")} {snap.EffectiveTenureYears:0.0})",
                        _defaultValueColor);
                }
                else
                {
                    float ratio = snap.NextRankProficiency > 0f ? snap.Proficiency / snap.NextRankProficiency : 0f;
                    _proficiencyBar.Set(ratio, $"{snap.Proficiency:0.0} / {snap.NextRankProficiency:0.#}");
                    Ne2WindowFactory.BindStatRow(_rowTenure, L("ne2.career.row_tenure"),
                        $"{snap.ActualTenureYears} {L("ne2.career.years_unit")} ({L("ne2.career.eff_short")} {snap.EffectiveTenureYears:0.0} / {snap.NextRankEffectiveYears:0.#})",
                        _defaultValueColor);
                }

                Ne2WindowFactory.BindStatRow(_rowDecadeSwitch, L("ne2.career.row_switch_timer"),
                    $"{snap.YearsUntilSwitchReview} {L("ne2.career.years_unit")}", _defaultValueColor);
            }
            else
            {
                string uninitKey = snap.IsAdult ? "ne2.career.unassigned_adult" : "ne2.career.unassigned_youth";
                _careerIcon.sprite = Ne2WindowFactory.LoadIconSprite("ui/Icons/iconHumans");
                _careerIcon.color = Ne2WindowFactory.MutedColor;
                _careerPlate.color = new Color(0.55f, 0.58f, 0.54f, 0.55f);
                _careerOutline.enabled = false;

                _careerTitle.font = LocalizedTextManager.current_font;
                _careerTitle.text = L(uninitKey);
                _careerPips.font = LocalizedTextManager.current_font;
                _careerPips.text = BuildRankPips(0);
                _careerPips.color = Ne2WindowFactory.MutedColor;

                _proficiencyBar.Set(0f, "0 / " + CareerSystem.RegularReqProficiency.ToString("0"));
                Ne2WindowFactory.BindStatRow(_rowTenure, L("ne2.career.row_tenure"), "0", Ne2WindowFactory.MutedColor);
                Ne2WindowFactory.BindStatRow(_rowDecadeSwitch, L("ne2.career.row_switch_timer"), L("ne2.ui.none"), Ne2WindowFactory.MutedColor);
            }

            string bonusText = FormatBonusStats(snap);
            _careerBonuses.font = LocalizedTextManager.current_font;
            _careerBonuses.text = string.IsNullOrEmpty(bonusText) ? string.Empty : bonusText;

            Ne2WindowFactory.BindStatRow(_rowLifespanRate, L("ne2.career.row_lifespan_rate"),
                $"{snap.SpeciesBaseLifespan:0} · x{snap.SlowdownFactor:0.00}", _defaultValueColor);

            if (snap.SwitchCount > 0)
            {
                var prevAsset = !string.IsNullOrEmpty(snap.PreviousCareerId) ? mod.CareerLibrary.Get(snap.PreviousCareerId) : null;
                string prevText = prevAsset != null
                    ? $"{snap.SwitchCount} ({L(prevAsset.NameKey)})"
                    : snap.SwitchCount.ToString();
                Ne2WindowFactory.BindStatRow(_rowSwitchHistory, L("ne2.career.row_switch_history"), prevText, _defaultValueColor);
                _rowSwitchHistory.gameObject.SetActive(true);
                rows++;
            }
            else
            {
                _rowSwitchHistory.gameObject.SetActive(false);
            }

            VisibleRowCount = rows;
        }

        private static string BuildRankPips(int filled)
        {
            var chars = new char[7];
            for (int i = 0; i < 4; i++)
            {
                chars[i * 2] = i < filled ? '\u25C6' : '\u25C7';
                if (i < 3) chars[i * 2 + 1] = ' ';
            }
            return new string(chars);
        }

        private static Color GetRankColor(CareerRank rank)
        {
            switch (rank)
            {
                case CareerRank.Regular: return Toolbox.makeColor("#D49B54");
                case CareerRank.Senior: return Toolbox.makeColor("#C2CEDE");
                case CareerRank.Elite: return Toolbox.makeColor("#F5CE57");
                default: return Toolbox.makeColor("#B9C9A8");
            }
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

        private static string L(string key) => Ne2WindowFactory.Localize(key);
    }
}
