using System;
using System.Collections.Generic;
using System.Linq;
using NeoModLoader.General;
using NeoModLoader.General.UI.Prefabs;
using NewEra2.KingdomManagement;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native-styled Kingdom Management overview tab injected into the left tab gap of KingdomWindow.
    /// Uses native KeyValueFieldStats rows and native SimpleButton (ui/tab_button_sort).
    /// </summary>
    public sealed class KingdomManagementTab : MonoBehaviour
    {
        internal const string TabName = "NewEra2KingdomManagementTab";
        private const string ContentName = "NewEra2KingdomManagementContent";

        private ScrollWindow _window;
        private LayoutElement _size;
        private KeyValueField _rowChiefAdmin;
        private KeyValueField _rowCulture;
        private KeyValueField _rowScale;
        private KeyValueField _rowAcademy;
        private KeyValueField _rowLibrary;
        private KeyValueField _rowPolicy;
        private SimpleButton _openDepartmentsButton;
        private Color _defaultValueColor;
        private static readonly Color MutedValueColor = new Color(0.70f, 0.72f, 0.65f, 1f);

        internal static void Ensure(KingdomWindow owner)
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
                        var source = tabs._tabs.First(item => item != null && item.gameObject.activeSelf
                            && (item._canvas_group == null || item._canvas_group.alpha > 0.01f));
                        tab = Instantiate(source, tabs.transform);
                        tab.name = TabName;
                        tab.tab_elements.Clear();
                        tab.container = tabs;
                        var le = tab.GetComponent<LayoutElement>() ?? tab.gameObject.AddComponent<LayoutElement>();
                        le.ignoreLayout = true;
                        tabs._tabs.Add(tab);
                        tab.gameObject.AddComponent<KingdomManagementTabPlacement>();
                    }
                    else
                    {
                        foreach (var elem in new List<Transform>(tab.tab_elements))
                        {
                            if (elem != null && elem.name == ContentName)
                                Destroy(elem.gameObject);
                        }
                        tab.tab_elements.Clear();
                    }

                    var iconImg = tab.GetComponentsInChildren<Image>(true).FirstOrDefault(img => img.transform != tab.transform);
                    if (iconImg != null)
                    {
                        var sprite = SpriteTextureLoader.getSprite("ui/Icons/iconCrown");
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

                    var view = rootGo.AddComponent<KingdomManagementTab>();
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
                tip.textOnClick = "ne2.kingdom.tab_name";
                tip.textOnClickDescription = "ne2.kingdom.tab_desc";
                tip.hoverAction = null;
                tip.setHoverAction(new TooltipAction(tip.showTooltipDefault), true);

                contentTf.GetComponent<KingdomManagementTab>()?.Refresh();
            }
            catch (Exception e)
            {
                ModClass.LogWarning("KingdomManagementTab injection failed: " + e);
            }
        }

        private void Build(KingdomWindow owner)
        {
            float width = ResolveContentWidth(owner);
            var rootRect = (RectTransform)transform;
            rootRect.sizeDelta = new Vector2(width, 0f);
            _size.minWidth = width;
            _size.preferredWidth = width;
            _size.flexibleWidth = 0f;

            _rowChiefAdmin = Ne2WindowFactory.CreateStatRow(transform, "RowChiefAdmin");
            _defaultValueColor = _rowChiefAdmin.value.color;
            _rowCulture = Ne2WindowFactory.CreateStatRow(transform, "RowCulture");
            _rowScale = Ne2WindowFactory.CreateStatRow(transform, "RowScale");
            _rowAcademy = Ne2WindowFactory.CreateStatRow(transform, "RowAcademy");
            _rowLibrary = Ne2WindowFactory.CreateStatRow(transform, "RowLibrary");
            _rowPolicy = Ne2WindowFactory.CreateStatRow(transform, "RowPolicy");

            _openDepartmentsButton = Instantiate(SimpleButton.Prefab, transform);
            _openDepartmentsButton.name = "OpenKingdomDepartmentsBtn";
            _openDepartmentsButton.Setup(
                () => KingdomDepartmentsWindow.Open(SelectedMetas.selected_kingdom),
                null,
                GetLoc("ne2.kingdom.open_departments"),
                new Vector2(width - 12f, 20f));
            _openDepartmentsButton.Background.sprite = SpriteTextureLoader.getSprite("ui/tab_button_sort");
            _openDepartmentsButton.Text.font = LocalizedTextManager.current_font;
            _openDepartmentsButton.Text.resizeTextMaxSize = _rowChiefAdmin.name_text.fontSize;
            var btnLe = _openDepartmentsButton.gameObject.AddComponent<LayoutElement>();
            btnLe.preferredWidth = width - 12f;
            btnLe.preferredHeight = 20f;
        }

        private void OnEnable()
        {
            if (_window != null) Refresh();
        }

        internal void Refresh()
        {
            var mod = ModClass.I;
            var kingdom = SelectedMetas.selected_kingdom;
            if (mod == null || kingdom == null || kingdom.isRekt() || _rowChiefAdmin == null) return;

            var snap = mod.KingdomDepartmentProvider.BuildSnapshot(kingdom);

            string adminText = string.IsNullOrEmpty(snap.ChiefAdminName)
                ? GetLoc("ne2.ui.vacant")
                : $"{snap.ChiefAdminName} ({snap.ChiefAdminStewardship})";
            SetRow(_rowChiefAdmin, GetLoc("ne2.kingdom.row_chief_admin"), adminText, string.IsNullOrEmpty(snap.ChiefAdminName));

            string cultureText = string.IsNullOrEmpty(snap.CultureName)
                ? GetLoc("ne2.ui.none")
                : $"{snap.CultureName} ({snap.CultureCompletedNodes})";
            SetRow(_rowCulture, GetLoc("ne2.kingdom.row_culture"), cultureText, string.IsNullOrEmpty(snap.CultureName));

            SetRow(_rowScale, GetLoc("ne2.kingdom.row_scale"), $"{snap.CityCount} / {snap.TotalPopulation}", false);

            SetRow(_rowAcademy, GetLoc("ne2.dept.capital_academy"),
                GetLoc(snap.AcademyEstablished ? "ne2.status.established" : "ne2.status.not_established"),
                !snap.AcademyEstablished);

            SetRow(_rowLibrary, GetLoc("ne2.dept.royal_library"),
                GetLoc(snap.LibraryEstablished ? "ne2.status.established" : "ne2.status.no_capital_library"),
                !snap.LibraryEstablished);

            SetRow(_rowPolicy, GetLoc("ne2.kingdom.row_direction_policy"),
                GetLoc(snap.DirectionPolicyUnlocked ? snap.ActiveDirectionPolicyKey : "ne2.status.locked"),
                !snap.DirectionPolicyUnlocked);

            if (_openDepartmentsButton != null)
            {
                _openDepartmentsButton.Text.font = LocalizedTextManager.current_font;
                _openDepartmentsButton.Text.text = GetLoc("ne2.kingdom.open_departments");
            }
        }

        private void SetRow(KeyValueField row, string label, string value, bool muted)
        {
            row.name_text.font = LocalizedTextManager.current_font;
            row.value.font = LocalizedTextManager.current_font;
            row.name_text.text = label;
            row.value.text = value;
            row.value.color = muted ? MutedValueColor : _defaultValueColor;
        }

        private static float ResolveContentWidth(KingdomWindow window)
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

    internal sealed class KingdomManagementTabPlacement : MonoBehaviour
    {
        private bool _pending;

        private void OnEnable() => _pending = true;

        private void LateUpdate()
        {
            if (!_pending) return;
            _pending = false;

            var tab = GetComponent<WindowMetaTab>();
            if (tab == null || tab.container == null) return;
            var tabs = tab.container;
            var container = (RectTransform)tabs.transform;
            LayoutRebuilder.ForceRebuildLayoutImmediate(container);

            var nativeTabs = tabs._tabs
                .Where(item => item != null && item != tab && item.gameObject.activeInHierarchy
                    && (item._canvas_group == null || item._canvas_group.alpha > 0.01f))
                .OrderByDescending(item => item.transform.localPosition.y)
                .ToArray();
            if (nativeTabs.Length == 0) return;

            var source = (RectTransform)nativeTabs[0].transform;
            var rect = (RectTransform)transform;
            rect.anchorMin = source.anchorMin;
            rect.anchorMax = source.anchorMax;
            rect.pivot = source.pivot;
            rect.sizeDelta = source.sizeDelta;

            var followingTab = nativeTabs[0];
            float y = source.localPosition.y + source.rect.height;
            for (int i = 1; i < nativeTabs.Length; i++)
            {
                var above = (RectTransform)nativeTabs[i - 1].transform;
                var below = (RectTransform)nativeTabs[i].transform;
                float gapTop = above.localPosition.y + above.rect.yMin;
                float gapBottom = below.localPosition.y + below.rect.yMax;
                if (gapTop - gapBottom + 0.1f < rect.rect.height) continue;
                y = (gapTop + gapBottom) * 0.5f - rect.rect.center.y;
                followingTab = nativeTabs[i];
                break;
            }

            rect.anchoredPosition = source.anchoredPosition + new Vector2(0f, y - source.localPosition.y);
            int idxBefore = followingTab.transform.GetSiblingIndex();
            if (transform.GetSiblingIndex() < idxBefore) idxBefore--;
            transform.SetSiblingIndex(idxBefore);
            tabs._tabs.Remove(tab);
            tabs._tabs.Insert(tabs._tabs.IndexOf(followingTab), tab);
            tabs.refillTabsWithContent();
        }
    }
}
