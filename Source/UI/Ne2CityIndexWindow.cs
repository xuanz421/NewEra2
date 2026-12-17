using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    internal sealed class Ne2CityIndexWindow : MonoBehaviour
    {
        internal const string WindowId = "ne2_city_index";
        private static Ne2CityIndexWindow _instance;
        private ScrollWindow _window;
        private readonly List<KeyValueField> _rows = new List<KeyValueField>();
        private readonly List<long> _cityIds = new List<long>();
        private float _position = 1f;

        internal static void Open()
        {
            if (_instance == null)
            {
                var window = Ne2WindowFactory.CreatePortraitWindow(WindowId, null, "iconCityList");
                _instance = window.gameObject.AddComponent<Ne2CityIndexWindow>();
                _instance._window = window;
                var content = window.transform_content;
                content.anchorMax = Vector2.one;
                content.pivot = new Vector2(0.5f, 1f);
                var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
                layout.padding = new RectOffset(8, 8, 6, 10);
                layout.spacing = 3f;
                layout.childControlWidth = layout.childControlHeight = true;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = false;
                content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                ScrollWindow._all_windows[WindowId] = window;
                window.create();
            }
            _instance._position = 1f;
            ScrollWindow.showWindow(WindowId);
        }

        private void OnEnable()
        {
            Ne2WindowFactory.FitPortrait((RectTransform)transform);
            _window.titleText.font = LocalizedTextManager.current_font;
            _window.titleText.text = Ne2WindowFactory.Localize(WindowId);
            _cityIds.Clear();
            foreach (var city in World.world.cities.list.Where(city => city != null && !city.isRekt())
                         .OrderBy(city => city.kingdom?.name).ThenBy(city => city.name).ThenBy(city => city.getID()))
            {
                int index = _cityIds.Count;
                _cityIds.Add(city.getID());
                var row = GetRow(index);
                string name = city.kingdom == null ? city.name : city.kingdom.name + " · " + city.name;
                Ne2WindowFactory.BindStatRow(row, name, "\u25B8");
                row.GetComponent<Button>().interactable = true;
            }
            if (_cityIds.Count == 0)
            {
                var empty = GetRow(0);
                Ne2WindowFactory.BindStatRow(empty, Ne2WindowFactory.Localize("ne2.world.no_cities"), string.Empty);
                empty.GetComponent<Button>().interactable = false;
            }
            for (int index = Mathf.Max(1, _cityIds.Count); index < _rows.Count; index++)
                _rows[index].gameObject.SetActive(false);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_window.transform_content);
            _window.scrollRect.verticalNormalizedPosition = _position;
        }

        private KeyValueField GetRow(int index)
        {
            if (index == _rows.Count)
            {
                var row = Ne2WindowFactory.CreateStatRow(_window.transform_content, "City_" + index, "ui/Icons/iconCity");
                Ne2WindowFactory.WrapStatRow(row);
                Ne2WindowFactory.MakeRowClickable(row, () => OpenCity(index));
                _rows.Add(row);
            }
            _rows[index].gameObject.SetActive(true);
            return _rows[index];
        }

        private void OpenCity(int index)
        {
            if (ScrollWindow.isAnimationActive() || index >= _cityIds.Count) return;
            var city = World.world.cities.get(_cityIds[index]);
            if (city == null || city.isRekt()) return;
            _position = _window.scrollRect.verticalNormalizedPosition;
            SelectedMetas.selected_city = city;
            ScrollWindow.showWindow("city");
            var window = ScrollWindow.get("city");
            CityTechnologyPanel.Ensure(window.GetComponent<CityWindow>());
            window.tabs.showTab(CityTechnologyPanel.TabName);
        }
    }
}
