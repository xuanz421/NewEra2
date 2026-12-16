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
    /// Native WorldBox-styled 1-screen Clan Affairs window (Plan 2.2):
    /// - Top 38px Patriarch live-avatar Ne2OfficerHeader with treasury/influence KPI pills;
    /// - Recessed Private School tutoring focus strip with native hover tooltips;
    /// - Compact 44px horizontal affair cards fitting all 3 affairs in one viewport without clipping.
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
            public TipButton Tip;
        }

        private sealed class AffairBlockVisual
        {
            public string AffairId;
            public GameObject Root;
            public Image IconImage;
            public Text LevelBadge;
            public Text NameText;
            public Text EffectText;
            public Ne2ResearchBar ProgressBar;
            public Button PriorityButton;
            public Image PriorityBg;
            public Text PriorityLabel;
            public TipButton PriorityTip;
            public Button PauseButton;
            public Image PauseBg;
            public Text PauseLabel;
            public TipButton PauseTip;
        }

        private ScrollWindow _window;
        private RectTransform _rect;
        private float _frameMargin;
        private int _nativeFontSize = 7;
        private Color _defaultValueColor;
        private Sprite _innerSlicedSprite;

        private static readonly Color ActiveChipBg = new Color(1f, 0.96f, 0.82f, 0.45f);
        private static readonly Color InactiveChipBg = new Color(0.15f, 0.17f, 0.15f, 0.28f);
        private static readonly Color ActiveChipText = new Color(1f, 0.94f, 0.74f, 1f);
        private static readonly Color InactiveChipText = new Color(0.76f, 0.78f, 0.72f, 1f);

        private Clan _targetClan;
        private Ne2OfficerHeader _officerHeader;
        private Text _focusTitleText;
        private Text _focusModeText;
        private RectTransform _focusGridHost;
        private Ne2StoneBanner _affairsBanner;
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
            bool wasActive = Instance.isActiveAndEnabled;
            ScrollWindow.showWindow(Ne2Const.ClanAffairsWindowId);
            if (wasActive || !Instance.isActiveAndEnabled) Instance.Refresh();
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
            panel._innerSlicedSprite = SpriteTextureLoader.getSprite("ui/special/windowInnerSliced");
            var rowSample = Ne2WindowFactory.GetStatRowPrefab();
            if (rowSample != null)
            {
                panel._nativeFontSize = rowSample.name_text.fontSize;
                panel._defaultValueColor = rowSample.value.color;
            }
            Instance = panel;
            panel.BuildLayout();

            Ne2WindowFactory.ConfigureVerticalScrollOnly(window);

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

            // 1. Unified 38px Patriarch Live-Avatar Header
            _officerHeader = Ne2WindowFactory.CreateOfficerHeader(content, _nativeFontSize, "ClanPatriarchHeader");

            // 2. Recessed Private School Focus Card
            var focusCard = new GameObject("FocusCard", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            focusCard.transform.SetParent(content, false);
            var fcBg = focusCard.GetComponent<Image>();
            fcBg.sprite = _innerSlicedSprite;
            fcBg.type = Image.Type.Sliced;
            fcBg.color = new Color(1f, 1f, 1f, 0.48f);
            fcBg.raycastTarget = false;
            var fcV = focusCard.GetComponent<VerticalLayoutGroup>();
            fcV.padding = new RectOffset(6, 6, 4, 5);
            fcV.spacing = 3f;
            fcV.childControlWidth = true;
            fcV.childForceExpandWidth = true;
            fcV.childControlHeight = true;
            fcV.childForceExpandHeight = false;

            var focusHead = Ne2WindowFactory.CreateRect("FocusHeaderRow", focusCard.transform);
            var fh = focusHead.gameObject.AddComponent<HorizontalLayoutGroup>();
            fh.spacing = 4f;
            fh.childAlignment = TextAnchor.MiddleLeft;
            fh.childControlWidth = true;
            fh.childForceExpandWidth = false;
            fh.childControlHeight = true;
            fh.childForceExpandHeight = false;
            var fhLe = focusHead.gameObject.AddComponent<LayoutElement>();
            fhLe.minHeight = 13f;
            fhLe.preferredHeight = 13f;

            var fIcon = Ne2WindowFactory.CreateImage("Icon", focusHead);
            fIcon.sprite = Ne2WindowFactory.LoadIconSprite("ui/Icons/iconBooks");
            fIcon.preserveAspect = true;
            var fiLe = fIcon.gameObject.AddComponent<LayoutElement>();
            fiLe.minWidth = 12f;
            fiLe.preferredWidth = 12f;
            fiLe.minHeight = 12f;
            fiLe.preferredHeight = 12f;

            _focusTitleText = Ne2WindowFactory.CreateText("FocusTitle", focusHead, Mathf.Max(6, _nativeFontSize - 1), new Color(0.90f, 0.92f, 0.86f, 1f), TextAnchor.MiddleLeft);
            _focusTitleText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var ftLe = _focusTitleText.gameObject.AddComponent<LayoutElement>();
            ftLe.flexibleWidth = 1f;
            ftLe.minHeight = 12f;

            _focusModeText = Ne2WindowFactory.CreateText("FocusMode", focusHead, Mathf.Max(5, _nativeFontSize - 1), Ne2WindowFactory.MutedColor, TextAnchor.MiddleRight);
            _focusModeText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var fmLe = _focusModeText.gameObject.AddComponent<LayoutElement>();
            fmLe.minHeight = 12f;

            _focusGridHost = Ne2WindowFactory.CreateRect("FocusChipsRow", focusCard.transform);
            var focusH = _focusGridHost.gameObject.AddComponent<HorizontalLayoutGroup>();
            focusH.spacing = 3f;
            focusH.childControlWidth = true;
            focusH.childForceExpandWidth = true;
            focusH.childControlHeight = true;
            focusH.childForceExpandHeight = true;
            var fgLe = _focusGridHost.gameObject.AddComponent<LayoutElement>();
            fgLe.minHeight = 16f;
            fgLe.preferredHeight = 16f;

            // 3. Stone banner + compact 1-screen Affairs list
            _affairsBanner = Ne2WindowFactory.CreateStoneBanner(content, "AffairsBanner", _nativeFontSize, "ui/Icons/iconClan");

            _affairsListHost = Ne2WindowFactory.CreateRect("AffairsListHost", content);
            var listLayout = _affairsListHost.gameObject.AddComponent<VerticalLayoutGroup>();
            listLayout.spacing = 4f;
            listLayout.childAlignment = TextAnchor.UpperCenter;
            listLayout.childControlWidth = true;
            listLayout.childForceExpandWidth = true;
            listLayout.childControlHeight = true;
            listLayout.childForceExpandHeight = false;
        }

        private void OnEnable()
        {
            Ne2WindowFactory.FitWindowToCanvas(_rect, DesignWidth, DesignHeight, _frameMargin);
            Refresh();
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

            // Bind Patriarch live-avatar Officer Header
            var chief = _targetClan.getChief();
            string clanColor = _targetClan.getColor()?.color_text ?? "#FFEFC2";
            string chiefVal = !string.IsNullOrEmpty(snap.ChiefName)
                ? Toolbox.coloredText(snap.ChiefName, clanColor)
                : GetLoc("ne2.ui.vacant");
            string seatText = string.IsNullOrEmpty(snap.SeatCityName)
                ? GetLoc("ne2.ui.none")
                : (snap.SeatDistressed ? $"{snap.SeatCityName} ({GetLoc("ne2.clan.distressed")})" : snap.SeatCityName);
            string scaleText = snap.MaxMembers > 0
                ? (snap.ExtraCapacity > 0
                    ? $"{snap.MemberCount}/{snap.MaxMembers} (+{snap.ExtraCapacity})"
                    : $"{snap.MemberCount}/{snap.MaxMembers}")
                : snap.MemberCount.ToString();

            float net = snap.LastIncome - snap.LastUpkeep;
            _officerHeader.Bind(
                chief,
                $"{GetLoc("ne2.clan.row_chief")} · {chiefVal}",
                $"{seatText} · {scaleText}",
                ("ui/Icons/iconResGold", $"{snap.Treasury:0.#} ({net:+0.#;-0.#;0})", net < -0.01f ? Ne2WindowFactory.AlertColor : Ne2WindowFactory.GoldAccentColor, "ne2.clan.row_treasury", string.Empty),
                ("ui/Icons/iconClan", snap.Influence.ToString("0.0"), Ne2WindowFactory.GoldAccentColor, "ne2.clan.row_influence", string.Empty));

            _focusTitleText.font = LocalizedTextManager.current_font;
            _focusTitleText.text = snap.SchoolEffectiveLevel > 0
                ? $"{GetLoc("ne2.clan.focus_header")} (Lv.{snap.SchoolEffectiveLevel})"
                : $"{GetLoc("ne2.clan.focus_header")} ({GetLoc("ne2.clan.school_inactive")})";

            _focusModeText.font = LocalizedTextManager.current_font;
            _focusModeText.text = GetLoc(snap.ManualFocusLocked ? "ne2.ui.mode_locked" : "ne2.clan.mode_chief_auto");
            _focusModeText.color = snap.ManualFocusLocked ? Ne2WindowFactory.GoldAccentColor : Ne2WindowFactory.MutedColor;

            SyncFocusChips(mod.ClanAffairLibrary.FocusLibrary.Focuses, snap);

            string affairModeTag = GetLoc(snap.ManualPriorityLocked ? "ne2.ui.mode_locked" : "ne2.clan.mode_chief_auto");
            _affairsBanner.Set(GetLoc("ne2.clan.affairs_header"), affairModeTag, "ui/Icons/iconClan");

            SyncAffairBlocks(snap);

            if (_window.transform_content != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_window.transform_content);
            }
        }

        private void SyncFocusChips(IReadOnlyList<ClanTutoringFocusAsset> focuses, ClanOverviewSnapshot snap)
        {
            while (_focusChips.Count < focuses.Count)
                _focusChips.Add(CreateFocusChip(_focusChips.Count));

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
                chip.Background.color = active ? ActiveChipBg : InactiveChipBg;
                chip.Label.color = !unlocked ? Ne2WindowFactory.MutedColor : (active ? ActiveChipText : InactiveChipText);

                if (chip.Tip != null)
                {
                    chip.Tip.textOnClick = focus.NameKey;
                    chip.Tip.textOnClickDescription = focus.DescKey ?? string.Empty;
                }
            }
        }

        private FocusChipVisual CreateFocusChip(int index)
        {
            var go = new GameObject("FocusChip_" + index, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(_focusGridHost, false);
            var bg = go.GetComponent<Image>();
            bg.sprite = _innerSlicedSprite;
            bg.type = Image.Type.Sliced;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.None;

            var le = go.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minHeight = 16f;
            le.preferredHeight = 16f;

            var label = Ne2WindowFactory.CreateText("Label", go.transform, Mathf.Max(6, _nativeFontSize - 1), InactiveChipText, TextAnchor.MiddleCenter);
            Ne2WindowFactory.Stretch(label.rectTransform, new Vector2(2f, 1f), new Vector2(-2f, -1f));
            label.horizontalOverflow = HorizontalWrapMode.Overflow;

            var tip = go.AddComponent<TipButton>();
            tip.type = "tip";
            tip.showOnClick = false;
            tip.hoverAction = null;
            tip.setHoverAction(new TooltipAction(tip.showTooltipDefault), true);

            var visual = new FocusChipVisual { Button = btn, Background = bg, Label = label, Tip = tip };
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
                _affairBlocks.Add(CreateAffairBlock(_affairBlocks.Count));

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

                block.IconImage.sprite = Ne2WindowFactory.LoadIconSprite(item.Asset.IconPath) ?? Ne2WindowFactory.LoadIconSprite("ui/Icons/iconClan");
                block.LevelBadge.font = LocalizedTextManager.current_font;
                block.LevelBadge.text = $"Lv.{item.Level}";
                block.LevelBadge.color = item.SuspendedByDeficit ? Ne2WindowFactory.AlertColor : Ne2WindowFactory.GoldAccentColor;

                block.NameText.font = LocalizedTextManager.current_font;
                block.NameText.text = GetLoc(item.Asset.NameKey);

                string statusPrefix = string.Empty;
                Color effColor = item.EffectiveLevel > 0 ? _defaultValueColor : Ne2WindowFactory.MutedColor;
                if (item.ManualPaused)
                {
                    statusPrefix = $"[{GetLoc("ne2.clan.state_paused")}] ";
                    effColor = Ne2WindowFactory.MutedColor;
                }
                else if (item.AiPaused)
                {
                    statusPrefix = $"[{GetLoc("ne2.clan.state_ai_paused")}] ";
                    effColor = Ne2WindowFactory.MutedColor;
                }
                else if (item.SuspendedByDeficit)
                {
                    statusPrefix = $"[{GetLoc("ne2.clan.state_suspended")}] ";
                    effColor = Ne2WindowFactory.AlertColor;
                }

                block.EffectText.font = LocalizedTextManager.current_font;
                block.EffectText.text = statusPrefix + FormatAffairEffect(item);
                block.EffectText.color = effColor;

                if (item.Level >= item.MaxLevel)
                {
                    block.ProgressBar.Set(1f, GetLoc("ne2.clan.max_tier"));
                }
                else
                {
                    float ratio = item.NextUpgradeCost > 0f ? item.UpgradeProgress / item.NextUpgradeCost : 0f;
                    block.ProgressBar.Set(ratio, $"{item.UpgradeProgress:0.#} / {item.NextUpgradeCost:0.#}");
                }

                string prioKey = item.PriorityLockedByPlayer
                    ? "ne2.clan.btn_priority_locked"
                    : (item.IsPriority ? "ne2.clan.btn_priority_auto" : "ne2.clan.btn_priority_off");
                block.PriorityLabel.font = LocalizedTextManager.current_font;
                block.PriorityLabel.text = GetLoc(prioKey);
                block.PriorityBg.color = item.IsPriority ? ActiveChipBg : InactiveChipBg;
                block.PriorityLabel.color = item.IsPriority ? ActiveChipText : InactiveChipText;
                if (block.PriorityTip != null)
                    block.PriorityTip.textOnClick = prioKey;

                bool anyPaused = item.ManualPaused || item.AiPaused;
                string pauseKey = anyPaused ? "ne2.clan.btn_resume" : "ne2.clan.btn_pause";
                block.PauseLabel.font = LocalizedTextManager.current_font;
                block.PauseLabel.text = GetLoc(pauseKey);
                block.PauseBg.color = anyPaused ? ActiveChipBg : InactiveChipBg;
                block.PauseLabel.color = anyPaused ? ActiveChipText : InactiveChipText;
                if (block.PauseTip != null)
                    block.PauseTip.textOnClick = pauseKey;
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
            return $"{core} (-{tier.AnnualUpkeep:0.#})";
        }

        private AffairBlockVisual CreateAffairBlock(int index)
        {
            var root = new GameObject("AffairCard_" + index, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            root.transform.SetParent(_affairsListHost, false);

            var bg = root.GetComponent<Image>();
            bg.sprite = _innerSlicedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.50f);
            bg.raycastTarget = false;

            var le = root.GetComponent<LayoutElement>();
            le.minHeight = 42f;
            le.preferredHeight = 42f;

            var h = root.GetComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(6, 6, 4, 4);
            h.spacing = 6f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childForceExpandWidth = false;
            h.childControlHeight = true;
            h.childForceExpandHeight = false;

            // Left 32x34 icon + Lv badge slot
            var badgeGo = new GameObject("IconBadge", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            badgeGo.transform.SetParent(root.transform, false);
            var bImg = badgeGo.GetComponent<Image>();
            bImg.sprite = _innerSlicedSprite;
            bImg.type = Image.Type.Sliced;
            bImg.color = new Color(0.62f, 0.65f, 0.60f, 0.85f);
            bImg.raycastTarget = false;
            var bLe = badgeGo.GetComponent<LayoutElement>();
            bLe.minWidth = 32f;
            bLe.preferredWidth = 32f;
            bLe.minHeight = 32f;
            bLe.preferredHeight = 32f;
            var bV = badgeGo.GetComponent<VerticalLayoutGroup>();
            bV.padding = new RectOffset(2, 2, 2, 1);
            bV.spacing = 0f;
            bV.childAlignment = TextAnchor.MiddleCenter;
            bV.childControlWidth = true;
            bV.childForceExpandWidth = false;
            bV.childControlHeight = true;
            bV.childForceExpandHeight = false;

            var iconImg = Ne2WindowFactory.CreateImage("Icon", badgeGo.transform);
            iconImg.preserveAspect = true;
            var icLe = iconImg.gameObject.AddComponent<LayoutElement>();
            icLe.minWidth = 16f;
            icLe.preferredWidth = 16f;
            icLe.minHeight = 16f;
            icLe.preferredHeight = 16f;

            var lvlText = Ne2WindowFactory.CreateText("Level", badgeGo.transform, Mathf.Max(5, _nativeFontSize - 2), Ne2WindowFactory.GoldAccentColor, TextAnchor.MiddleCenter);
            lvlText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var lvLe = lvlText.gameObject.AddComponent<LayoutElement>();
            lvLe.minHeight = 10f;
            lvLe.preferredHeight = 10f;

            // Center title + effect + slim bar
            var center = Ne2WindowFactory.CreateRect("Center", root.transform);
            var cV = center.gameObject.AddComponent<VerticalLayoutGroup>();
            cV.spacing = 3f;
            cV.childAlignment = TextAnchor.MiddleLeft;
            cV.childControlWidth = true;
            cV.childForceExpandWidth = true;
            cV.childControlHeight = true;
            cV.childForceExpandHeight = false;
            var cLe = center.gameObject.AddComponent<LayoutElement>();
            cLe.flexibleWidth = 1f;
            cLe.minHeight = 30f;

            var infoLine = Ne2WindowFactory.CreateRect("InfoLine", center);
            var iH = infoLine.gameObject.AddComponent<HorizontalLayoutGroup>();
            iH.spacing = 4f;
            iH.childAlignment = TextAnchor.MiddleLeft;
            iH.childControlWidth = true;
            iH.childForceExpandWidth = false;
            iH.childControlHeight = true;
            iH.childForceExpandHeight = false;
            var ilLe = infoLine.gameObject.AddComponent<LayoutElement>();
            ilLe.minHeight = 13f;
            ilLe.preferredHeight = 13f;

            var nameText = Ne2WindowFactory.CreateText("Name", infoLine, _nativeFontSize, ActiveChipText, TextAnchor.MiddleLeft);
            nameText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var nLe = nameText.gameObject.AddComponent<LayoutElement>();
            nLe.minHeight = 12f;

            var effectText = Ne2WindowFactory.CreateText("Effect", infoLine, Mathf.Max(5, _nativeFontSize - 1), _defaultValueColor, TextAnchor.MiddleRight);
            effectText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var eLe = effectText.gameObject.AddComponent<LayoutElement>();
            eLe.flexibleWidth = 1f;
            eLe.minHeight = 12f;

            var bar = Ne2WindowFactory.CreateResearchBar("UpgradeBar", center, 12f);

            // Right compact toggle buttons
            var actions = Ne2WindowFactory.CreateRect("Actions", root.transform);
            var aH = actions.gameObject.AddComponent<HorizontalLayoutGroup>();
            aH.spacing = 3f;
            aH.childAlignment = TextAnchor.MiddleRight;
            aH.childControlWidth = true;
            aH.childForceExpandWidth = false;
            aH.childControlHeight = true;
            aH.childForceExpandHeight = false;

            var block = new AffairBlockVisual
            {
                Root = root,
                IconImage = iconImg,
                LevelBadge = lvlText,
                NameText = nameText,
                EffectText = effectText,
                ProgressBar = bar
            };

            CreateActionButton(actions, "PriorityBtn", out block.PriorityButton, out block.PriorityBg, out block.PriorityLabel, out block.PriorityTip, () =>
            {
                if (_targetClan != null && ModClass.I?.ClanAffairsSystem != null)
                {
                    ModClass.I.ClanAffairsSystem.TrySetPriorityAffair(_targetClan, block.AffairId);
                    Refresh();
                }
            });

            CreateActionButton(actions, "PauseBtn", out block.PauseButton, out block.PauseBg, out block.PauseLabel, out block.PauseTip, () =>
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
            out TipButton tip,
            UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minWidth = 44f;
            le.preferredWidth = 44f;
            le.minHeight = 20f;
            le.preferredHeight = 20f;

            bg = go.GetComponent<Image>();
            bg.sprite = _innerSlicedSprite;
            bg.type = Image.Type.Sliced;

            button = go.GetComponent<Button>();
            button.targetGraphic = bg;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(onClick);

            label = Ne2WindowFactory.CreateText("Label", go.transform, Mathf.Max(5, _nativeFontSize - 1), InactiveChipText, TextAnchor.MiddleCenter);
            Ne2WindowFactory.Stretch(label.rectTransform, new Vector2(2f, 1f), new Vector2(-2f, -1f));
            label.horizontalOverflow = HorizontalWrapMode.Overflow;

            tip = go.AddComponent<TipButton>();
            tip.type = "tip";
            tip.showOnClick = false;
            tip.hoverAction = null;
            tip.setHoverAction(new TooltipAction(tip.showTooltipDefault), true);
        }

        private static string GetLoc(string key) => Ne2WindowFactory.Localize(key);
    }
}
