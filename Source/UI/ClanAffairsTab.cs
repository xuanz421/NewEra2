using System;
using System.Collections.Generic;
using NeoModLoader.General.UI.Prefabs;
using NewEra2.Clans;
using NewEra2.History;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native-styled Clan Affairs overview tab injected into ClanWindow.
    /// Shows icon-equipped summary rows, visual level pips for each registered ClanAffairAsset,
    /// and a quick button to open the 1-screen ClanAffairsWindow.
    /// </summary>
    public sealed class ClanAffairsTab : MonoBehaviour
    {
        internal const string TabName = "NewEra2ClanAffairsTab";
        private const string ContentName = "NewEra2ClanAffairsContent";

        private ScrollWindow _window;
        private LayoutElement _size;
        private KeyValueField _rowSeat;
        private KeyValueField _rowTreasury;
        private KeyValueField _rowInfluenceScale;
        private KeyValueField _rowFocus;
        private SimpleButton _openAffairsButton;
        private SimpleButton _openHistoryButton;
        private RectTransform _affairRowsHost;
        private readonly List<KeyValueField> _affairRows = new List<KeyValueField>();
        private Color _defaultValueColor;

        internal static void Ensure(ClanWindow owner)
        {
            if (owner?.scroll_window == null) return;
            try
            {
                Ne2WindowFactory.EnsureSidebarTab(
                    owner.scroll_window,
                    TabName,
                    ContentName,
                    "ui/Icons/iconClan",
                    "ne2.clan.tab_name",
                    "ne2.clan.tab_desc",
                    (rootGo, _) =>
                    {
                        var view = rootGo.AddComponent<ClanAffairsTab>();
                        view._window = owner.scroll_window;
                        view._size = rootGo.GetComponent<LayoutElement>();
                        view.Build(owner);
                    },
                    null,
                    out _,
                    out var contentTf);

                if (contentTf != null && contentTf.gameObject.activeInHierarchy)
                    contentTf.GetComponent<ClanAffairsTab>()?.Refresh();
            }
            catch (Exception e)
            {
                ModClass.LogWarning("ClanAffairsTab injection failed: " + e);
            }
        }

        private void Build(ClanWindow owner)
        {
            float width = Ne2WindowFactory.ResolveContentWidth(owner.scroll_window);
            var rootRect = (RectTransform)transform;
            rootRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            _size.minWidth = width;
            _size.preferredWidth = width;
            _size.flexibleWidth = 0f;

            _rowSeat = Ne2WindowFactory.CreateStatRow(transform, "RowSeat", "ui/Icons/iconCity");
            _defaultValueColor = _rowSeat.value.color;
            _rowTreasury = Ne2WindowFactory.CreateStatRow(transform, "RowTreasury", "ui/Icons/iconResGold");
            _rowInfluenceScale = Ne2WindowFactory.CreateStatRow(transform, "RowInfluenceScale", "ui/Icons/iconClan");
            _rowFocus = Ne2WindowFactory.CreateStatRow(transform, "RowFocus", "ui/Icons/iconBooks");

            _affairRowsHost = Ne2WindowFactory.CreateRect("AffairRowsHost", transform);
            var hostLayout = _affairRowsHost.gameObject.AddComponent<VerticalLayoutGroup>();
            hostLayout.childControlWidth = true;
            hostLayout.childForceExpandWidth = true;
            hostLayout.childControlHeight = true;
            hostLayout.childForceExpandHeight = false;
            hostLayout.spacing = 2f;

            _openAffairsButton = Ne2WindowFactory.CreateSortActionButton(
                transform,
                "OpenClanAffairsBtn",
                Ne2WindowFactory.Localize("ne2.clan.open_affairs"),
                width - 12f,
                () => ClanAffairsWindow.Open(SelectedMetas.selected_clan),
                _rowSeat.name_text.fontSize);
            _openHistoryButton = Ne2WindowFactory.CreateSortActionButton(
                transform, "OpenClanHistoryBtn", Ne2WindowFactory.Localize("ne2.clan.history"), width - 12f,
                () => Ne2HistoryLedgerWindow.OpenScope(Ne2HistoryEntityType.Clan, SelectedMetas.selected_clan?.getID() ?? -1L), _rowSeat.name_text.fontSize);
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
                ? Ne2WindowFactory.Localize("ne2.ui.none")
                : (snap.SeatDistressed ? $"{snap.SeatCityName} ({Ne2WindowFactory.Localize("ne2.clan.distressed")})" : snap.SeatCityName);
            Ne2WindowFactory.BindStatRow(
                _rowSeat,
                Ne2WindowFactory.Localize("ne2.clan.row_seat"),
                seatText,
                string.IsNullOrEmpty(snap.SeatCityName)
                    ? Ne2WindowFactory.MutedColor
                    : (snap.SeatDistressed ? Ne2WindowFactory.AlertColor : _defaultValueColor));

            float net = snap.LastIncome - snap.LastUpkeep;
            string treasuryText = $"{snap.Treasury:0.#} ({net:+0.#;-0.#;0})";
            Ne2WindowFactory.BindStatRow(
                _rowTreasury,
                Ne2WindowFactory.Localize("ne2.clan.row_treasury"),
                treasuryText,
                net < -0.01f ? Ne2WindowFactory.AlertColor : _defaultValueColor);

            string scalePart = snap.MaxMembers > 0 ? $"{snap.MemberCount}/{snap.MaxMembers}" : snap.MemberCount.ToString();
            Ne2WindowFactory.BindStatRow(
                _rowInfluenceScale,
                Ne2WindowFactory.Localize("ne2.clan.row_influence"),
                $"{snap.Influence:0.0} · {scalePart}",
                _defaultValueColor);

            if (snap.SchoolEffectiveLevel > 0)
            {
                var focus = mod.ClanAffairLibrary.FocusLibrary.GetOrDefault(snap.ActiveFocusId);
                string focusText = focus != null ? Ne2WindowFactory.Localize(focus.NameKey) : Ne2WindowFactory.Localize("ne2.ui.none");
                Ne2WindowFactory.BindStatRow(_rowFocus, Ne2WindowFactory.Localize("ne2.clan.row_focus"), focusText, _defaultValueColor);
            }
            else
            {
                Ne2WindowFactory.BindStatRow(_rowFocus, Ne2WindowFactory.Localize("ne2.clan.row_focus"), Ne2WindowFactory.Localize("ne2.clan.school_inactive"), Ne2WindowFactory.MutedColor);
            }

            if (_openAffairsButton != null)
            {
                _openAffairsButton.Text.font = LocalizedTextManager.current_font;
                _openAffairsButton.Text.text = Ne2WindowFactory.Localize("ne2.clan.open_affairs");
            }

            if (_openHistoryButton != null)
            {
                _openHistoryButton.Text.font = LocalizedTextManager.current_font;
                _openHistoryButton.Text.text = Ne2WindowFactory.Localize("ne2.clan.history");
            }

            while (_affairRows.Count < snap.Affairs.Count)
                _affairRows.Add(Ne2WindowFactory.CreateStatRow(_affairRowsHost, "ClanAffairRow_" + _affairRows.Count));

            for (int i = 0; i < _affairRows.Count; i++)
            {
                var row = _affairRows[i];
                if (i < snap.Affairs.Count)
                {
                    var item = snap.Affairs[i];
                    string pips = BuildLevelPips(item.Level, item.MaxLevel);
                    string status;
                    Color color = _defaultValueColor;
                    if (item.ManualPaused)
                    {
                        status = $"Lv.{item.Level}/{item.MaxLevel} ({Ne2WindowFactory.Localize("ne2.clan.state_paused")})";
                        color = Ne2WindowFactory.MutedColor;
                    }
                    else if (item.AiPaused)
                    {
                        status = $"Lv.{item.Level}/{item.MaxLevel} ({Ne2WindowFactory.Localize("ne2.clan.state_ai_paused")})";
                        color = Ne2WindowFactory.MutedColor;
                    }
                    else if (item.SuspendedByDeficit)
                    {
                        status = $"Lv.{item.Level}/{item.MaxLevel} ({Ne2WindowFactory.Localize("ne2.clan.state_suspended")})";
                        color = Ne2WindowFactory.AlertColor;
                    }
                    else if (item.Level <= 0)
                    {
                        status = Ne2WindowFactory.Localize("ne2.clan.state_unbuilt");
                        color = Ne2WindowFactory.MutedColor;
                    }
                    else
                    {
                        status = $"{pips} Lv.{item.Level}";
                    }
                    Ne2WindowFactory.BindStatRow(row, Ne2WindowFactory.Localize(item.Asset.NameKey), status, color, item.Asset.IconPath);
                    row.gameObject.SetActive(true);
                }
                else
                {
                    row.gameObject.SetActive(false);
                }
            }
        }

        private static string BuildLevelPips(int level, int maxLevel)
        {
            int cap = Math.Min(Math.Max(maxLevel, 1), 6);
            int filled = Math.Min(Math.Max(level, 0), cap);
            var chars = new char[cap];
            for (int i = 0; i < cap; i++)
                chars[i] = i < filled ? '\u25A0' : '\u25A1';
            return new string(chars);
        }
    }
}
