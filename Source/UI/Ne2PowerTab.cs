using System.Collections.Generic;
using NeoModLoader.General;
using NeoModLoader.General.UI.Tab;
using UnityEngine.Events;

namespace NewEra2.UI
{
    internal static class Ne2PowerTab
    {
        internal static PowersTab Tab { get; private set; }

        internal static void Ensure()
        {
            if (Tab != null || PowerTabController.instance == null) return;
            Tab = TabManager.CreateTab("NewEra2", "ne2.world.name", "ne2.world.desc", Ne2WindowFactory.LoadIconSprite("iconBooks"), string.Empty);
            Tab.SetLayout(new List<string> { "world" });
            Add("ne2_city_index", "iconCityList", Ne2CityIndexWindow.Open);
            Add("ne2_technology_records", "iconFavoriteStar", Ne2HistoryLedgerWindow.OpenTechnology);
            Add("ne2_world_records", "iconBooks", Ne2HistoryLedgerWindow.OpenWorld);
            Add("ne2_archive", "iconFavoritesList", Ne2ArchiveWindow.Open);
            Add(Ne2PromptWindow.WindowId, "iconAbout", Ne2PromptWindow.Open);
            if (ModClass.I.GetConfig() != null)
                Add("ne2_settings", "iconOptions", () => NeoModLoader.ui.ModConfigureWindow.ShowWindow(ModClass.I.GetConfig()));
            Tab.UpdateLayout();
        }

        private static void Add(string id, string icon, UnityAction open)
        {
            var button = PowerButtonCreator.CreateSimpleButton(id, () =>
            {
                if (!ScrollWindow.isAnimationActive()) open();
            }, Ne2WindowFactory.LoadIconSprite(icon), Tab.transform);
            var tip = button.GetComponent<TipButton>() ?? button.gameObject.AddComponent<TipButton>();
            tip.textOnClick = id;
            tip.textOnClickDescription = id + "_desc";
            Tab.AddPowerButton("world", button);
        }
    }
}
