using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using NeoModLoader.General;
using NewEra2.CityResearch;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native WorldBox-styled City Technology tab:
    /// - Annual research experience row with icon;
    /// - Compact active research project slot(s) with tech icon + native progress bar;
    /// - 24x24 pixel icon wall of mastered technologies (warm gold frame = Local practice,
    ///   silver-blue frame with mini book badge = Kingdom spread) with native WorldBox tooltips.
    /// </summary>
    public sealed class CityTechnologyPanel : MonoBehaviour
    {
        internal const string TabName = "Technology";
        private const string ContentName = "NewEra2CityTechnology";
        private const string TechTooltipId = "ne2_city_tech";
        private static readonly string EmptyValue = "\u2014";
        private static bool _tooltipRegistered;
        private static City _tooltipCity;

        private sealed class TechIconSlotVisual
        {
            public string TechId;
            public bool IsLocal;
            public bool IsScattered;
            public GameObject Root;
            public Image Plate;
            public Outline Outline;
            public Image Icon;
            public GameObject SpreadBadge;
        }

        private readonly List<ProjectRow> _projectRows = new List<ProjectRow>();
        private readonly List<TechIconSlotVisual> _techSlots = new List<TechIconSlotVisual>();
        private CityWindow _owner;
        private LayoutElement _size;
        private Sprite _innerSlicedSprite;
        private int _nativeFontSize = 7;
        private KeyValueField _annualExperience;
        private Ne2StoneBanner _projectsBanner;
        private RectTransform _projects;
        private Ne2StoneBanner _technologiesBanner;
        private GameObject _technologiesBox;
        private RectTransform _technologiesGrid;
        private Text _technologiesEmpty;
        private float _refreshAt;
        private long _lastCityId = -1L;
        private int _lastWorldYear = int.MinValue;
        private float _lastAnnualExp = -1f;

        internal int RenderedTechIconCount { get; private set; }

        internal static CityTechnologyPanel Find(ScrollWindow window)
        {
            return window?.transform_content?.Find(ContentName)?.GetComponent<CityTechnologyPanel>();
        }

        internal static void Ensure(CityWindow owner)
        {
            var window = owner.scroll_window;
            var tab = window?.tabs?._tabs.Find(item => item != null && item.name == TabName);
            if (tab == null) return;

            Ne2WindowFactory.SetTabIcon(tab, "ui/Icons/iconKnowledge");
            Ne2WindowFactory.SetTabTooltip(tab, "ne2.city_technology.tab_name", "ne2.city_technology.tab_desc");

            var panel = Find(window);
            if (panel == null)
            {
                int index = tab.tab_elements.FindIndex(item => item != null && item.name == "content_technology");
                if (index < 0) return;

                EnsureTechTooltipRegistered();

                var placeholder = tab.tab_elements[index];
                var root = CreateList(ContentName, window.transform_content, new RectOffset(7, 7, 4, 4), 4f);
                root.gameObject.SetActive(false);
                root.SetSiblingIndex(placeholder.GetSiblingIndex());
                panel = root.gameObject.AddComponent<CityTechnologyPanel>();
                panel._owner = owner;
                panel._innerSlicedSprite = SpriteTextureLoader.getSprite("ui/special/windowInnerSliced");
                var rowSample = Ne2WindowFactory.GetStatRowPrefab();
                if (rowSample?.name_text != null) panel._nativeFontSize = rowSample.name_text.fontSize;
                panel.Build(root);

                tab.tab_elements[index] = root;
                bool visible = placeholder.gameObject.activeSelf;
                placeholder.gameObject.SetActive(false);
                window.tabs.refillTabsWithContent();
                root.gameObject.SetActive(visible);
                return;
            }

            if (panel.isActiveAndEnabled) panel.Refresh();
        }

        private void Build(RectTransform root)
        {
            _size = root.gameObject.AddComponent<LayoutElement>();
            SyncWidth(root);

            _annualExperience = Ne2WindowFactory.CreateStatRow(root, "AnnualExperience", "ui/Icons/iconKnowledge");

            var research = CreateList("Research", root, new RectOffset(), 2f);
            _projectsBanner = Ne2WindowFactory.CreateStoneBanner(research, "ResearchBanner", _nativeFontSize, "ui/Icons/iconKnowledge");
            _projects = CreateList("ResearchProjects", research, new RectOffset(), 3f);

            var knowledge = CreateList("Knowledge", root, new RectOffset(), 2f);
            _technologiesBanner = Ne2WindowFactory.CreateStoneBanner(knowledge, "TechnologiesBanner", _nativeFontSize, "ui/Icons/iconAnvil");

            var gridBox = new GameObject("KnownTechnologiesBox", typeof(RectTransform), typeof(Image), typeof(GridLayoutGroup));
            gridBox.transform.SetParent(knowledge, false);
            var bg = gridBox.GetComponent<Image>();
            bg.sprite = _innerSlicedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.46f);
            bg.raycastTarget = false;

            var grid = gridBox.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(24f, 24f);
            grid.spacing = new Vector2(3f, 3f);
            grid.padding = new RectOffset(5, 5, 5, 5);
            grid.childAlignment = TextAnchor.UpperLeft;

            _technologiesBox = gridBox;
            _technologiesGrid = (RectTransform)gridBox.transform;

            _technologiesEmpty = Ne2WindowFactory.CreateText("KnownEmpty", knowledge, Mathf.Max(6, _nativeFontSize - 1), Ne2WindowFactory.MutedColor, TextAnchor.MiddleCenter);
            var emptyLe = _technologiesEmpty.gameObject.AddComponent<LayoutElement>();
            emptyLe.minHeight = 14f;
            emptyLe.preferredHeight = 14f;
            _technologiesEmpty.gameObject.SetActive(false);
        }

        private void SyncWidth(RectTransform root)
        {
            var window = _owner.scroll_window;
            float width = window.transform_viewport.rect.width;
            if (width <= 1f) width = window._bg_rect.rect.width;
            float contentWidth = width > 120f ? Mathf.Max(160f, width - 14f) : 202f;
            root.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, contentWidth);
            _size.minWidth = _size.preferredWidth = contentWidth;
            _size.flexibleWidth = 0f;
        }

        private City _lastCity;
        private CityResearchOverview _lastOverview;
        private string _lastLanguage;
        private Font _lastFont;
        private bool _bound;

        private void OnEnable() { _bound = false; Refresh(); }

        private static bool SameOverview(CityResearchOverview a, CityResearchOverview b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.AnnualExperience != b.AnnualExperience ||
                a.Projects.Count != b.Projects.Count || a.Technologies.Count != b.Technologies.Count) return false;
            for (int i = 0; i < a.Projects.Count; i++)
            {
                var x = a.Projects[i]; var y = b.Projects[i];
                if (x.TechnologyId != y.TechnologyId || x.Experience != y.Experience || x.RequiredExperience != y.RequiredExperience) return false;
            }
            for (int i = 0; i < a.Technologies.Count; i++)
            {
                var x = a.Technologies[i]; var y = b.Technologies[i];
                if (x.TechnologyId != y.TechnologyId || x.IsLocal != y.IsLocal || x.IsScattered != y.IsScattered) return false;
            }
            return true;
        }

        private void Update()
        {
            if (Time.unscaledTime < _refreshAt) return;
            _refreshAt = Time.unscaledTime + 0.5f;

            var city = _owner != null ? _owner.meta_object : null;
            long cityId = city != null && !city.isRekt() ? city.getID() : -1L;
            int worldYear = World.world?.map_stats != null ? Date.getCurrentYear() : int.MinValue;
            string lang = LocalizedTextManager.current_language?.id;
            var state = cityId >= 0 ? ModClass.I?.CityTechnologySystem?.GetState(city) : null;
            float annualExp = state != null ? state.AnnualExperience : -1f;

            if (_bound
                && cityId == _lastCityId
                && worldYear == _lastWorldYear
                && string.Equals(lang, _lastLanguage, System.StringComparison.Ordinal)
                && Mathf.Abs(annualExp - _lastAnnualExp) < 0.001f)
            {
                return;
            }

            Refresh();
        }

        internal void Refresh()
        {
            _refreshAt = Time.unscaledTime + 0.5f;
            var rootRect = (RectTransform)transform;
            SyncWidth(rootRect);

            var city = _owner.meta_object;
            _lastCityId = city != null && !city.isRekt() ? city.getID() : -1L;
            _lastWorldYear = World.world?.map_stats != null ? Date.getCurrentYear() : int.MinValue;

            var overview = city != null && !city.isRekt() ? ModClass.I.CityTechnologySystem?.GetOverview(city) : null;
            _lastAnnualExp = overview != null ? overview.AnnualExperience : -1f;
            var language = LocalizedTextManager.current_language?.id;
            var font = LocalizedTextManager.current_font;
            if (_bound && ReferenceEquals(city, _lastCity) && string.Equals(_lastLanguage, language, System.StringComparison.Ordinal) && _lastFont == font && SameOverview(_lastOverview, overview)) return;

            _bound = true;
            _lastCity = city;
            _lastLanguage = language;
            _lastFont = font;
            _lastOverview = overview;

            Ne2WindowFactory.BindStatRow(
                _annualExperience,
                L("annual_experience", "Annual experience"),
                overview == null ? EmptyValue : overview.AnnualExperience.ToString("+0.##;-0.##;0"),
                null,
                "ui/Icons/iconKnowledge");

            int projectCount = overview?.Projects.Count ?? 0;
            int technologyCount = overview?.Technologies.Count ?? 0;
            RenderedTechIconCount = technologyCount;

            _projectsBanner.Set(
                L("research", "Research"),
                projectCount > 0 ? projectCount.ToString() : L("no_slots", "No research slots"),
                "ui/Icons/iconKnowledge");
            _projects.gameObject.SetActive(projectCount > 0);

            for (int i = 0; i < projectCount; i++)
            {
                if (i == _projectRows.Count) _projectRows.Add(new ProjectRow(_projects, _innerSlicedSprite, _nativeFontSize));
                _projectRows[i].Bind(overview.Projects[i]);
            }
            for (int i = projectCount; i < _projectRows.Count; i++)
                _projectRows[i].Root.gameObject.SetActive(false);

            _technologiesBanner.Set(
                L("known", "Active technologies"),
                technologyCount.ToString(),
                "ui/Icons/iconAnvil");

            _technologiesBox.SetActive(technologyCount > 0);
            _technologiesEmpty.font = LocalizedTextManager.current_font;
            _technologiesEmpty.text = L("none_known", "None yet");
            _technologiesEmpty.gameObject.SetActive(technologyCount == 0);

            for (int i = 0; i < technologyCount; i++)
            {
                if (i == _techSlots.Count) _techSlots.Add(CreateTechIconSlot(_techSlots.Count));
                BindTechIconSlot(_techSlots[i], overview.Technologies[i], city);
            }
            for (int i = technologyCount; i < _techSlots.Count; i++)
                _techSlots[i].Root.SetActive(false);

            LayoutRebuilder.ForceRebuildLayoutImmediate(rootRect);
            if (_owner?.scroll_window?.transform_content is RectTransform contentRect)
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
        }

        private TechIconSlotVisual CreateTechIconSlot(int index)
        {
            var go = new GameObject("TechSlot_" + index, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(_technologiesGrid, false);

            var plate = go.GetComponent<Image>();
            plate.sprite = _innerSlicedSprite;
            plate.type = Image.Type.Sliced;
            plate.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = plate;
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };

            var outline = go.AddComponent<Outline>();
            outline.effectDistance = new Vector2(0.75f, -0.75f);

            var icon = Ne2WindowFactory.CreateImage("Icon", go.transform);
            icon.preserveAspect = true;
            Ne2WindowFactory.Stretch(icon.rectTransform, new Vector2(3f, 3f), new Vector2(-3f, -3f));

            var badge = Ne2WindowFactory.CreateImage("SpreadBadge", go.transform);
            badge.sprite = Ne2WindowFactory.LoadIconSprite("ui/Icons/iconBooks");
            badge.preserveAspect = true;
            badge.rectTransform.anchorMin = new Vector2(1f, 0f);
            badge.rectTransform.anchorMax = new Vector2(1f, 0f);
            badge.rectTransform.pivot = new Vector2(1f, 0f);
            badge.rectTransform.sizeDelta = new Vector2(9f, 9f);
            badge.rectTransform.anchoredPosition = new Vector2(-1f, 1f);
            badge.gameObject.SetActive(false);

            var visual = new TechIconSlotVisual
            {
                Root = go,
                Plate = plate,
                Outline = outline,
                Icon = icon,
                SpreadBadge = badge.gameObject
            };

            var tip = go.AddComponent<TipButton>();
            tip.type = TechTooltipId;
            tip.showOnClick = false;
            tip.hoverAction = null;
            tip.setHoverAction(() =>
            {
                if (string.IsNullOrEmpty(visual.TechId)) return;
                _tooltipCity = _owner != null ? _owner.meta_object : null;
                Tooltip.show(visual.Root, TechTooltipId, new TooltipData
                {
                    custom_data_string = new CustomDataContainer<string>
                    {
                        ["tech_id"] = visual.TechId,
                        ["local"] = visual.IsLocal ? "1" : "0",
                        ["scattered"] = visual.IsScattered ? "1" : "0"
                    }
                });
            });

            return visual;
        }

        private static void BindTechIconSlot(TechIconSlotVisual slot, CityTechnologyEntry entry, City city)
        {
            slot.TechId = entry.TechnologyId;
            slot.IsLocal = entry.IsLocal;
            slot.IsScattered = entry.IsScattered;
            slot.Root.name = "Tech_" + entry.TechnologyId;
            slot.Icon.sprite = Ne2WindowFactory.ResolveTechSprite(entry.TechnologyId);
            slot.Icon.color = Color.white;

            if (entry.IsLocal)
            {
                slot.Plate.color = new Color(1f, 0.98f, 0.90f, 0.88f);
                slot.Outline.effectColor = Toolbox.makeColor("#D8BD75");
                slot.Outline.enabled = true;
                slot.SpreadBadge.SetActive(false);
            }
            else
            {
                slot.Plate.color = new Color(0.80f, 0.90f, 1f, 0.78f);
                slot.Outline.effectColor = Toolbox.makeColor("#6CA6D8");
                slot.Outline.enabled = true;
                slot.SpreadBadge.SetActive(entry.IsScattered);
            }

            slot.Root.SetActive(true);
        }

        private static void EnsureTechTooltipRegistered()
        {
            if (_tooltipRegistered || AssetManager.tooltips == null) return;
            if (AssetManager.tooltips.get(TechTooltipId) == null)
            {
                AssetManager.tooltips.add(new TooltipAsset
                {
                    id = TechTooltipId,
                    prefab_id = "tooltips/tooltip_normal",
                    callback = ShowCityTechTooltip
                });
            }
            _tooltipRegistered = true;
        }

        private static void ShowCityTechTooltip(Tooltip pTooltip, string pType, TooltipData pData)
        {
            string techId = null;
            string localStr = null;
            string scatteredStr = null;
            pData?.custom_data_string?.TryGetValue("tech_id", out techId);
            pData?.custom_data_string?.TryGetValue("local", out localStr);
            pData?.custom_data_string?.TryGetValue("scattered", out scatteredStr);
            if (string.IsNullOrEmpty(techId)) return;

            var mod = ModClass.I;
            var asset = mod?.CityTechnologies?.Get(techId);
            bool isLocal = localStr == "1";
            bool isScattered = scatteredStr == "1";

            var sb = new StringBuilder();
            var sources = new List<string>(2);
            if (isLocal)
            {
                string localTag = L("source_local", "Local practice");
                if (asset != null && asset.DecayYears > 0 && _tooltipCity != null && !_tooltipCity.isRekt())
                {
                    var state = mod.CityTechnologySystem?.GetState(_tooltipCity);
                    if (state != null && state.Learned.TryGetValue(techId, out int learnedYear))
                    {
                        int remain = Mathf.Max(0, learnedYear + asset.DecayYears - Date.getCurrentYear());
                        localTag = $"{localTag} ({remain}y)";
                    }
                }
                sources.Add(localTag);
            }
            if (isScattered)
                sources.Add(L("source_scattered", "Kingdom spread"));

            if (sources.Count > 0)
                sb.Append('[').Append(string.Join(" · ", sources)).Append(']');

            if (asset != null && !string.IsNullOrEmpty(asset.CodexGroupId))
            {
                string codexName = Ne2WindowFactory.LocalizeOr("ne2_" + asset.CodexGroupId + "_name", asset.CodexGroupId);
                sb.AppendLine().Append(codexName);
            }

            string descKey = "ne2_tech_" + techId + "_desc";
            if (LM.Has(descKey))
                sb.AppendLine().Append(LM.Get(descKey));

            pTooltip.setTitle(TechnologyName(techId));
            pTooltip.setDescription(sb.ToString());
        }

        private static RectTransform CreateList(string name, Transform parent, RectOffset padding, float spacing)
        {
            var root = Ne2WindowFactory.CreateRect(name, parent);
            var layout = root.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = padding;
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            return root;
        }

        private static string TechnologyName(string id) => Ne2WindowFactory.LocalizeOr("ne2_tech_" + id + "_name", id);
        private static string L(string key, string fallback) => Ne2WindowFactory.LocalizeOr("ne2.city_technology." + key, fallback);

        private sealed class ProjectRow
        {
            internal readonly GameObject Root;
            private readonly Image _icon;
            private readonly Text _name;
            private readonly Text _status;
            private readonly Ne2ResearchBar _progress;

            internal ProjectRow(Transform parent, Sprite slicedSprite, int fontSize)
            {
                var card = new GameObject("ResearchSlot", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
                card.transform.SetParent(parent, false);
                var bg = card.GetComponent<Image>();
                bg.sprite = slicedSprite;
                bg.type = Image.Type.Sliced;
                bg.color = new Color(1f, 1f, 1f, 0.45f);
                bg.raycastTarget = false;

                var v = card.GetComponent<VerticalLayoutGroup>();
                v.padding = new RectOffset(5, 5, 4, 4);
                v.spacing = 2f;
                v.childControlWidth = true;
                v.childForceExpandWidth = true;
                v.childControlHeight = true;
                v.childForceExpandHeight = false;

                var top = Ne2WindowFactory.CreateRect("Top", card.transform);
                var h = top.gameObject.AddComponent<HorizontalLayoutGroup>();
                h.spacing = 4f;
                h.childAlignment = TextAnchor.MiddleLeft;
                h.childControlWidth = true;
                h.childForceExpandWidth = false;
                h.childControlHeight = true;
                h.childForceExpandHeight = false;
                var topLe = top.gameObject.AddComponent<LayoutElement>();
                topLe.minHeight = 15f;
                topLe.preferredHeight = 15f;

                _icon = Ne2WindowFactory.CreateImage("Icon", top);
                _icon.preserveAspect = true;
                var iLe = _icon.gameObject.AddComponent<LayoutElement>();
                iLe.minWidth = 14f;
                iLe.preferredWidth = 14f;
                iLe.minHeight = 14f;
                iLe.preferredHeight = 14f;

                _name = Ne2WindowFactory.CreateText("TechName", top, fontSize, Ne2WindowFactory.GoldAccentColor, TextAnchor.MiddleLeft);
                _name.horizontalOverflow = HorizontalWrapMode.Overflow;
                var nLe = _name.gameObject.AddComponent<LayoutElement>();
                nLe.flexibleWidth = 1f;
                nLe.minHeight = 13f;

                _status = Ne2WindowFactory.CreateText("SlotTag", top, Mathf.Max(5, fontSize - 1), Ne2WindowFactory.MutedColor, TextAnchor.MiddleRight);
                _status.horizontalOverflow = HorizontalWrapMode.Overflow;
                var sLe = _status.gameObject.AddComponent<LayoutElement>();
                sLe.minHeight = 13f;

                _progress = Ne2WindowFactory.CreateResearchBar("ResearchProgress", card.transform, 12f);
                Root = card;
            }

            internal void Bind(CityResearchProject project)
            {
                bool active = !string.IsNullOrEmpty(project.TechnologyId);
                _icon.sprite = active ? Ne2WindowFactory.ResolveTechSprite(project.TechnologyId) : Ne2WindowFactory.LoadIconSprite("ui/Icons/iconKnowledge");
                _icon.color = active ? Color.white : Ne2WindowFactory.MutedColor;
                _name.font = LocalizedTextManager.current_font;
                _name.text = active ? TechnologyName(project.TechnologyId) : L("idle", "Idle");
                _name.color = active ? Ne2WindowFactory.GoldAccentColor : Ne2WindowFactory.MutedColor;
                _status.font = LocalizedTextManager.current_font;
                _status.text = L("project", "Project");

                _progress.Root.SetActive(active);
                if (active)
                {
                    float ratio = project.RequiredExperience > 0f ? project.Experience / project.RequiredExperience : 0f;
                    _progress.Set(ratio, $"{project.Experience:0.##} / {project.RequiredExperience:0.##}");
                }
                Root.SetActive(true);
            }
        }
    }

    [HarmonyPatch(typeof(CityWindow), nameof(CityWindow.showTopPartInformation))]
    internal static class PatchCityTechnologyWindow
    {
        private static void Postfix(CityWindow __instance) => CityTechnologyPanel.Ensure(__instance);
    }
}
