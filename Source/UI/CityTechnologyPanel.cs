using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NeoModLoader.General;
using NewEra2.CityResearch;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    public sealed class CityTechnologyPanel : MonoBehaviour
    {
        internal const string TabName = "Technology";
        private const string ContentName = "NewEra2CityTechnology";
        private static readonly string EmptyValue = "\u2014";

        private readonly List<ProjectRow> _projectRows = new List<ProjectRow>();
        private readonly List<KeyValueField> _technologyRows = new List<KeyValueField>();
        private CityWindow _owner;
        private LayoutElement _size;
        private KeyValueField _annualExperience;
        private KeyValueField _projectsHeading;
        private KeyValueField _technologiesHeading;
        private RectTransform _projects;
        private RectTransform _technologies;
        private float _refreshAt;

        internal static CityTechnologyPanel Find(ScrollWindow window)
        {
            return window?.transform_content?.Find(ContentName)?.GetComponent<CityTechnologyPanel>();
        }

        internal static void Ensure(CityWindow owner)
        {
            var window = owner.scroll_window;
            var tab = window?.tabs?._tabs.Find(item => item != null && item.name == TabName);
            if (tab == null) return;

            var iconImg = tab.GetComponentsInChildren<Image>(true).FirstOrDefault(img => img.transform != tab.transform);
            if (iconImg != null)
            {
                var sprite = SpriteTextureLoader.getSprite("ui/Icons/iconKnowledge");
                if (sprite != null) iconImg.sprite = sprite;
            }
            var tip = tab.GetComponent<TipButton>() ?? tab.gameObject.AddComponent<TipButton>();
            tab._tip_button = tip;
            tip.type = "tip";
            tip.textOnClick = "ne2.city_technology.tab_name";
            tip.textOnClickDescription = "ne2.city_technology.tab_desc";
            tip.hoverAction = null;
            tip.setHoverAction(new TooltipAction(tip.showTooltipDefault), true);

            var panel = Find(window);
            if (panel == null)
            {
                int index = tab.tab_elements.FindIndex(item => item != null && item.name == "content_technology");
                if (index < 0) return;

                var placeholder = tab.tab_elements[index];
                var root = CreateList(ContentName, window.transform_content, new RectOffset(7, 7, 4, 4), 4f);
                root.gameObject.SetActive(false);
                root.SetSiblingIndex(placeholder.GetSiblingIndex());
                panel = root.gameObject.AddComponent<CityTechnologyPanel>();
                panel._owner = owner;
                panel.Build(root);

                tab.tab_elements[index] = root;
                bool visible = placeholder.gameObject.activeSelf;
                placeholder.gameObject.SetActive(false);
                window.tabs.refillTabsWithContent();
                root.gameObject.SetActive(visible);
            }

            if (panel.isActiveAndEnabled) panel.Refresh();
        }

        private void Build(RectTransform root)
        {
            _size = root.gameObject.AddComponent<LayoutElement>();
            SyncWidth(root);
            _annualExperience = CreateRow(root, "AnnualExperience", 0.60f);
            var research = CreateList("Research", root, new RectOffset(), 2f);
            _projectsHeading = CreateRow(research, "ResearchHeading", 0.60f, isHeading: true);
            _projects = CreateList("ResearchProjects", research, new RectOffset(), 3f);
            var knowledge = CreateList("Knowledge", root, new RectOffset(), 2f);
            _technologiesHeading = CreateRow(knowledge, "TechnologiesHeading", 0.60f, isHeading: true);
            _technologies = CreateList("KnownTechnologies", knowledge, new RectOffset(), 2f);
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

        private void OnEnable() => Refresh();

        private void Update()
        {
            if (Time.unscaledTime >= _refreshAt) Refresh();
        }

        internal void Refresh()
        {
            _refreshAt = Time.unscaledTime + 0.5f;
            var rootRect = (RectTransform)transform;
            SyncWidth(rootRect);

            var city = _owner.meta_object;
            var overview = city != null && !city.isRekt() ? ModClass.I.CityTechnologySystem?.GetOverview(city) : null;
            SetRow(_annualExperience, L("annual_experience", "Annual experience"),
                overview == null ? EmptyValue : overview.AnnualExperience.ToString("+0.##;-0.##;0"));
            int projectCount = overview?.Projects.Count ?? 0;
            int technologyCount = overview?.Technologies.Count ?? 0;
            SetRow(_projectsHeading, L("research", "Research"),
                projectCount > 0 ? string.Empty : L("no_slots", "No research slots"));
            SetRow(_technologiesHeading, L("known", "Active technologies"),
                technologyCount > 0 ? string.Empty : L("none_known", "None yet"));
            _projects.gameObject.SetActive(projectCount > 0);
            _technologies.gameObject.SetActive(technologyCount > 0);

            for (int i = 0; i < projectCount; i++)
            {
                if (i == _projectRows.Count) _projectRows.Add(new ProjectRow(_projects));
                _projectRows[i].Bind(overview.Projects[i]);
            }
            for (int i = projectCount; i < _projectRows.Count; i++)
                _projectRows[i].Root.gameObject.SetActive(false);

            for (int i = 0; i < technologyCount; i++)
            {
                if (i == _technologyRows.Count)
                    _technologyRows.Add(CreateRow(_technologies, "Technology", 0.38f));
                var row = _technologyRows[i];
                var technology = overview.Technologies[i];
                SetRow(row, TechnologyName(technology.TechnologyId), TechnologySources(technology));
                row.gameObject.SetActive(true);
            }
            for (int i = technologyCount; i < _technologyRows.Count; i++)
                _technologyRows[i].gameObject.SetActive(false);

            LayoutRebuilder.ForceRebuildLayoutImmediate(rootRect);
            if (_owner?.scroll_window?.transform_content is RectTransform contentRect)
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
        }

        private static string TechnologySources(CityTechnologyEntry entry)
        {
            var sources = new List<string>(2);
            if (entry.IsLocal) sources.Add(L("source_local", "Local practice"));
            if (entry.IsScattered) sources.Add(L("source_scattered", "Kingdom spread"));
            return sources.Count == 0 ? EmptyValue : string.Join(" \u00b7 ", sources);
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

        private static KeyValueField CreateRow(Transform parent, string name, float split, bool isHeading = false)
        {
            var row = Ne2WindowFactory.CreateStatRow(parent, name);
            if (row.TryGetComponent<LayoutGroup>(out var layout)) layout.enabled = false;
            if (row.TryGetComponent<ContentSizeFitter>(out var fitter)) fitter.enabled = false;
            var size = row.GetComponent<LayoutElement>() ?? row.gameObject.AddComponent<LayoutElement>();
            size.minWidth = 0f;
            size.preferredWidth = -1f;
            size.flexibleWidth = 1f;
            size.minHeight = size.preferredHeight = isHeading ? 14f : 16f;
            size.flexibleHeight = 0f;
            foreach (var graphic in row.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;

            var background = row.background.rectTransform;
            if (background != row.transform)
            {
                background.SetParent(row.transform, false);
                background.SetAsFirstSibling();
                Ne2WindowFactory.Stretch(background, Vector2.zero, Vector2.zero);
            }
            if (isHeading)
            {
                row.background.enabled = false;
                row.name_text.color = new Color(0.95f, 0.85f, 0.55f, 1f);
            }
            else
            {
                row.background.enabled = true;
                row.background.color = new Color(0f, 0f, 0f, 0.22f);
            }
            Place(row.name_text, 0f, split, TextAnchor.MiddleLeft);
            Place(row.value, split, 1f, TextAnchor.MiddleRight);
            return row;

            void Place(Text text, float left, float right, TextAnchor alignment)
            {
                var rect = text.rectTransform;
                rect.SetParent(row.transform, false);
                rect.anchorMin = new Vector2(left, 0f);
                rect.anchorMax = new Vector2(right, 1f);
                rect.offsetMin = new Vector2(left == 0f ? 4f : 2f, 1f);
                rect.offsetMax = new Vector2(-4f, -1f);
                text.alignment = alignment;
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 5;
                text.resizeTextMaxSize = text.fontSize;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Overflow;
            }
        }

        private static void SetRow(KeyValueField row, string name, string value)
        {
            row.name_text.font = LocalizedTextManager.current_font;
            row.value.font = LocalizedTextManager.current_font;
            row.name_text.text = name;
            row.value.text = value;
        }

        private static string TechnologyName(string id) => Localize("ne2_tech_" + id + "_name", id);
        private static string L(string key, string fallback) => Localize("ne2.city_technology." + key, fallback);
        private static string Localize(string key, string fallback) => LM.Has(key) ? LM.Get(key) : fallback;

        private sealed class ProjectRow
        {
            internal readonly RectTransform Root;
            private readonly KeyValueField _name;
            private readonly Ne2ResearchBar _progress;

            internal ProjectRow(Transform parent)
            {
                Root = CreateList("ResearchSlot", parent, new RectOffset(), 1f);
                _name = CreateRow(Root, "Project", 0.45f);
                _progress = Ne2WindowFactory.CreateResearchBar("ResearchProgress", Root, 14f);
            }

            internal void Bind(CityResearchProject project)
            {
                bool active = !string.IsNullOrEmpty(project.TechnologyId);
                SetRow(_name, L("project", "Project"), active
                    ? TechnologyName(project.TechnologyId)
                    : L("idle", "Idle"));
                _progress.Root.SetActive(active);
                if (active)
                {
                    float ratio = project.RequiredExperience > 0f ? project.Experience / project.RequiredExperience : 0f;
                    _progress.Set(ratio, $"{project.Experience:0.##} / {project.RequiredExperience:0.##}");
                }
                Root.gameObject.SetActive(true);
            }
        }
    }

    [HarmonyPatch(typeof(CityWindow), nameof(CityWindow.showTopPartInformation))]
    internal static class PatchCityTechnologyWindow
    {
        private static void Postfix(CityWindow __instance) => CityTechnologyPanel.Ensure(__instance);
    }
}
