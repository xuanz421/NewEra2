using System;
using System.Collections.Generic;
using NeoModLoader.General;
using NewEra2.Clans;
using NewEra2.Const;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native WorldBox-styled simulation management window for Plan 2.2 Clan Affairs.
    /// Dynamically renders all registered ClanTutoringFocusAssets and ClanAffairAssets inside a native scrollable frame.
    /// </summary>
    public sealed class ClanAffairsWindow : MonoBehaviour
    {
        private const float DesignWidth = 440f;
        private const float DesignHeight = 336f;

        internal static ClanAffairsWindow Instance { get; private set; }

        private sealed class FocusChipVisual
        {
            public string FocusId;
            public Button Button;
            public Image Background;
            public Text Label;
        }

        private sealed class AffairBlockVisual
        {
            public string AffairId;
            public GameObject Root;
            public KeyValueField HeaderRow;
            public KeyValueField EffectRow;
            public Ne2ResearchBar ProgressBar;
            public Button PriorityButton;
            public Image PriorityBg;
            public Text PriorityLabel;
            public Button PauseButton;
            public Image PauseBg;
            public Text PauseLabel;
        }

        private ScrollWindow _window;
        private RectTransform _rect;
        private float _frameMargin;
        private int _nativeFontSize = 7;
        private Color _defaultValueColor;
        private Sprite _chipSprite;

        private static readonly Color MutedColor = new Color(0.70f, 0.72f, 0.65f, 1f);
        private static readonly Color AlertColor = new Color(0.95f, 0.48f, 0.42f, 1f);
        private static readonly Color ActiveChipTint = Color.white;
        private static readonly Color InactiveChipTint = new Color(0.72f, 0.74f, 0.70f, 0.85f);
        private static readonly Color ActiveChipText = new Color(1f, 0.90f, 0.56f, 1f);
        private static readonly Color InactiveChipText = new Color(0.84f, 0.86f, 0.82f, 1f);
        private static readonly Color DividerColor = new Color(0.16f, 0.18f, 0.16f, 0.65f);

        private Clan _targetClan;
        private KeyValueField _rowChief;
        private KeyValueField _rowSeat;
        private KeyValueField _rowTreasury;
        private KeyValueField _rowInfluence;
        private KeyValueField _rowScale;
        private Text _focusHeaderLabel;
        private RectTransform _focusGridHost;
        private Text _affairsHeaderLabel;
        private RectTransform _affairsListHost;

        private readonly List<FocusChipVisual> _focusChips = new List<FocusChipVisual>();
        private readonly List<AffairBlockVisual> _affairBlocks = new List<AffairBlockVisual>();

        internal int RenderedAffairCount { get; private set; }
        internal int RenderedFocusCount { get; private set; }

        internal static void Open(Clan clan)
        {
            if (clan == null || clan.isRekt()) return;
            if (Instance == null) Create();
            Instance._targetClan = clan;
            ScrollWindow.showWindow(Ne2Const.ClanAffairsWindowId);
            Instance.Refresh();
        }

        private static void Create()
        {
            float frameMargin = Mathf.Max(16f, Ne2WindowFactory.GetBackOverhang() + 8f);
            var window = Ne2WindowFactory.CreateWideWindow(
                Ne2Const.ClanAffairsWindowId,
                "clan",
                "iconClan",
                DesignWidth,
                DesignHeight);

            var panel = window.gameObject.AddComponent<ClanAffairsWindow>();
            panel._window = window;
            panel._rect = (RectTransform)window.transform;
            panel._frameMargin = frameMargin;
            panel._chipSprite = SpriteTextureLoader.getSprite("ui/tab_button_sort");
            Instance = panel;
            panel.BuildLayout();

            window.scrollRect.horizontal = false;
            if (window.scrollRect.horizontalScrollbar != null)
            {
                window.scrollRect.horizontalScrollbar.gameObject.SetActive(false);
                window.scrollRect.horizontalScrollbar = null;
            }
            Ne2WindowFactory.Stretch(window.transform_scrollRect, new Vector2(8f, 8f), new Vector2(-24f, -30f));

            ScrollWindow._all_windows[Ne2Const.ClanAffairsWindowId] = window;
            window.create();
        }

        private void BuildLayout()
        {
            var content = _window.transform_content;
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = Vector2.zero;

            var vLayout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(8, 8, 6, 8);
            vLayout.spacing = 4f;
            vLayout.childAlignment = TextAnchor.UpperCenter;
            vLayout.childControlWidth = true;
            vLayout.childForceExpandWidth = true;
            vLayout.childControlHeight = true;
            vLayout.childForceExpandHeight = false;

            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _rowChief = Ne2WindowFactory.CreateStatRow(content, "RowChief");
            _nativeFontSize = _rowChief.name_text.fontSize;
            _defaultValueColor = _rowChief.value.color;
            _rowSeat = Ne2WindowFactory.CreateStatRow(content, "RowSeat");
            _rowTreasury = Ne2WindowFactory.CreateStatRow(content, "RowTreasury");
            _rowInfluence = Ne2WindowFactory.CreateStatRow(content, "RowInfluence");
            _rowScale = Ne2WindowFactory.CreateStatRow(content, "RowScale");

            CreateDivider(content, "FocusDivider");

            _focusHeaderLabel = Ne2WindowFactory.CreateText("FocusHeader", content, _nativeFontSize, ActiveChipText, TextAnchor.MiddleLeft);
            var fhLe = _focusHeaderLabel.gameObject.AddComponent<LayoutElement>();
            fhLe.minHeight = 14f;
            fhLe.preferredHeight = 14f;

            _focusGridHost = Ne2WindowFactory.CreateRect("FocusChipsGrid", content);
            var focusGrid = _focusGridHost.gameObject.AddComponent<GridLayoutGroup>();
            focusGrid.cellSize = new Vector2(74f, 18f);
            focusGrid.spacing = new Vector2(4f, 3f);
            focusGrid.constraint = GridLayoutGroup.Constraint.Flexible;
            focusGrid.childAlignment = TextAnchor.MiddleLeft;

            CreateDivider(content, "AffairsDivider");

            _affairsHeaderLabel = Ne2WindowFactory.CreateText("AffairsHeader", content, _nativeFontSize, ActiveChipText, TextAnchor.MiddleLeft);
            var ahLe = _affairsHeaderLabel.gameObject.AddComponent<LayoutElement>();
            ahLe.minHeight = 14f;
            ahLe.preferredHeight = 14f;

            _affairsListHost = Ne2WindowFactory.CreateRect("AffairsListHost", content);
            var listLayout = _affairsListHost.gameObject.AddComponent<VerticalLayoutGroup>();
            listLayout.spacing = 6f;
            listLayout.childAlignment = TextAnchor.UpperCenter;
            listLayout.childControlWidth = true;
            listLayout.childForceExpandWidth = true;
            listLayout.childControlHeight = true;
            listLayout.childForceExpandHeight = false;
        }

        private void OnEnable()
        {
            FitToScreen();
            Refresh();
        }

        private void FitToScreen()
        {
            if (_rect == null || CanvasMain.instance == null) return;
            var canvasRect = CanvasMain.instance.transformWindows as RectTransform;
            float maxW = canvasRect != null && canvasRect.rect.width > 100f ? canvasRect.rect.width - _frameMargin * 2f : DesignWidth;
            float maxH = canvasRect != null && canvasRect.rect.height > 100f ? canvasRect.rect.height - 28f : DesignHeight;
            _rect.sizeDelta = new Vector2(Mathf.Min(DesignWidth, maxW), Mathf.Min(DesignHeight, maxH));
        }

        private float GetContentWidth()
        {
            float vpWidth = _window?.transform_viewport != null ? _window.transform_viewport.rect.width : 0f;
            if (vpWidth > 120f) return vpWidth;
            return Mathf.Max(220f, _rect.sizeDelta.x - 36f);
        }

        internal void Refresh()
        {
            var mod = ModClass.I;
            if (mod?.ClanAffairsSystem == null || _window == null) return;
            if (_targetClan == null || _targetClan.isRekt())
                _targetClan = SelectedMetas.selected_clan;
            if (_targetClan == null || _targetClan.isRekt()) return;

            var snap = mod.ClanAffairsSystem.BuildSnapshot(_targetClan);

            _window.titleText.font = LocalizedTextManager.current_font;
            _window.titleText.text = $"{snap.ClanName} · {GetLoc("ne2.clan.window_title")}";

            string chiefText = string.IsNullOrEmpty(snap.ChiefName) ? GetLoc("ne2.ui.vacant") : snap.ChiefName;
            SetRow(_rowChief, GetLoc("ne2.clan.row_chief"), chiefText, string.IsNullOrEmpty(snap.ChiefName) ? MutedColor : _defaultValueColor);

            string seatText = string.IsNullOrEmpty(snap.SeatCityName)
                ? GetLoc("ne2.ui.none")
                : (snap.SeatDistressed ? $"{snap.SeatCityName} ({GetLoc("ne2.clan.distressed")})" : snap.SeatCityName);
            SetRow(_rowSeat, GetLoc("ne2.clan.row_seat"), seatText,
                string.IsNullOrEmpty(snap.SeatCityName) ? MutedColor : (snap.SeatDistressed ? AlertColor : _defaultValueColor));

            float net = snap.LastIncome - snap.LastUpkeep;
            string treasuryText = $"{snap.Treasury:0.#}  ({GetLoc("ne2.clan.income_short")} +{snap.LastIncome:0.#} / {GetLoc("ne2.clan.upkeep_short")} -{snap.LastUpkeep:0.#})";
            SetRow(_rowTreasury, GetLoc("ne2.clan.row_treasury"), treasuryText, net < -0.01f ? AlertColor : _defaultValueColor);

            SetRow(_rowInfluence, GetLoc("ne2.clan.row_influence"), snap.Influence.ToString("0.0"), _defaultValueColor);

            string scaleText = snap.MaxMembers > 0
                ? (snap.ExtraCapacity > 0
                    ? $"{snap.MemberCount} / {snap.MaxMembers} (+{snap.ExtraCapacity})"
                    : $"{snap.MemberCount} / {snap.MaxMembers}")
                : snap.MemberCount.ToString();
            SetRow(_rowScale, GetLoc("ne2.clan.row_scale"), scaleText, _defaultValueColor);

            _focusHeaderLabel.font = LocalizedTextManager.current_font;
            string focusModeTag = GetLoc(snap.ManualFocusLocked ? "ne2.ui.mode_locked" : "ne2.clan.mode_chief_auto");
            _focusHeaderLabel.text = snap.SchoolEffectiveLevel > 0
                ? $"{GetLoc("ne2.clan.focus_header")} (Lv.{snap.SchoolEffectiveLevel} · {focusModeTag})"
                : $"{GetLoc("ne2.clan.focus_header")} ({GetLoc("ne2.clan.school_inactive")})";

            SyncFocusChips(mod.ClanAffairLibrary.FocusLibrary.Focuses, snap);

            _affairsHeaderLabel.font = LocalizedTextManager.current_font;
            string affairModeTag = GetLoc(snap.ManualPriorityLocked ? "ne2.ui.mode_locked" : "ne2.clan.mode_chief_auto");
            _affairsHeaderLabel.text = $"{GetLoc("ne2.clan.affairs_header")} ({affairModeTag})";

            SyncAffairBlocks(snap);

            if (_window.transform_content != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_window.transform_content);
            }
        }

        private void SyncFocusChips(IReadOnlyList<ClanTutoringFocusAsset> focuses, ClanOverviewSnapshot snap)
        {
            while (_focusChips.Count < focuses.Count)
            {
                _focusChips.Add(CreateFocusChip(_focusChips.Count));
            }

            RenderedFocusCount = focuses.Count;
            for (int i = 0; i < _focusChips.Count; i++)
            {
                var chip = _focusChips[i];
                if (i >= focuses.Count)
                {
                    chip.Button.gameObject.SetActive(false);
                    continue;
                }

                var focus = focuses[i];
                chip.FocusId = focus.Id;
                chip.Button.gameObject.SetActive(true);
                chip.Label.font = LocalizedTextManager.current_font;
                chip.Label.text = GetLoc(!string.IsNullOrEmpty(focus.ShortKey) ? focus.ShortKey : focus.NameKey);

                bool unlocked = snap.SchoolEffectiveLevel >= focus.MinSchoolTier;
                bool active = unlocked && string.Equals(snap.ActiveFocusId, focus.Id, StringComparison.Ordinal);
                chip.Button.interactable = unlocked;
                chip.Background.color = active ? ActiveChipTint : InactiveChipTint;
                chip.Label.color = !unlocked ? MutedColor : (active ? ActiveChipText : InactiveChipText);
            }
        }

        private FocusChipVisual CreateFocusChip(int index)
        {
            var rect = Ne2WindowFactory.CreateRect("FocusChip_" + index, _focusGridHost);
            var bg = rect.gameObject.AddComponent<Image>();
            bg.sprite = _chipSprite;
            bg.type = Image.Type.Sliced;

            var btn = rect.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;

            var label = Ne2WindowFactory.CreateText("Label", rect, Mathf.Max(6, _nativeFontSize - 1), InactiveChipText, TextAnchor.MiddleCenter);
            Ne2WindowFactory.Stretch(label.rectTransform, new Vector2(2f, 1f), new Vector2(-2f, -1f));

            var visual = new FocusChipVisual { Button = btn, Background = bg, Label = label };
            btn.onClick.AddListener(() =>
            {
                if (_targetClan != null && ModClass.I?.ClanAffairsSystem != null)
                {
                    if (ModClass.I.ClanAffairsSystem.TrySetTutoringFocus(_targetClan, visual.FocusId))
                        Refresh();
                }
            });
            return visual;
        }

        private void SyncAffairBlocks(ClanOverviewSnapshot snap)
        {
            while (_affairBlocks.Count < snap.Affairs.Count)
            {
                _affairBlocks.Add(CreateAffairBlock(_affairBlocks.Count));
            }

            RenderedAffairCount = snap.Affairs.Count;
            for (int i = 0; i < _affairBlocks.Count; i++)
            {
                var block = _affairBlocks[i];
                if (i >= snap.Affairs.Count)
                {
                    block.Root.SetActive(false);
                    continue;
                }

                var item = snap.Affairs[i];
                block.AffairId = item.Asset.Id;
                block.Root.SetActive(true);

                string statusTag;
                Color statusColor = _defaultValueColor;
                if (item.ManualPaused)
                {
                    statusTag = $"Lv.{item.Level}/{item.MaxLevel} · {GetLoc("ne2.clan.state_paused")}";
                    statusColor = MutedColor;
                }
                else if (item.AiPaused)
                {
                    statusTag = $"Lv.{item.Level}/{item.MaxLevel} · {GetLoc("ne2.clan.state_ai_paused")}";
                    statusColor = MutedColor;
                }
                else if (item.SuspendedByDeficit)
                {
                    statusTag = $"Lv.{item.Level}/{item.MaxLevel} · {GetLoc("ne2.clan.state_suspended")}";
                    statusColor = AlertColor;
                }
                else if (item.Level <= 0)
                {
                    statusTag = $"Lv.0/{item.MaxLevel} · {GetLoc("ne2.clan.state_unbuilt")}";
                    statusColor = MutedColor;
                }
                else
                {
                    statusTag = $"Lv.{item.Level} / {item.MaxLevel}";
                }

                SetRow(block.HeaderRow, GetLoc(item.Asset.NameKey), statusTag, statusColor);

                SetRow(block.EffectRow, GetLoc("ne2.clan.affair_effect"), FormatAffairEffect(item),
                    item.EffectiveLevel > 0 ? _defaultValueColor : MutedColor);

                if (item.Level >= item.MaxLevel)
                {
                    block.ProgressBar.Set(1f, GetLoc("ne2.clan.max_tier"));
                }
                else
                {
                    float ratio = item.NextUpgradeCost > 0f ? item.UpgradeProgress / item.NextUpgradeCost : 0f;
                    block.ProgressBar.Set(ratio, $"{item.UpgradeProgress:0.#} / {item.NextUpgradeCost:0.#}");
                }

                block.PriorityLabel.font = LocalizedTextManager.current_font;
                string prioKey = item.PriorityLockedByPlayer
                    ? "ne2.clan.btn_priority_locked"
                    : (item.IsPriority ? "ne2.clan.btn_priority_auto" : "ne2.clan.btn_priority_off");
                block.PriorityLabel.text = GetLoc(prioKey);
                block.PriorityBg.color = item.IsPriority ? ActiveChipTint : InactiveChipTint;
                block.PriorityLabel.color = item.IsPriority ? ActiveChipText : InactiveChipText;

                bool anyPaused = item.ManualPaused || item.AiPaused;
                block.PauseLabel.font = LocalizedTextManager.current_font;
                block.PauseLabel.text = GetLoc(anyPaused ? "ne2.clan.btn_resume" : "ne2.clan.btn_pause");
                block.PauseBg.color = anyPaused ? ActiveChipTint : InactiveChipTint;
                block.PauseLabel.color = anyPaused ? ActiveChipText : InactiveChipText;
            }
        }

        private string FormatAffairEffect(ClanAffairSnapshotItem item)
        {
            var tier = item.EffectiveLevel > 0 ? item.Asset.GetTier(item.EffectiveLevel) : item.Asset.GetTier(1);
            if (tier == null) return GetLoc("ne2.ui.none");

            var parts = new List<string>(3);
            if (tier.TutoringEfficiency > 0f)
                parts.Add($"{GetLoc("ne2.clan.eff_tutor")} +{Mathf.RoundToInt(tier.TutoringEfficiency * 100f)}%");
            if (tier.ExtraMemberCapacity > 0)
                parts.Add($"{GetLoc("ne2.clan.eff_cap")} +{tier.ExtraMemberCapacity}");
            if (tier.InfluenceOutput > 0f)
                parts.Add($"{GetLoc("ne2.clan.eff_inf")} +{tier.InfluenceOutput:0.#}");

            string core = string.Join(" · ", parts);
            if (item.EffectiveLevel <= 0)
                return $"{GetLoc("ne2.clan.next_preview")}: {core}";
            return $"{core} ({GetLoc("ne2.clan.upkeep_short")} -{tier.AnnualUpkeep:0.#})";
        }

        private AffairBlockVisual CreateAffairBlock(int index)
        {
            var root = Ne2WindowFactory.CreateRect("AffairBlock_" + index, _affairsListHost);
            var layout = root.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 2f;
            layout.padding = new RectOffset(4, 4, 3, 4);
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;

            var bg = root.gameObject.AddComponent<Image>();
            bg.color = new Color(0.10f, 0.12f, 0.10f, 0.32f);
            bg.raycastTarget = false;

            var headerRow = Ne2WindowFactory.CreateStatRow(root, "HeaderRow");
            var effectRow = Ne2WindowFactory.CreateStatRow(root, "EffectRow");
            var bar = Ne2WindowFactory.CreateResearchBar("UpgradeBar", root, 14f);

            var actionRow = Ne2WindowFactory.CreateRect("ActionRow", root);
            var h = actionRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 6f;
            h.childAlignment = TextAnchor.MiddleRight;
            h.childControlWidth = false;
            h.childForceExpandWidth = false;
            h.childControlHeight = true;
            h.childForceExpandHeight = false;
            var arLe = actionRow.gameObject.AddComponent<LayoutElement>();
            arLe.minHeight = 18f;
            arLe.preferredHeight = 18f;

            var block = new AffairBlockVisual
            {
                Root = root.gameObject,
                HeaderRow = headerRow,
                EffectRow = effectRow,
                ProgressBar = bar
            };

            CreateActionButton(actionRow, "PriorityBtn", out block.PriorityButton, out block.PriorityBg, out block.PriorityLabel, () =>
            {
                if (_targetClan != null && ModClass.I?.ClanAffairsSystem != null)
                {
                    ModClass.I.ClanAffairsSystem.TrySetPriorityAffair(_targetClan, block.AffairId);
                    Refresh();
                }
            });

            CreateActionButton(actionRow, "PauseBtn", out block.PauseButton, out block.PauseBg, out block.PauseLabel, () =>
            {
                if (_targetClan != null && ModClass.I?.ClanAffairsSystem != null)
                {
                    ModClass.I.ClanAffairsSystem.TryToggleAffairPaused(_targetClan, block.AffairId);
                    Refresh();
                }
            });

            return block;
        }

        private void CreateActionButton(
            Transform parent,
            string name,
            out Button button,
            out Image bg,
            out Text label,
            UnityEngine.Events.UnityAction onClick)
        {
            var rect = Ne2WindowFactory.CreateRect(name, parent);
            rect.sizeDelta = new Vector2(88f, 17f);
            var le = rect.gameObject.AddComponent<LayoutElement>();
            le.minWidth = 88f;
            le.preferredWidth = 88f;
            le.minHeight = 17f;
            le.preferredHeight = 17f;

            bg = rect.gameObject.AddComponent<Image>();
            bg.sprite = _chipSprite;
            bg.type = Image.Type.Sliced;

            button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.onClick.AddListener(onClick);

            label = Ne2WindowFactory.CreateText("Label", rect, Mathf.Max(6, _nativeFontSize - 1), InactiveChipText, TextAnchor.MiddleCenter);
            Ne2WindowFactory.Stretch(label.rectTransform, new Vector2(2f, 1f), new Vector2(-2f, -1f));
        }

        private static void CreateDivider(Transform parent, string name)
        {
            var img = Ne2WindowFactory.CreateImage(name, parent, DividerColor);
            var le = img.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 1f;
            le.preferredHeight = 1f;
        }

        private static void SetRow(KeyValueField row, string label, string value, Color valueColor)
        {
            row.name_text.font = LocalizedTextManager.current_font;
            row.value.font = LocalizedTextManager.current_font;
            row.name_text.text = label;
            row.value.text = value;
            row.value.color = valueColor;
        }

        private static string GetLoc(string key) => LM.Has(key) ? LM.Get(key) : key;
    }
}
