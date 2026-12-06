using System;
using System.Collections.Generic;
using System.Linq;
using NeoModLoader.General;
using NeoModLoader.General.UI.Prefabs;
using NewEra2.Clans;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native-styled Clan Affairs overview tab injected into ClanWindow.
    /// Dynamically renders summary metrics and all registered ClanAffairAssets without fixed-count assumptions.
    /// </summary>
    public sealed class ClanAffairsTab : MonoBehaviour
    {
        internal const string TabName = "NewEra2ClanAffairsTab";
        private const string ContentName = "NewEra2ClanAffairsContent";
        private const string MainInfoTabName = "Info";

        private ScrollWindow _window;
        private LayoutElement _size;
        private KeyValueField _rowSeat;
        private KeyValueField _rowScale;
        private KeyValueField _rowTreasury;
        private KeyValueField _rowInfluence;
        private KeyValueField _rowFocus;
        private SimpleButton _openAffairsButton;
        private RectTransform _affairRowsHost;
        private readonly List<KeyValueField> _affairRows = new List<KeyValueField>();
        private Color _defaultValueColor;
        private static readonly Color MutedValueColor = new Color(0.70f, 0.72f, 0.65f, 1f);
        private static readonly Color AlertValueColor = new Color(0.95f, 0.48f, 0.42f, 1f);

        internal static void Ensure(ClanWindow owner)
        {
            if (owner == null || owner.scroll_window == null) return;
            try
            {
                var tabs = owner.scroll_window.tabs;
                var tab = tabs._tabs.Find(item => item != null && item.name == TabName);
                Transform contentTf = owner.scroll_window.transform_content.Find(ContentName);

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

                    var iconImg = tab.GetComponentsInChildren<Image>(true).FirstOrDefault(img => img.transform != tab.transform);
                    if (iconImg != null)
                    {
                        var sprite = SpriteTextureLoader.getSprite("ui/Icons/iconClan");
                        if (sprite != null) iconImg.sprite = sprite;
                    }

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

                    var view = rootGo.AddComponent<ClanAffairsTab>();
                    view._window = owner.scroll_window;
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

                var tip = tab.GetComponent<TipButton>() ?? tab.gameObject.AddComponent<TipButton>();
                tab._tip_button = tip;
                tip.type = "tip";
                tip.textOnClick = "ne2.clan.tab_name";
                tip.textOnClickDescription = "ne2.clan.tab_desc";
                tip.hoverAction = null;
                tip.setHoverAction(new TooltipAction(tip.showTooltipDefault), true);

                contentTf.GetComponent<ClanAffairsTab>()?.Refresh();
            }
            catch (Exception e)
            {
                ModClass.LogWarning("ClanAffairsTab injection failed: " + e);
            }
        }

        private void Build(ClanWindow owner)
        {
            float width = ResolveContentWidth(owner);
            var rootRect = (RectTransform)transform;
            rootRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            _size.minWidth = width;
            _size.preferredWidth = width;
            _size.flexibleWidth = 0f;

            _rowSeat = Ne2WindowFactory.CreateStatRow(transform, "RowSeat");
            _defaultValueColor = _rowSeat.value.color;
            _rowScale = Ne2WindowFactory.CreateStatRow(transform, "RowScale");
            _rowTreasury = Ne2WindowFactory.CreateStatRow(transform, "RowTreasury");
            _rowInfluence = Ne2WindowFactory.CreateStatRow(transform, "RowInfluence");
            _rowFocus = Ne2WindowFactory.CreateStatRow(transform, "RowFocus");

            _openAffairsButton = Instantiate(SimpleButton.Prefab, transform);
            _openAffairsButton.name = "OpenClanAffairsBtn";
            _openAffairsButton.Setup(
                () => ClanAffairsWindow.Open(SelectedMetas.selected_clan),
                null,
                GetLoc("ne2.clan.open_affairs"),
                new Vector2(width - 12f, 20f));
            _openAffairsButton.Background.sprite = SpriteTextureLoader.getSprite("ui/tab_button_sort");
            _openAffairsButton.Text.font = LocalizedTextManager.current_font;
            _openAffairsButton.Text.resizeTextMaxSize = _rowSeat.name_text.fontSize;
            var btnLe = _openAffairsButton.gameObject.AddComponent<LayoutElement>();
            btnLe.preferredWidth = width - 12f;
            btnLe.preferredHeight = 20f;

            _affairRowsHost = Ne2WindowFactory.CreateRect("AffairRowsHost", transform);
            var hostLayout = _affairRowsHost.gameObject.AddComponent<VerticalLayoutGroup>();
            hostLayout.childControlWidth = true;
            hostLayout.childForceExpandWidth = true;
            hostLayout.childControlHeight = true;
            hostLayout.childForceExpandHeight = false;
            hostLayout.spacing = 2f;
        }

        private void OnEnable()
        {
            if (_window != null) Refresh();
        }

        internal void Refresh()
        {
            var mod = ModClass.I;
            var clan = SelectedMetas.selected_clan;
            if (mod?.ClanAffairsSystem == null || clan == null || clan.isRekt() || _rowSeat == null) return;

            var snap = mod.ClanAffairsSystem.BuildSnapshot(clan);

            string seatText = string.IsNullOrEmpty(snap.SeatCityName)
                ? GetLoc("ne2.ui.none")
                : (snap.SeatDistressed ? $"{snap.SeatCityName} ({GetLoc("ne2.clan.distressed")})" : snap.SeatCityName);
            SetRow(_rowSeat, GetLoc("ne2.clan.row_seat"), seatText,
                string.IsNullOrEmpty(snap.SeatCityName) ? MutedValueColor : (snap.SeatDistressed ? AlertValueColor : _defaultValueColor));

            string scaleText = snap.MaxMembers > 0
                ? (snap.ExtraCapacity > 0
                    ? $"{snap.MemberCount} / {snap.MaxMembers} (+{snap.ExtraCapacity})"
                    : $"{snap.MemberCount} / {snap.MaxMembers}")
                : snap.MemberCount.ToString();
            SetRow(_rowScale, GetLoc("ne2.clan.row_scale"), scaleText, _defaultValueColor);

            float net = snap.LastIncome - snap.LastUpkeep;
            string treasuryText = $"{snap.Treasury:0.#} ({net:+0.#;-0.#;0})";
            SetRow(_rowTreasury, GetLoc("ne2.clan.row_treasury"), treasuryText, net < -0.01f ? AlertValueColor : _defaultValueColor);

            SetRow(_rowInfluence, GetLoc("ne2.clan.row_influence"), snap.Influence.ToString("0.0"), _defaultValueColor);

            if (snap.SchoolEffectiveLevel > 0)
            {
                var focus = mod.ClanAffairLibrary.FocusLibrary.GetOrDefault(snap.ActiveFocusId);
                string focusText = focus != null ? GetLoc(focus.NameKey) : GetLoc("ne2.ui.none");
                SetRow(_rowFocus, GetLoc("ne2.clan.row_focus"), focusText, _defaultValueColor);
            }
            else
            {
                SetRow(_rowFocus, GetLoc("ne2.clan.row_focus"), GetLoc("ne2.clan.school_inactive"), MutedValueColor);
            }

            if (_openAffairsButton != null)
            {
                _openAffairsButton.Text.font = LocalizedTextManager.current_font;
                _openAffairsButton.Text.text = GetLoc("ne2.clan.open_affairs");
            }

            EnsureAffairRowCount(snap.Affairs.Count);
            for (int i = 0; i < _affairRows.Count; i++)
            {
                var row = _affairRows[i];
                if (i < snap.Affairs.Count)
                {
                    var item = snap.Affairs[i];
                    string status;
                    Color color = _defaultValueColor;
                    if (item.ManualPaused)
                    {
                        status = $"Lv.{item.Level}/{item.MaxLevel} ({GetLoc("ne2.clan.state_paused")})";
                        color = MutedValueColor;
                    }
                    else if (item.AiPaused)
                    {
                        status = $"Lv.{item.Level}/{item.MaxLevel} ({GetLoc("ne2.clan.state_ai_paused")})";
                        color = MutedValueColor;
                    }
                    else if (item.SuspendedByDeficit)
                    {
                        status = $"Lv.{item.Level}/{item.MaxLevel} ({GetLoc("ne2.clan.state_suspended")})";
                        color = AlertValueColor;
                    }
                    else if (item.Level <= 0)
                    {
                        status = GetLoc("ne2.clan.state_unbuilt");
                        color = MutedValueColor;
                    }
                    else
                    {
                        status = $"Lv.{item.Level} / {item.MaxLevel}";
                    }
                    SetRow(row, GetLoc(item.Asset.NameKey), status, color);
                    row.gameObject.SetActive(true);
                }
                else
                {
                    row.gameObject.SetActive(false);
                }
            }
        }

        private void EnsureAffairRowCount(int needed)
        {
            while (_affairRows.Count < needed)
            {
                var row = Ne2WindowFactory.CreateStatRow(_affairRowsHost, "ClanAffairRow_" + _affairRows.Count);
                _affairRows.Add(row);
            }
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

        private static float ResolveContentWidth(ClanWindow window)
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
